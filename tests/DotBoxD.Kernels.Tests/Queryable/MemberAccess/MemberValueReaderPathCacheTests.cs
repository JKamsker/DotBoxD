using DotBoxD.Queryable.Execution;
using Xunit.Abstractions;

namespace DotBoxD.Kernels.Tests.Queryable;

[Collection(AllocationMeasurementCollection.Name)]
public sealed class MemberValueReaderPathCacheTests(ITestOutputHelper output)
{
    // Allow room for reflection metadata and the runtime reader's weak table.
    [Theory]
    [InlineData(true, 320)]
    [InlineData(false, 768)]
    [Trait(AllocationMeasurementCollection.TraitName, AllocationMeasurementCollection.TraitValue)]
    public void One_path_on_a_new_reader_avoids_a_dictionary_per_type(bool declared, int budget)
    {
        var target = new Base();
        const int iterations = 1_000;
        _ = Measure();

        var bytes = Measure();
        output.WriteLine($"Allocated {bytes / iterations} bytes per new reader and first read.");
        Assert.InRange(bytes, 0, (long)budget * iterations);

        long Measure()
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < iterations; i++)
            {
                var reader = declared ? new MemberValueReader(typeof(Base)) : new MemberValueReader();
                GC.KeepAlive(reader.Read(target, nameof(Base.Value)));
            }

            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Concurrent_first_reads_keep_each_path_bound_to_the_correct_root(bool declared)
    {
        var reader = declared ? new MemberValueReader(typeof(Base)) : new MemberValueReader();
        var targets = new Base[] { new Base(), new Derived() };
        Parallel.For(0, 256, i =>
        {
            var target = targets[i % 2];
            var expected = !declared && target is Derived ? "hidden" : "base";
            if (i % 4 < 2)
            {
                Assert.Equal(expected, reader.Read(target, nameof(Base.Value)));
            }

            Assert.Equal(target.Name, reader.Read(target, nameof(Base.Name)));
            Assert.Equal(expected, reader.Read(target, nameof(Base.Value)));
            Assert.Equal(expected.Length, reader.Read(target, "Value.Length"));
        });
    }

    private class Base
    {
        public string Value => "base";
        public virtual string Name => "first";
    }

    private sealed class Derived : Base
    {
        public new string Value => "hidden";
        public override string Name => "second";
    }
}
