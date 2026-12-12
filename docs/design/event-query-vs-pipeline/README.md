# EventQuery vs. the source-generated pipeline

## Status

Reference. Explains why `DotBoxD.Queryable`'s `EventQuery<TEvent>` is deliberately **not** folded into the
`[PipelineSurface]` plus explicit `IRBodyOf` companion vocabulary that drives the hook-chain and mergeable-IR
source generator, and when to reach for each.

## Two event models, on purpose

DotBoxD has two ways to react to events. They look superficially similar - both offer `Where` and `Select`
and a terminal - but they sit on opposite sides of the trust and execution boundary, and unifying their
authoring surface would break one of them.

| | Source-generated pipeline | `EventQuery<TEvent>` |
|---|---|---|
| Namespace | `DotBoxD.Plugins.Runtime` (hooks/subscriptions) + `[IRBodyOf]` mergeable-IR | `DotBoxD.Queryable.Authoring` |
| Operator input | **source lambdas** - `Func<T, bool>` / `Func<T, U>` whose body the analyzer reads at compile time | **runtime expression trees** - `Expression<Func<T, bool>>` / `Expression<Func<T, U>>` |
| Recognition | analyzer, by `[PipelineSurface]` on the fluent type plus standard method names whose delegate is paired with an explicit `[IRBodyOf]` `IRFunc`/`IRKernel` companion (`[LowerToIr]` remains legacy for mergeable-IR) | none - the analyzer never sees it |
| Lowering | compile time, into verified sandbox IR (`SandboxModule` / `LoweredPipelineStep`) | runtime, into a portable `QueryFilter` / `QueryProjection` AST |
| Execution | inside the sandbox (interpreter or compiled kernel), fuel- and capability-gated | in-process tree-walking interpreter with a JIT-compile promotion step |
| Terminal | `Run` / `RunLocal` / `Register` / `RegisterLocal`, lowered into the module | `SubscribeAsync`, dispatching to a native in-process delegate |
| Trust | designed for **untrusted plugin code** - the server re-verifies the IR | **host-trusted** code building its own subscriptions |

## Why source-generated pipeline contracts do not apply to `EventQuery`

The explicit companion vocabulary is a contract with the **source generator**, and the generator only lowers
source-level lambda syntax at a call site. `EventQuery.Where`/`Select` take `Expression<Func<…>>`: the C#
compiler materializes those as runtime expression-tree objects, which is exactly what `EventQuery` wants -
it needs the tree at runtime to conjoin predicates, decide indexing, and JIT-promote hot queries. There is
no `Func<>` delegate parameter paired with an `IRFunc`/`IRKernel` companion for the generator to fill, so
marking the type as a pipeline surface would be inert. More importantly, lowering those expressions to a static module at
compile time would **remove** the runtime dynamism (captured locals, runtime-varying predicates) that is the
entire reason `EventQuery` exists.

So this is a category difference, not a missing annotation. The shared *vocabulary* is the role set
(filter / projection / terminal); the *mechanisms* are intentionally distinct.

## When to use which

- **Authoring plugin logic that runs in the sandbox** (untrusted, verified, portable): use the fluent hook /
  subscription pipeline, or a custom `[PipelineSurface]` type whose standard `Where`/`Select`/terminal methods
  expose explicit `IRBodyOf` companion parameters. Combine collected `LoweredPipelineStep` fragments with
  `LoweredPipelineComposer` when you need the runtime counterpart to the generator's build-time fusion.
- **Building a dynamic, host-side subscription** whose predicate is only known at runtime (built from user
  input, config, or captured state): use `EventQuery<TEvent>`.

## Declared event types and public execution primitives

An authored `EventQuery<TEvent>` resolves filter paths from `TEvent`. Explicit interface implementations
and base members hidden by a runtime event class therefore keep the member identity used by the authored
predicate and projection. Virtual getters still dispatch to runtime overrides.

Handwritten query ASTs can use the same behavior with `new MemberValueReader(typeof(TEvent))`, passed to
`QueryFilterEvaluator.Evaluate` or `QueryFilterCompiler.Compile`. The reader requires a closed, boxable
root type and rejects targets that are not instances of that type. The parameterless constructor retains
runtime-type lookup for callers that intentionally read arbitrary event shapes.

Active query subscriptions strongly retain their event types. After the last subscription is disposed,
an empty dispatcher can release an otherwise unused collectible type. Dispatchers remain reusable while
their type is alive, preserving event counters across idle periods. Retained diagnostic handles and other
registries keep their independent ownership of the types they still use.

The declared-type constructor is an additive public API so this behavior remains available without the
authoring helpers. Existing constructor and method signatures are retained; this addition requires no
breaking-version bump and keeps the current package-versioning scheme.

## Saving and replaying a filter

A host can parse a filter at runtime, save it in a query document and evaluate the restored
filter through the public primitives. This example prints `True` and then `False`. The two
order IDs differ by one.

```csharp
using DotBoxD.Queryable.Ast;
using DotBoxD.Queryable.Execution;
using DotBoxD.Queryable.Serialization;
using DotBoxD.Queryable.Text;

var filter = QueryText.Parse("Id == 18446744073709551615 and Price >= 1.25m");
var document = EventQueryDocument.Create("Order", filter, QueryProjection.Identity);
var restored = EventQueryJson.Deserialize(EventQueryJson.Serialize(document));
var reader = new MemberValueReader(typeof(Order));

Console.WriteLine(QueryFilterEvaluator.Evaluate(restored.Filter, new Order(ulong.MaxValue, 2m), reader));
Console.WriteLine(QueryFilterEvaluator.Evaluate(restored.Filter, new Order(ulong.MaxValue - 1, 2m), reader));

record Order(ulong Id, decimal Price);
```

