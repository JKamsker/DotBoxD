using System.Runtime.CompilerServices;
using DotBoxD.Kernels.Model;

namespace DotBoxD.Kernels.Sandbox.Values;

/// <summary>
/// Memoizes the measured <see cref="ValueShape"/> (and metering-walk frame count) of immutable collection
/// values so that <c>list.add</c> / <c>map.set</c> / zero-shape scalar <c>map.remove</c> can charge their
/// result incrementally instead of re-walking the entire collection on every operation.
///
/// Why this matters: <c>ChargeValue</c> walks the whole value to measure its shape (and charges
/// <c>nodes / 64</c> scan-fuel while doing so). Building a collection with repeated add/set therefore
/// re-walks 1, 2, 3, ... n elements — O(n^2) work and O(n^2) charged fuel. Because the result of an add/set
/// differs from its source by exactly one element/entry, the new shape and frame count can be composed in
/// O(1) from the source's cached values. The charged shape and fuel are byte-for-byte identical to a full
/// walk, so cross-mode differential accounting and golden fuel totals are preserved; only the redundant
/// re-walk is removed.
///
/// The persistent cache is keyed by reference identity and holds no strong references. Incrementally built
/// results use a per-thread weak hot entry so publishing their composed shape does not allocate. Collection
/// values are immutable except for the internal owned-list reuse path, which invalidates its persistent entry
/// and changes a generation checked by every hot-cache hit.
/// </summary>
internal static class ValueShapeCache
{
    private static readonly ConditionalWeakTable<SandboxValue, ValueShapeCachedEntry> Cache = new();

    /// <summary>Returns the cached shape/frame-count for a value, measuring and caching collections on miss.</summary>
    public static ShapeInfo GetOrMeasure(
        SandboxValue value,
        CancellationToken cancellationToken = default,
        ResourceMeter? meter = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        // Scalars and text are O(1) to measure and not worth caching (one frame, no children).
        if (value is not (ListValue or MapValue or RecordValue))
        {
            return new ShapeInfo(MeasureScalar(value), Nodes: 1);
        }

        if (ValueShapeHotCache.TryGet(value, out var cached))
        {
            return cached;
        }

        // A small all-scalar record costs less to measure than the weak-table lookup and insert below.
        if (SandboxFlatValueShape.TryMeasure(value, out var flat))
        {
            return flat;
        }

        if (TryGet(value, out cached))
        {
            return cached;
        }

        var measured = SandboxValueShapeMeter.MeasureWithNodes(value, cancellationToken, meter);
        var info = new ShapeInfo(measured.Shape, measured.Nodes);
        SetPersistent(value, info);
        return info;
    }

    private static ShapeInfo GetOrMeasure(SandboxValue value, Sandbox.SandboxContext context)
        => GetOrMeasure(value, context.CancellationToken, context.Budget);

    public static bool TryGet(SandboxValue value, out ShapeInfo info)
    {
        if (ValueShapeHotCache.TryGet(value, out info))
        {
            return true;
        }

        if (Cache.TryGetValue(value, out var box) && box.TryGet(value, out info))
        {
            ValueShapeHotCache.Set(value, info);
            return true;
        }

        if (ValueShapeHotCache.TryGetPublished(value, out info))
        {
            ValueShapeHotCache.Set(value, info);
            return true;
        }

        info = default;
        return false;
    }

    private static ValueShape MeasureScalar(SandboxValue value)
    {
        if (IsZeroShapeScalar(value))
        {
            return new ValueShape(0, 0, 0, 0, 0, 0);
        }

        if (TryTextShape(value, out var shape))
        {
            return shape;
        }

        throw new SandboxRuntimeException(new SandboxError(
            SandboxErrorCode.InvalidInput,
            "unknown sandbox value kind is not supported"));
    }

    private static bool IsZeroShapeScalar(SandboxValue value)
        => value is UnitValue or BoolValue or I32Value or I64Value or F64Value or GuidValue;

    private static bool TryTextShape(SandboxValue value, out ValueShape shape)
    {
        switch (value)
        {
            case StringValue text:
                shape = SandboxLiteralConstraints.TextShape(text.Value);
                return true;
            case OpaqueIdValue id:
                shape = SandboxLiteralConstraints.TextShape(id.Value);
                return true;
            case SandboxPathValue path:
                shape = SandboxLiteralConstraints.TextShape(path.Value.RelativePath);
                return true;
            case SandboxUriValue uri:
                shape = SandboxLiteralConstraints.TextShape(uri.Value.Value);
                return true;
            default:
                shape = default;
                return false;
        }
    }

    /// <summary>Records a precomputed shape for a value built by an incremental operation.</summary>
    public static void Set(SandboxValue value, ShapeInfo info)
        => SetPersistent(value, info);

    /// <summary>
    /// Charges the result of appending <paramref name="item"/> to <paramref name="source"/> (producing
    /// <paramref name="appended"/> of length <paramref name="newCount"/>) using incremental shape
    /// composition, then caches the result shape on <paramref name="appended"/>. Charged shape and fuel are
    /// identical to <c>context.ChargeValue(appended)</c>.
    /// </summary>
    public static void ChargeListAppend(
        Sandbox.SandboxContext context,
        ListValue source,
        SandboxValue item,
        SandboxValue appended,
        int newCount)
    {
        var sourceInfo = GetOrMeasure(source, context);
        var itemInfo = GetOrMeasure(item, context);
        var combined = sourceInfo.Shape.Combine(itemInfo.Shape);
        var shape = combined with
        {
            Elements = combined.Elements + 1,
            MaxListLength = Math.Max(combined.MaxListLength, newCount)
        };
        var info = new ShapeInfo(shape, sourceInfo.Nodes + itemInfo.Nodes);
        context.ChargeComposedValue(info);
        PublishIncremental(appended, info);
    }

