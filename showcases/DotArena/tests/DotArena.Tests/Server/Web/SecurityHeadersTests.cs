using System.Text.RegularExpressions;

namespace DotArena.Tests.Server.Web;

// The operator token lives in sessionStorage on the same origin as the plugin panel, so every page is sent with a
// policy that allows only this origin's own script files: no inline script, handler attribute or eval.
public sealed class SecurityHeadersTests(ArenaServerProcess server) : IClassFixture<ArenaServerProcess>
{
    private static readonly TimeSpan RegexTimeout = TimeSpan.FromSeconds(1);

    [Theory]
    [InlineData("/")]
    [InlineData("/operator.html")]
    [InlineData("/operator")]
    [InlineData("/no-such-page")]
    public async Task Every_page_is_sent_with_a_strict_content_security_policy(string path)
    {
        using var response = await server.Client.GetAsync(new Uri(path, UriKind.Relative));

        // One policy only: Blazor would otherwise add a second header with its own frame-ancestors 'self'.
        var policy = Directives(Assert.Single(response.Headers.GetValues("Content-Security-Policy")));
        Assert.Equal(["'none'"], policy["default-src"]);
        Assert.Equal(["'self'"], policy["script-src"]);
        Assert.Equal(["'self'"], policy["style-src"]);
        Assert.Equal(["'self'"], policy["connect-src"]);
        Assert.Equal(["'none'"], policy["object-src"]);
        Assert.Equal(["'self'"], policy["base-uri"]);
        Assert.Equal(["'none'"], policy["form-action"]);
        Assert.Equal(["'none'"], policy["frame-ancestors"]);
        Assert.DoesNotContain(policy.Values.SelectMany(v => v), v => v.Contains("eval", StringComparison.Ordinal));
        Assert.DoesNotContain(
            policy.Where(d => d.Key != "style-src-attr").SelectMany(d => d.Value),
            v => v == "'unsafe-inline'" || v == "*" || v.EndsWith(':'));

        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal("DENY", Assert.Single(response.Headers.GetValues("X-Frame-Options")));
        Assert.Equal("no-referrer", Assert.Single(response.Headers.GetValues("Referrer-Policy")));
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/operator.html")]
    public async Task No_page_carries_inline_script_style_or_event_handlers(string path)
    {
        var html = await server.Client.GetStringAsync(new Uri(path, UriKind.Relative));

        var scripts = Regex.Matches(
            html,
            @"<script\b(?<attributes>[^>]*)>(?<body>.*?)</script\s*>",
            RegexOptions.Singleline | RegexOptions.IgnoreCase | RegexOptions.ExplicitCapture,
            RegexTimeout);
        Assert.NotEmpty(scripts);
        foreach (Match script in scripts)
        {
            Assert.Matches(@"\ssrc=""[a-z_][\w./-]*""", script.Groups["attributes"].Value);
            Assert.True(string.IsNullOrWhiteSpace(script.Groups["body"].Value), "inline script body: " + script.Value);
        }

        Assert.DoesNotMatch(new Regex(@"<style\b", RegexOptions.IgnoreCase, RegexTimeout), html);
        Assert.DoesNotMatch(
            new Regex(@"<[a-z][^>]*\s(on[a-z]+|style)\s*=", RegexOptions.IgnoreCase | RegexOptions.ExplicitCapture, RegexTimeout),
            html);
        Assert.DoesNotContain("javascript:", html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task The_game_page_keeps_blazors_reconnect_dialog_out_of_the_page()
    {
        // Without an element of this id, blazor.web.js builds its own dialog with an inline <style> the policy refuses.
        var html = await server.Client.GetStringAsync(new Uri("/", UriKind.Relative));

        Assert.Contains("id=\"components-reconnect-modal\"", html, StringComparison.Ordinal);
    }

    private static Dictionary<string, string[]> Directives(string policy)
        => policy.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(d => d.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .ToDictionary(d => d[0], d => d[1..], StringComparer.Ordinal);
}
