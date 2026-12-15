namespace DotBoxD.Kernels.Runtime;

/// <summary>
/// Test seam for the IR file bindings. File access itself goes through the pinned-directory
/// primitives in <see cref="PinnedFiles.PinnedDirectory"/>, shared with the capability storage broker.
/// </summary>
internal static class SafeFileNoFollow
{
    private static readonly AsyncLocal<Action?> BeforeUnixReadOpenForTests = new();

    internal static IDisposable UseBeforeUnixReadOpenForTests(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);

        var previous = BeforeUnixReadOpenForTests.Value;
        BeforeUnixReadOpenForTests.Value = action;
        return new UnixReadOpenScope(previous);
    }

    /// <summary>Invoked immediately before an IR read opens its leaf file on Unix.</summary>
    internal static void InvokeBeforeUnixReadOpenForTests()
    {
        if (!OperatingSystem.IsWindows())
        {
            BeforeUnixReadOpenForTests.Value?.Invoke();
        }
    }

    private sealed class UnixReadOpenScope(Action? previous) : IDisposable
    {
        public void Dispose() => BeforeUnixReadOpenForTests.Value = previous;
    }
}
