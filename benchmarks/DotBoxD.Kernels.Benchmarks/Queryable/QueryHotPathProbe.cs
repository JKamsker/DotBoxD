using System.Linq.Expressions;
using DotBoxD.Kernels.Benchmarks.Measurements;
using DotBoxD.Queryable.Ast;
using DotBoxD.Queryable.Authoring;
using DotBoxD.Queryable.Execution;

namespace DotBoxD.Kernels.Benchmarks.Queryable;

internal static class QueryHotPathProbe
{
    public static void Run()
    {
        foreach (var includeNull in new[] { false, true })
        {
            var values = Enumerable.Range(0, 256).Select(i => QueryValue.FromInteger(i)).ToArray();
            if (includeNull)
            {
                values[1] = QueryValue.Null;
            }

            var filter = QueryFilter.In(nameof(Row.Id), values);
            var document = EventQueryDocument.Create(nameof(Row), filter, QueryProjection.Identity);
            var compiled = QueryFilterCompiler.Compile(document.Filter, new MemberValueReader(typeof(Row)));
            foreach (var id in new[] { -1, 0, 255 })
            {
                var row = new Row(id, "west");
                var matches = 0;
                ScalingProbeMeter.Measure($"int/256/null={includeNull}/{id}", () => matches += compiled(row) ? 1 : 0, 20_000);
                Console.WriteLine($"Matches: {matches}");
            }
        }

        MeasureRoute("string", row => row.Region == "west");
        MeasureRoute("integer", row => row.Id == 255);
        MeasureRoute("composite", row => row.Id == 255 && row.Region == "west");
    }

    private static void MeasureRoute(string kind, Expression<Func<Row, bool>> predicate)
    {
        var host = new EventQueryHost();
        var context = new HookContext(new InMemoryPluginMessageSink(), CancellationToken.None);
        using var handle = host.Query<Row>().Where(predicate)
            .SubscribeAsync(static (_, _) => ValueTask.CompletedTask).GetAwaiter().GetResult();
        foreach (var hit in new[] { false, true })
        {
            var row = hit ? new Row(255, "west") : new Row(-1, "east");
            ScalingProbeMeter.Measure($"{kind}/hit={hit}", () => host.PublishAsync(row, context).GetAwaiter().GetResult());
            Console.WriteLine($"Dispatches: {handle.Dispatches}");
        }
    }

    private sealed record Row(int Id, string Region);
}
