using MessagePack;
using MessagePack.Formatters;

namespace DotBoxD.Services.Tests.GeneratedFixtures.ConstructorReplay;

// This project runs MessagePack's source generator, whose constructor rules differ from the dynamic formatters.

[MessagePackObject]
public sealed class GeneratedChangingDto(int id)
{
    [Key(0)]
    public int Id { get; } = id < 0 ? id - 1 : id;
}

[MessagePackObject]
public sealed class GeneratedNameBoundDto(string name, string displayName)
{
    [Key("name")]
    public string DisplayName { get; } = displayName;

    [Key("full_name")]
    public string Name { get; } = name;
}

[MessagePackObject]
public sealed class GeneratedWideningDto(long id)
{
    [Key(0)]
    public int Id { get; } = id < 0 ? (int)id - 1 : (int)id;
}

[MessagePackObject(AllowPrivate = true)]
public sealed partial class GeneratedPrivateConstructorDto
{
    public GeneratedPrivateConstructorDto(string name) => Name = name + "!";

    private GeneratedPrivateConstructorDto(string name, int extra)
    {
        Name = name;
        Extra = extra;
    }

    [Key(0)]
    public string Name { get; }

    [Key(1)]
    public int Extra { get; set; }
}

// The generator only warns that this contract should allow private access, and then uses the member anyway.
#pragma warning disable MsgPack015
[MessagePackObject]
#pragma warning restore MsgPack015
public sealed partial class GeneratedInternalKeyDto
{
    public GeneratedInternalKeyDto(int id)
    {
        Id = id;
        Revision = 1;
    }

    // Only formatters that see the internal member can use this constructor.
    public GeneratedInternalKeyDto(int id, int revision)
    {
        Id = id + revision;
        Revision = revision;
    }

    [Key(0)]
    public int Id { get; }

    [Key(1)]
    internal int Revision { get; }
}

// A private member with a key puts the generated formatter inside the contract.
[MessagePackObject(AllowPrivate = true)]
public sealed partial class GeneratedPrivateKeyDto(int id, int revision)
{
    [Key(1)]
    private readonly int _revision = revision;

    [Key(0)]
    public int Id { get; } = id < 0 ? id - 1 : id;

    [IgnoreMember]
    public int Revision => _revision;
}

[MessagePackObject(keyAsPropertyName: true)]
public sealed class GeneratedMapDto(int[] values)
{
    private int _total;

    public int[] Values { get; } = values;

    public int Total => _total;

    public void Add() => _total++;
}

[MessagePackObject]
public sealed class GeneratedNestedFormatterDto(int id)
{
    [Key(0)]
    public int Id { get; } = id + 1;

    [ExcludeFormatterFromSourceGeneratedResolver]
    public sealed class Handwritten : IMessagePackFormatter<GeneratedNestedFormatterDto?>
    {
        public void Serialize(
            ref MessagePackWriter writer,
            GeneratedNestedFormatterDto? value,
            MessagePackSerializerOptions options) =>
            writer.Write(value!.Id - 1);

        public GeneratedNestedFormatterDto Deserialize(
            ref MessagePackReader reader,
            MessagePackSerializerOptions options) =>
            new(reader.ReadInt32());
    }
}

public enum GeneratedPluginStatus
{
    Ready,
    Done,
}

// Loaded into a collectible context, where the enum is as unloadable as the contract.
[MessagePackObject]
public sealed class GeneratedPluginDto(GeneratedPluginStatus status, int[] values)
{
    [Key(0)]
    public GeneratedPluginStatus Status { get; } = status;

    [Key(1)]
    public int[] Values { get; } = values;
}