    /// <summary>
    /// Charges the result of inserting a new <paramref name="key"/>/<paramref name="value"/> entry into
    /// <paramref name="source"/> (producing <paramref name="updated"/> with <paramref name="newCount"/>
    /// entries) using incremental shape composition. Only valid for inserts (key not already present);
    /// replacements fall back to a full walk by the caller. Charged shape and fuel are identical to
    /// <c>context.ChargeValue(updated)</c>.
    /// </summary>
    public static void ChargeMapInsert(
        Sandbox.SandboxContext context,
        MapValue source,
        SandboxValue key,
        SandboxValue value,
        SandboxValue updated,
        int newCount)
    {
        var sourceInfo = GetOrMeasure(source, context);
        var keyInfo = GetOrMeasure(key, context);
        var valueInfo = GetOrMeasure(value, context);
        var combined = sourceInfo.Shape.Combine(keyInfo.Shape).Combine(valueInfo.Shape);
        var shape = combined with
        {
            Elements = combined.Elements + 1,
            MaxMapEntries = Math.Max(combined.MaxMapEntries, newCount)
        };
        var info = new ShapeInfo(shape, sourceInfo.Nodes + keyInfo.Nodes + valueInfo.Nodes);
        context.ChargeComposedValue(info);
        PublishIncremental(updated, info);
    }

    /// <summary>
    /// Charges map removal from the source shape. Missing-key removes reuse the source shape for every map
    /// type because the result is unchanged. Present-key removes are limited to maps whose keys and values
    /// have zero scalar shape; text, opaque IDs, paths, URIs, and nested values can change maxima that are not
    /// derivable from the aggregate source shape alone.
    /// </summary>
    public static bool TryChargeScalarMapRemove(
        Sandbox.SandboxContext context,
        MapValue source,
        MapValue removed,
        bool keyWasPresent)
    {
        var expectedCount = keyWasPresent ? source.Values.Count - 1 : source.Values.Count;
        if (expectedCount < 0 || removed.Values.Count != expectedCount)
        {
            return false;
        }

        if (!keyWasPresent)
        {
            var unchangedInfo = GetOrMeasure(source, context);
            context.ChargeComposedValue(unchangedInfo);
            if (!ReferenceEquals(source, removed))
            {
                PublishIncremental(removed, unchangedInfo);
            }

            return true;
        }

        if (!HasZeroShape(source.KeyType) || !HasZeroShape(source.ValueType))
        {
            return false;
        }

        var sourceInfo = GetOrMeasure(source, context);
        var newCount = expectedCount;
        var shape = sourceInfo.Shape with
        {
            Elements = sourceInfo.Shape.Elements - 1,
            MaxMapEntries = newCount
        };
        var info = new ShapeInfo(shape, sourceInfo.Nodes - 2);
        context.ChargeComposedValue(info);
        PublishIncremental(removed, info);
        return true;
    }

    /// <summary>
    /// Charges replacement in a map whose keys and values have zero scalar shape. Such replacements keep the
    /// same map entry count, aggregate shape, and metering-walk node count, so the source shape can be reused
    /// exactly. Returns false for text, opaque IDs, paths, URIs, and nested values because those replacements
    /// can change aggregate string or nested collection maxima.
    /// </summary>
    public static bool TryChargeScalarMapReplace(
        Sandbox.SandboxContext context,
        MapValue source,
        MapValue replaced)
    {
        if (!HasZeroShape(source.KeyType) ||
            !HasZeroShape(source.ValueType) ||
            source.Values.Count != replaced.Values.Count)
        {
            return false;
        }

        var sourceInfo = GetOrMeasure(source, context);
        context.ChargeComposedValue(sourceInfo);
        PublishIncremental(replaced, sourceInfo);
        return true;
    }

    private static void SetPersistent(SandboxValue value, ShapeInfo info)
    {
        var cached = value is ListValue list
            ? new VersionedValueShapeCachedEntry(info, list.ShapeGeneration)
            : new ValueShapeCachedEntry(info);
        Cache.AddOrUpdate(value, cached);
        if (value is ListValue cachedList)
        {
            cachedList.MarkShapeCached();
        }

        ValueShapeHotCache.Set(value, info);
    }

    private static void PublishIncremental(SandboxValue value, ShapeInfo info) =>
        ValueShapeHotCache.Publish(value, info);

    private static bool HasZeroShape(SandboxType type)
        => ReferenceEquals(type, SandboxType.Unit) ||
           ReferenceEquals(type, SandboxType.Bool) ||
           ReferenceEquals(type, SandboxType.I32) ||
           ReferenceEquals(type, SandboxType.I64) ||
           ReferenceEquals(type, SandboxType.F64) ||
           ReferenceEquals(type, SandboxType.Guid);
}

/// <summary>A value's pure shape plus the number of frames its metering walk would process.</summary>
internal readonly record struct ShapeInfo(ValueShape Shape, long Nodes);
