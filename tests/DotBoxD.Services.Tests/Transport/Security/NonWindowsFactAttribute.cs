using Xunit;

namespace DotBoxD.Services.Tests.Transport.Security;

/// <summary>Skips a fact on Windows and reports the reason.</summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class NonWindowsFactAttribute : FactAttribute
{
    public NonWindowsFactAttribute(string reason)
    {
        if (OperatingSystem.IsWindows())
        {
            Skip = reason;
        }
    }
}
