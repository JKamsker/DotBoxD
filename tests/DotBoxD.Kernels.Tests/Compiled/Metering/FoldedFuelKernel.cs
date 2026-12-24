using System.Reflection;
using System.Reflection.Emit;
using DotBoxD.Kernels.Bindings;
using DotBoxD.Kernels.Compiler.Emitters.Metering;
using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Policies;
using DotBoxD.Kernels.Runtime;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Kernels.Sandbox.Values;
using DotBoxD.Kernels.Serialization.Json.Hosting;

namespace DotBoxD.Kernels.Tests.Compiled.Metering;

/// <summary>One kernel, emitted with merged fuel charges and with a separate charge per IR node.</summary>
internal sealed class FoldedFuelKernel : IDisposable
{
    private readonly SandboxHost _host;
    private readonly List<int> _notes = [];
    private readonly ExecutionPlan _plan;
    private readonly DynamicMethod _folded;
    private readonly DynamicMethod _separate;

    private FoldedFuelKernel(SandboxHost host, ExecutionPlan plan)
    {
        _host = host;
        _plan = plan;
        _folded = EmitAll(plan, static il => new FuelFoldingILGenerator(il));
        _separate = EmitAll(plan, static il => il);
    }

    public static async Task<FoldedFuelKernel> CreateAsync()
    {
        FoldedFuelKernel? kernel = null;
        var host = SandboxHost.Create(builder =>
        {
            builder.AddDefaultPureBindings();
            builder.AddBinding(NoteBinding(value => kernel?._notes.Add(value)));
            builder.UseInterpreter();
            builder.UseCompilerIfAvailable();
        });
        var module = await host.ImportJsonAsync(ModuleJson);
        kernel = new FoldedFuelKernel(host, await host.PrepareAsync(module, Policy(new ResourceLimits(MaxWallTime: TimeSpan.FromSeconds(30)))));
        return kernel;
    }

    public static SandboxValue Rows(params int[] amounts)
        => SandboxValue.FromList(
            [.. amounts.Select(static (amount, i) => SandboxValue.FromRecord(
            [
                SandboxValue.FromString("row" + i),
                SandboxValue.FromInt32(amount),
                SandboxValue.FromBool(i % 3 != 2)
            ]))],
            SandboxType.Record([SandboxType.String, SandboxType.I32, SandboxType.Bool]));

    public Outcome RunFolded(ResourceLimits limits, SandboxValue rows) => Run(_folded, limits, rows);

    public Outcome RunSeparate(ResourceLimits limits, SandboxValue rows) => Run(_separate, limits, rows);

    public async Task<SandboxExecutionResult> RunHostedAsync(SandboxValue rows)
        => await _host.ExecuteAsync(
            _plan,
            "main",
            rows,
            new SandboxExecutionOptions { Mode = ExecutionMode.Compiled, AllowFallbackToInterpreter = false });

    public void Dispose() => _host.Dispose();

    public static string Render(SandboxValue value)
        => value switch
        {
            ListValue list => $"[{string.Join(", ", list.Values.Select(Render))}]",
            RecordValue record => $"({string.Join(", ", record.Fields.Select(Render))})",
            _ => value.ToString()!
        };

    public (int Folded, int Separate) IlLength
        => (_folded.GetILGenerator().ILOffset, _separate.GetILGenerator().ILOffset);

    private Outcome Run(DynamicMethod main, ResourceLimits limits, SandboxValue rows)
    {
        _notes.Clear();
        var meter = new ResourceMeter(limits);
        using var context = new SandboxContext(
            SandboxRunId.New(),
            Policy(limits),
            meter,
            _plan.Bindings,
            new InMemoryAuditSink(),
            CancellationToken.None);
        string result;
        try
        {
            result = Render(main.CreateDelegate<Func<SandboxContext, SandboxValue, SandboxValue>>()(context, rows));
        }
        catch (SandboxRuntimeException ex)
        {
            result = $"{ex.Error.Code}: {ex.Error.SafeMessage}";
        }

        return new Outcome(result, meter.Snapshot(), string.Join(',', _notes));
    }

    private static SandboxPolicy Policy(ResourceLimits limits)
        => SandboxPolicyBuilder.Create().Build() with { ResourceLimits = limits };

    private static DynamicMethod EmitAll(ExecutionPlan plan, Func<ILGenerator, ILGenerator> wrap)
    {
        var models = plan.Module.Functions.ToDictionary(static f => f.Id, StringComparer.Ordinal);
        var methods = models.ToDictionary(
            static f => f.Key,
            static f => new DynamicMethod(
                f.Key,
                typeof(SandboxValue),
                [typeof(SandboxContext), .. f.Value.Parameters.Select(static _ => typeof(SandboxValue))]),
            StringComparer.Ordinal);
        var references = methods.ToDictionary(static m => m.Key, static m => (MethodInfo)m.Value, StringComparer.Ordinal);
        foreach (var (id, method) in methods)
        {
            new MethodEmitter(
                wrap(method.GetILGenerator()),
                models[id],
                references,
                models,
                plan.Bindings,
                plan.FunctionAnalysis,
                recordReturnValidation: false).Emit();
        }

        return methods["main"];
    }

