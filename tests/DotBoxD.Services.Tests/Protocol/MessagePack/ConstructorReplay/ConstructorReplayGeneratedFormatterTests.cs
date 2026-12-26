using System.Buffers;
using DotBoxD.Codecs.MessagePack;
using DotBoxD.Services.Tests.GeneratedFixtures.ConstructorReplay;
using MessagePack;
using MessagePack.Resolvers;
using Xunit;

namespace DotBoxD.Services.Tests.Protocol.MessagePack.ConstructorReplay;

public sealed class ConstructorReplayGeneratedFormatterTests
{
    private readonly MessagePackRpcSerializer _serializer = new();

    [Fact]
    public void Contracts_use_source_generated_formatters() =>
        Assert.Same(
            typeof(GeneratedChangingDto).Assembly,
            _serializer.Options.Resolver.GetFormatter<GeneratedChangingDto>()!.GetType().Assembly);

    [Fact]
    public void Changing_value_fails_closed()
    {
        Assert.Equal(5, RoundTrip(new GeneratedChangingDto(5)).Id);
        AssertFailsClosed(new GeneratedChangingDto(-5));
    }

    [Fact]
    public void Parameters_bound_by_member_name_round_trip()
    {
        var value = RoundTrip(new GeneratedNameBoundDto("a", "b"));

        Assert.Equal("a", value.Name);
        Assert.Equal("b", value.DisplayName);
    }

    [Fact]
    public void Widened_parameter_is_validated()
    {
        Assert.Equal(5, RoundTrip(new GeneratedWideningDto(5)).Id);
        AssertFailsClosed(new GeneratedWideningDto(-5));
    }

    [Fact]
    public void Public_constructor_wins_over_a_longer_private_one() =>
        AssertFailsClosed(new GeneratedPrivateConstructorDto("a"));

    [Fact]
    public void Constructor_that_binds_an_internal_key_is_validated() =>
        AssertFailsClosed(new GeneratedInternalKeyDto(7, 3));

    [Fact]
    public void Formatter_generated_inside_its_contract_is_validated()
    {
        Assert.Equal(
            typeof(GeneratedPrivateKeyDto),
            _serializer.Options.Resolver.GetFormatter<GeneratedPrivateKeyDto>()!.GetType().DeclaringType);
        Assert.Equal(3, RoundTrip(new GeneratedPrivateKeyDto(5, 3)).Revision);
        AssertFailsClosed(new GeneratedPrivateKeyDto(-5, 3));
    }

    [Fact]
    public void Lost_computed_state_fails_closed_after_warmup()
    {
        var value = new GeneratedMapDto([1]);
        for (var i = 0; i < SerializedConstructorReplay.CompilationThreshold; i++)
        {
            _serializer.Serialize(new ArrayBufferWriter<byte>(), value);
        }

        value.Add();

        AssertFailsClosed(value);
    }

    [Fact]
    public void Handwritten_formatter_nested_in_its_contract_owns_construction()
    {
        var serializer = MessagePackRpcSerializer.CreateWithResolver(
            CompositeResolver.Create(new GeneratedNestedFormatterDto.Handwritten()));
        var writer = new ArrayBufferWriter<byte>();

        serializer.Serialize(writer, new GeneratedNestedFormatterDto(5));

        Assert.Equal(6, serializer.Deserialize<GeneratedNestedFormatterDto>(writer.WrittenMemory).Id);
    }

    private T RoundTrip<T>(T value)
    {
        var writer = new ArrayBufferWriter<byte>();
        _serializer.Serialize(writer, value);
        return _serializer.Deserialize<T>(writer.WrittenMemory);
    }

    private void AssertFailsClosed<T>(T value)
    {
        var exception = Assert.Throws<MessagePackSerializationException>(
            () => _serializer.Serialize(new ArrayBufferWriter<byte>(), value));
        Assert.Contains("constructor-bound get-only values", exception.Message);
    }
}
