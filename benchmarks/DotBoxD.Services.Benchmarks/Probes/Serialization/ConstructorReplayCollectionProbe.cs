using DotBoxD.Codecs.MessagePack;

namespace DotBoxD.Services.Benchmarks.Probes;

/// <summary>Collection-valued constructor DTOs, which cannot use the scalar constructor validator.</summary>
internal static class ConstructorReplayCollectionProbe
{
    public static void Run(MessagePackRpcSerializer serializer)
    {
        Console.WriteLine("collection-valued constructor DTOs");
        Measure(serializer, "100-element int[]", new ConstructorReplayComplexDto([.. Enumerable.Range(0, 100)]));
        Measure(
            serializer,
            "scalars, List<string>, 32 doubles",
            new ConstructorReplayMixedDto(
                42,
                7,
                "sample",
                ["alpha", "beta", "gamma"],
                [.. Enumerable.Range(0, 32).Select(static value => value * 0.5)]));
        Measure(
            serializer,
            "nested DTO array round trip",
            new ConstructorReplayNestedDto(
                [new ConstructorReplayStableDto(1), new ConstructorReplayStableDto(2)]));
    }

    private static void Measure<T>(MessagePackRpcSerializer serializer, string name, T value)
        => ConstructorReplayProbeMeasurement.Write(ConstructorReplayProbeMeasurement.Measure(
            name,
            writer => serializer.Serialize(writer, value),
            ConstructorReplayProbeMeasurement.GetExpectedWire(serializer, value)));
}