    private static BindingDescriptor NoteBinding(Action<int> note)
        => new(
            "test.note",
            SemVersion.One,
            [SandboxType.I32],
            SandboxType.I32,
            SandboxEffect.Cpu,
            null,
            BindingCostModel.Fixed(3),
            AuditLevel.None,
            BindingSafety.PureHostFacade,
            (_, arguments, _) =>
            {
                note(((I32Value)arguments[0]).Value);
                return ValueTask.FromResult(arguments[0]);
            },
            CompiledBinding.RuntimeStub(typeof(CompiledRuntime).FullName!, nameof(CompiledRuntime.CallBinding)));

    // Mixes everything a charge must not move across with long runs of charges: host calls, overflow checks,
    // string and collection charges, branches, `continue`, a while loop, short-circuiting and a helper function.
    private const string ModuleJson = """
        {
          "id": "folded-fuel",
          "version": "1.0.0",
          "functions": [
            {
              "id": "twice",
              "visibility": "private",
              "parameters": [ { "name": "n", "type": "I32" } ],
              "returnType": "I32",
              "body": [ { "op": "return", "value": { "op": "add", "left": { "var": "n" }, "right": { "var": "n" } } } ]
            },
            {
              "id": "main",
              "visibility": "entrypoint",
              "parameters": [ { "name": "rows", "type": { "name": "List", "arguments": [ { "name": "Record", "arguments": [ "String", "I32", "Bool" ] } ] } } ],
              "returnType": { "name": "List", "arguments": [ { "name": "Record", "arguments": [ "String", "I32", "I32", "Bool" ] } ] },
              "body": [
                { "op": "set", "name": "results", "value": { "call": "list.empty", "genericType": { "name": "Record", "arguments": [ "String", "I32", "I32", "Bool" ] }, "args": [] } },
                { "op": "set", "name": "total", "value": { "i32": 0 } },
                { "op": "set", "name": "last", "value": { "string": "" } },
                {
                  "op": "forRange", "local": "i", "start": { "i32": 0 }, "end": { "call": "list.count", "args": [ { "var": "rows" } ] },
                  "body": [
                    { "op": "set", "name": "row", "value": { "call": "list.get", "args": [ { "var": "rows" }, { "var": "i" } ] } },
                    { "op": "set", "name": "amount", "value": { "call": "record.get", "args": [ { "var": "row" }, { "i32": 1 } ] } },
                    { "op": "set", "name": "copy", "value": { "var": "amount" } },
                    { "op": "if", "condition": { "unary": "not", "operand": { "call": "record.get", "args": [ { "var": "row" }, { "i32": 2 } ] } }, "then": [ { "op": "continue" } ], "else": [] },
                    { "op": "set", "name": "total", "value": { "op": "add", "left": { "var": "total" }, "right": { "op": "mul", "left": { "var": "copy" }, "right": { "i32": 3 } } } },
                    { "op": "set", "name": "noted", "value": { "call": "test.note", "args": [ { "call": "twice", "args": [ { "var": "total" } ] } ] } },
                    { "op": "set", "name": "last", "value": { "call": "record.get", "args": [ { "var": "row" }, { "i32": 0 } ] } },
                    { "op": "if",
                      "condition": { "op": "or",
                        "left": { "op": "lt", "left": { "var": "noted" }, "right": { "i32": 10 } },
                        "right": { "op": "and",
                          "left": { "op": "eq", "left": { "var": "noted" }, "right": { "var": "copy" } },
                          "right": { "op": "gt", "left": { "var": "total" }, "right": { "i32": 100 } } } },
                      "then": [ { "op": "set", "name": "copy", "value": { "i32": 1 } } ],
                      "else": [ { "op": "set", "name": "copy", "value": { "i32": 2 } } ] },
                    { "op": "set", "name": "results", "value": { "call": "list.add", "args": [ { "var": "results" }, { "call": "record.new",
                        "genericType": { "name": "Record", "arguments": [ "String", "I32", "I32", "Bool" ] },
                        "args": [ { "var": "last" }, { "var": "total" }, { "var": "copy" }, { "bool": true } ] } ] } }
                  ]
                },
                { "op": "set", "name": "left", "value": { "i32": 3 } },
                { "op": "while", "condition": { "op": "gt", "left": { "var": "left" }, "right": { "i32": 0 } },
                  "body": [
                    { "op": "set", "name": "noted", "value": { "call": "test.note", "args": [ { "var": "left" } ] } },
                    { "op": "set", "name": "left", "value": { "op": "sub", "left": { "var": "left" }, "right": { "i32": 1 } } }
                  ] },
                { "op": "return", "value": { "var": "results" } }
              ]
            }
          ]
        }
        """;
}

/// <summary>Everything an observer of a run can see: its result or error, its usage counters, its host calls.</summary>
internal sealed record Outcome(string Result, SandboxResourceUsage Usage, string HostCalls);
