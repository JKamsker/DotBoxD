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
