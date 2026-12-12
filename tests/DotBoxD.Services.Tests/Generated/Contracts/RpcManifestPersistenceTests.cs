using System.Globalization;
using System.Text;
using Shared;
using Xunit;

namespace DotBoxD.Services.Tests.Generated;

public sealed class RpcManifestPersistenceTests
{
    [Fact]
    public void Generated_manifest_can_be_saved_and_used_as_the_next_compatibility_baseline()
    {
        var current = RpcContractManifest.Create(typeof(IGameService).Assembly);
        var previous = RpcContractManifest.Deserialize(current.Serialize());

        Assert.NotEmpty(previous.Services);
        Assert.Equal(current.Serialize(), previous.Serialize());
        Assert.Equal(current.Fingerprint, previous.Fingerprint);
        Assert.Empty(current.Diff(previous));
        current.EnsureCompatibleWith(previous);
    }

    [Fact]
    public void Round_trip_preserves_service_boundaries_order_empty_services_and_arbitrary_text()
    {
        var original = new RpcContractManifest([
            new RpcContractService("z/β", "I|Catalog", [
                new RpcContractMethod("get\nprice", "System.String|a\rb"),
                new RpcContractMethod("a", "📕")]),
            new RpcContractService("empty", "IEmpty", []),
            new RpcContractService("α", "Other", [new RpcContractMethod("a", "v2")]),
        ]);

        var parsed = RpcContractManifest.Deserialize(original.Serialize());

        Assert.Equal(original.Serialize(), parsed.Serialize());
        Assert.Empty(parsed.Services[1].Methods);
        Assert.Equal("📕", parsed.Services[0].Methods[1].Signature);
    }

    [Theory]
    [InlineData("manifest|1")]
    [InlineData("manifest|1\n")]
    [InlineData("manifest|1\r\n")]
    public void Empty_manifest_accepts_common_file_endings(string text)
        => Assert.Equal("manifest|1\n", RpcContractManifest.Deserialize(text).Serialize());

    [Fact]
    public void A_handwritten_baseline_identifies_a_removed_method()
    {
        var previous = RpcContractManifest.Deserialize("manifest|1\r\nservice|YQ==|SUE=\r\nmethod|Yg==|djE=");
        var current = new RpcContractManifest([]);

        var change = Assert.Single(current.Diff(previous));

        Assert.Equal("a/b", change.Contract);
        Assert.Equal("v1", change.PreviousSignature);
        Assert.Equal(RpcContractChangeKind.Removed, change.Kind);
        Assert.Throws<InvalidOperationException>(() => current.EnsureCompatibleWith(previous));
    }

    [Fact]
    public void A_different_format_version_stays_visible_to_compatibility_checks()
    {
        var current = new RpcContractManifest([]);
        var previous = RpcContractManifest.Deserialize("manifest|42\n");

        Assert.Equal(42, previous.FormatVersion);
        Assert.Equal(RpcContractChangeKind.UnsupportedVersion, Assert.Single(current.Diff(previous)).Kind);
        Assert.Throws<InvalidOperationException>(() => current.EnsureCompatibleWith(previous));
    }

    [Fact]
    public void Version_formatting_is_independent_of_the_callers_culture()
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            culture.NumberFormat.NegativeSign = "minus";
            CultureInfo.CurrentCulture = culture;
            var manifest = new RpcContractManifest([]) { FormatVersion = -1 };
            Assert.Equal("manifest|-1\n", manifest.Serialize());
            Assert.Equal(-1, RpcContractManifest.Deserialize(manifest.Serialize()).FormatVersion);
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("unsupported|1")]
    [InlineData("manifest|")]
    [InlineData("manifest|1|extra")]
    [InlineData("manifest|1\nmanifest|1")]
    [InlineData("manifest|1\n\n")]
    [InlineData("manifest|1\nmethod|Yg==|djE=")]
    [InlineData("manifest|1\nservice|YQ==")]
    [InlineData("manifest|1\nservice|YQ==|SUE=|extra")]
    [InlineData("manifest|1\nunknown|YQ==|SUE=")]
    [InlineData("manifest|1\nservice|!|SUE=")]
    [InlineData("manifest|1\nservice|/w==|SUE=")]
    [InlineData("manifest|1\nservice|IA==|SUE=")]
    [InlineData("manifest|1\nservice|YQ==|SUE=\nmethod|Yg==|")]
    [InlineData("manifest|1\nservice|YQ==|SUE=\nmethod|Yg==|djE=\nmethod|Yg==|djI=")]
    public void Malformed_files_never_produce_a_partial_baseline(string text)
        => Assert.Throws<FormatException>(() => RpcContractManifest.Deserialize(text));

    [Fact]
    public void Invalid_service_metadata_points_at_the_service_line_even_with_following_methods()
    {
        const string text = "manifest|1\nservice|IA==|SUE=\nmethod|Yg==|djE=\nmethod|Yw==|djI=";
        var error = Assert.Throws<FormatException>(() => RpcContractManifest.Deserialize(text));

        Assert.Contains("line 2", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Null_text_is_an_argument_error()
        => Assert.Equal("text", Assert.Throws<ArgumentNullException>(() => RpcContractManifest.Deserialize(null!)).ParamName);

    [Fact]
    public void Serialization_does_not_replace_an_invalid_surrogate_in_a_contract_name()
    {
        var manifest = new RpcContractManifest([new RpcContractService("a\uD800", "IA", [])]);
        Assert.Throws<EncoderFallbackException>(() => manifest.Serialize());
    }
}
