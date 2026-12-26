using System.Globalization;
using System.Text;

namespace DotBoxD.Capabilities;

/// <summary>Why a capability check was denied. New reasons may be added, and the numeric order has no meaning.</summary>
public enum CapabilityDenialReason
{
    /// <summary>The check was allowed.</summary>
    None,

    /// <summary>No host session was supplied, so nothing can be authorized.</summary>
    SessionMissing,

    /// <summary>The session, or the package being installed, has another plugin id or version than the policy.</summary>
    IdentityMismatch,

    /// <summary>The policy was revoked or replaced, the session was revoked, or the session was opened against another policy snapshot.</summary>
    PolicyNotCurrent,

    /// <summary>
    /// The policy does not list the capability in <see cref="CapabilityPolicy.Requested"/>, so a grant for it has no
    /// effect. The host fills that list, so it can lack a capability that the package does request.
    /// </summary>
    NotRequested,

    /// <summary>No grant covers the capability id.</summary>
    NotGranted,

    /// <summary>A grant covers the check, but it has expired.</summary>
    GrantExpired,

    /// <summary>The grants for the capability, active or expired, are for other resources.</summary>
    ResourceNotGranted,

    /// <summary>The grants for this resource, active or expired, are for other actions.</summary>
    ActionNotGranted
}

/// <summary>
/// Host-side explanation of one capability check. <see cref="Detail"/> names grants, resources and
/// expiry times from the host's policy: show it to the host's operator, not to the plugin.
/// </summary>
/// <param name="CapabilityId">Capability that was checked.</param>
/// <param name="Allowed">Whether the check is allowed.</param>
/// <param name="Reason">Machine-readable reason, or <see cref="CapabilityDenialReason.None"/> when allowed.</param>
/// <param name="Detail">Operator-facing sentence. The wording is not a stable contract; match on <paramref name="Reason"/>.</param>
/// <param name="Resource">Resource that was checked, or <see langword="null"/> when only the capability id was.</param>
/// <param name="Action">Action that was checked, or <see langword="null"/> when only the capability id was.</param>
public sealed record CapabilityExplanation(
    string CapabilityId,
    bool Allowed,
    CapabilityDenialReason Reason,
    string Detail,
    string? Resource = null,
    string? Action = null)
{
    private readonly string _detail = Printable(Detail);

    /// <summary>
    /// Operator-facing sentence. The plugin chooses some of the names in it, so control, format and line-separator
    /// characters are replaced to keep them from forging a log line. The other properties hold the names unchanged.
    /// </summary>
    public string Detail
    {
        get => _detail;
        init => _detail = Printable(value);
    }

    private static string Printable(string text)
    {
        if (text is null)
        {
            throw new ArgumentNullException(nameof(Detail));
        }

        var printable = new StringBuilder(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            var category = CharUnicodeInfo.GetUnicodeCategory(text, i);
            var isPair = char.IsSurrogatePair(text, i);
            if (category is UnicodeCategory.Control or UnicodeCategory.Format
                or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)
            {
                printable.Append('\uFFFD');
            }
            else
            {
                printable.Append(text, i, isPair ? 2 : 1);
            }

            i += isPair ? 1 : 0;
        }

        // The unchanged text is returned as is, so explanations that share a long text do not each copy it.
        return printable.Equals(text.AsSpan()) ? text : printable.ToString();
    }
}
