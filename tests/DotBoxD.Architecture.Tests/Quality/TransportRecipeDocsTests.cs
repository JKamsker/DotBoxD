namespace DotBoxD.Architecture.Tests;

/// <summary>Keeps the TLS code readers copy from the docs identical to the code the TLS tests run.</summary>
public sealed class TransportRecipeDocsTests
{
    [Theory]
    [InlineData("TlsServerTransport.cs")]
    [InlineData("TlsClient.cs")]
    public void Transport_security_page_publishes_the_tested_code(string fileName)
    {
        var root = ArchTestSupport.RepositoryRoot();
        var source = File.ReadAllLines(Path.Combine(root, "tests/DotBoxD.Services.Tests/Transport/Security", fileName));
        var page = File.ReadAllText(Path.Combine(root, "docs-site/src/content/docs/security/transport.md"))
            .ReplaceLineEndings("\n");

        // The page leaves out the namespace and the comment that points back to the page.
        var usings = source.Where(static line => line.StartsWith("using ", StringComparison.Ordinal));
        var type = source.SkipWhile(static line => !line.StartsWith("public ", StringComparison.Ordinal));
        var expected = "```csharp\n" + string.Join('\n', [.. usings, "", .. type]) + "\n```";

        Assert.True(
            page.Contains(expected, StringComparison.Ordinal),
            $"docs-site/src/content/docs/security/transport.md does not contain the current code of {fileName}.");
    }
}
