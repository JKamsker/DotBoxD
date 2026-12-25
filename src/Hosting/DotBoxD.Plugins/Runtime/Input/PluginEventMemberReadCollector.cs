using DotBoxD.Kernels.Sandbox;
using DotBoxD.Plugins.Runtime.Rpc;

namespace DotBoxD.Plugins.Runtime.Input;

/// <summary>
/// Collects the capabilities of the nested event members an entrypoint's IR can read.
/// <list type="bullet">
///   <item>Following a path from an event parameter (<c>record.get</c>, <c>list.get</c>, <c>map.get</c>) needs
///   only the capabilities of the members on that path.</item>
///   <item>Using a record, list or map as a value (copying, returning, comparing, or passing it on) needs the
///   capability of every gated member inside it, because the read can no longer be traced.</item>
/// </list>
/// </summary>
internal sealed class PluginEventMemberReadCollector
{
    private readonly IReadOnlyDictionary<string, GatedEventParameter> _parameters;
    private readonly HashSet<string> _capabilities = new(StringComparer.Ordinal);

    private PluginEventMemberReadCollector(IReadOnlyDictionary<string, GatedEventParameter> parameters)
        => _parameters = parameters;

    public static IReadOnlySet<string> Collect(
        ExecutionPlan plan,
        string entrypoint,
        IReadOnlyDictionary<string, GatedEventParameter> parameters)
    {
        var collector = new PluginEventMemberReadCollector(parameters);

        // Only entrypoints receive event parameters: a call passes a record on as a value, which already
        // needs all of its capabilities, so called functions add nothing.
        if (plan.FunctionLookup.TryGetValue(entrypoint, out var function))
        {
            collector.Visit(function.Body);
        }

        return collector._capabilities;
    }

    private void Visit(IReadOnlyList<Statement> statements)
    {
        foreach (var statement in statements)
        {
            Visit(statement);
        }
    }

    private void Visit(Statement statement)
    {
        switch (statement)
        {
            case AssignmentStatement assignment:
                Visit(assignment.Value);
                break;
            case ReturnStatement returned:
                Visit(returned.Value);
                break;
            case ExpressionStatement expression:
                Visit(expression.Value);
                break;
            case IfStatement branch:
                Visit(branch.Condition);
                Visit(branch.Then);
                Visit(branch.Else);
                break;
            case WhileStatement loop:
                Visit(loop.Condition);
                Visit(loop.Body);
                break;
            case ForRangeStatement range:
                Visit(range.Start);
                Visit(range.End);
                Visit(range.Body);
                break;
            case ContinueStatement or BreakStatement:
                break;
            default:
                throw new NotSupportedException($"Unknown statement '{statement.GetType().Name}'.");
        }
    }

    private void Visit(Expression expression)
    {
        if (TryFollow(expression, out var reached))
        {
            if (reached is not null)
            {
                PluginEventMemberCapabilities.AddAll(reached, _capabilities);
            }

            return;
        }

        switch (expression)
        {
            case UnaryExpression unary:
                Visit(unary.Operand);
                break;
            case BinaryExpression binary:
                Visit(binary.Left);
                Visit(binary.Right);
                break;
            case CallExpression call:
                foreach (var argument in call.Arguments)
                {
                    Visit(argument);
                }

                break;
            case LiteralExpression or VariableExpression:
                break;
            default:
                throw new NotSupportedException($"Unknown expression '{expression.GetType().Name}'.");
        }
    }

    // Follows a path that starts at an event parameter. "reached" is the CLR type of the value at its end, or
    // null when that value carries no member (a count, or a record whose fields cannot be traced).
    private bool TryFollow(Expression expression, out Type? reached)
    {
        reached = null;
        return expression switch
        {
            VariableExpression variable => TryStart(variable, out reached),
            CallExpression call when IsPathStep(call) => TryStep(call, out reached),
            _ => false
        };
    }

    private bool TryStart(VariableExpression variable, out Type? reached)
    {
        reached = null;
        if (!_parameters.TryGetValue(variable.Name, out var parameter))
        {
            return false;
        }

        if (parameter.HasMemberIndexes)
        {
            reached = parameter.Type;
        }
        else
        {
            PluginEventMemberCapabilities.AddAll(parameter.Type, _capabilities);
        }

        return true;
    }

    private static bool IsPathStep(CallExpression call)
        => call.Arguments.Count > 0 &&
           call.Name is "record.get" or "list.get" or "list.count" or "map.get" or "map.containsKey";

    private bool TryStep(CallExpression call, out Type? reached)
    {
        if (!TryFollow(call.Arguments[0], out var receiver))
        {
            reached = null;
            return false;
        }

        for (var i = 1; i < call.Arguments.Count; i++)
        {
            Visit(call.Arguments[i]);
        }

        reached = receiver is null ? null : Step(call, receiver);
        return true;
    }

    private Type? Step(CallExpression call, Type receiver)
    {
        switch (call.Name)
        {
            case "record.get":
                return StepIntoMember(call, receiver);
            case "list.get":
                return KernelRpcMarshaller.ElementType(receiver);
            case "map.get":
                return KernelRpcMarshaller.MapTypes(receiver)?.Value;
            default:
                return null;
        }
    }

    private Type? StepIntoMember(CallExpression call, Type receiver)
    {
        var members = KernelRpcMarshaller.RecordMembers(receiver);
        if (members.Count == 0)
        {
            // A framework value that marshals as a record, such as DateTime or a nullable scalar.
            return null;
        }

        if (call.Arguments is not [_, LiteralExpression { Value: I32Value index }] ||
            index.Value < 0 ||
            index.Value >= members.Count)
        {
            PluginEventMemberCapabilities.AddAll(receiver, _capabilities);
            return null;
        }

        var member = members[index.Value];
        PluginEventMemberCapabilities.AddMember(member, _capabilities);
        return PluginEventMemberCapabilities.MemberType(member);
    }
}