Text and JSON both preserve bare integers through `ulong.MaxValue`. Use `42u` in text to request
an unsigned value even when the value fits in a signed integer. A decimal point or exponent
selects a floating-point number. Use the `m` suffix for exact fixed-point amounts. The parser
rejects exact literals that require rounding. JSON uses tagged objects for decimal and unsigned
values when writing a document.

`QueryFingerprint.Compute(document)` hashes the canonical JSON so reordering an `and`, `or` or
`in` list leaves the fingerprint unchanged. Use `ComputeShort` for log messages. To see the
subscription plan and counters for live events, see the [GameServer query sample](../../../samples/GameServer/Examples.GameServer.Server/Queries/DynamicQueries.cs).

## Comparison and logical operators

Comparison translation checks the actual operator method as well as the expression's comparison kind.
Standard scalar operators, nullable comparisons, and equivalent framework static equality methods remain
supported. Custom operators and methods attached to a different comparison kind are rejected before
capturing that comparison's constants. Compare public primitive members directly, or construct the
portable comparison explicitly with `QueryFilter.Compare`, when custom value types are involved.
Boolean negation also requires the intrinsic `!` operation. A `Not` expression with a custom method is
rejected before translating its operand, because that method need not negate its input.
Member-path conversions also validate the actual method: value-preserving intrinsic conversions and framework
decimal widening remain supported, including nullable forms. Custom conversion methods on event
members require an explicit primitive member instead; conversions on captured constants still run once.
Enums with standard integer backing types support their exact underlying conversions, including nullable
forms and compiler-generated equality conversions. Lossy casts and nullable unwrapping remain unsupported.
Reference identity comparisons against non-null objects are rejected: a portable value cannot preserve
the identity of a captured CLR object. Null reference checks and ordinary string value equality remain
supported. Use primitive members or supported scalar value operators when authoring portable comparisons.
Floating-point event values containing `NaN` do not satisfy ordered comparisons. Against finite values,
NaN equality remains false and inequality remains true; infinities retain their numeric ordering.
Non-finite captured literals remain unsupported by the portable value format.

## Collection membership

For repeated evaluation, compile the captured filter once with
`QueryFilterCompiler.Compile(document.Filter, new MemberValueReader(typeof(Order)))`.
The compiler can index a snapshot of eight or more candidates when the non-null entries are
all strings, GUIDs, exact numbers, or floating-point numbers. A null matches only null.
Mixing exact and floating-point literals keeps the per-candidate comparisons so that distinct
integers above `2^53` retain their precision. Assigning a caller-owned list directly to
`QueryFilter.Values` also keeps the scan because later mutations must remain visible.

Run `dotnet run -c Release --project benchmarks/DotBoxD.Kernels.Benchmarks -- --probe-query-hot-paths`
to measure compiled membership and event routing after warmup. Use `--probe-query-churn`
to measure the cost of registering and removing subscriptions.

`Contains` captures collection values into a portable membership filter. Custom implementations reached
through collection interfaces, virtual methods, or framework wrappers are rejected: their executable
membership rules cannot be represented by that list of values. Default/ordinal framework collections
remain supported. When enumeration membership is intended, capture `collection.ToArray()` and query that
snapshot; handwritten queries can also use the public `QueryFilter.In` primitive directly.
Comparer checks read the framework collection's declaration and backing collections; unrelated
`Comparer` properties added or hidden by subclasses are not evaluated.
Subclasses that customize enumeration retain the membership of the `Contains` method being called.
Inherited framework membership is captured through the framework's public enumerator; `Enumerable.Contains`
over queues, stacks, or enumerable-only sources still follows their generic enumeration.
Capture preserves the element type accepted by the membership method, including signed/unsigned
primitive-array views used through collection interfaces or spans.
Null arrays converted to spans are captured as empty membership, matching the framework conversion;
null collection operands remain invalid.
The framework span overload with a comparer also supports enum and nullable arrays. Its comparer must
be a captured null, the element type's default equality comparer, or `StringComparer.Ordinal` for strings.
Both arguments run once in order before the span is copied. Custom or event-dependent comparers and broad
reference element types (such as `object`, which can mix distinct CLR equality domains) are rejected.

LINQ operators can preserve those membership rules: for example, `set.Distinct().Contains(value)`
can still use the set's comparer. Translation follows the running framework's iterator dispatch and
validates delegated collections, including sources selected by `SelectMany`. Each selector runs once
per captured element. Operators that use enumeration with default equality remain supported even if
their underlying collections have custom membership rules. Unrecognized framework iterator layouts
produce a translation diagnostic with the same explicit `ToArray()` escape hatch.

## A possible future bridge (not built)

`EventQuery`'s portable `QueryFilter` / `QueryProjection` AST and the pipeline's `LoweredPipelineStep` are both
small filter/projection IRs. A runtime translator from the former to the latter could, in principle, feed
`LoweredPipelineComposer` and give `EventQuery` an opt-in *sandboxed* execution mode. That is a separate
feature - it trades away dynamism for sandboxing - and is deliberately out of scope here.
