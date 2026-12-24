using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace DotBoxD.Isolation;

[SupportedOSPlatform("windows")]
internal sealed class WindowsEnvironment : IDisposable
{
    private WindowsEnvironment(IntPtr pointer) => Pointer = pointer;

    public IntPtr Pointer { get; }

    public static WindowsEnvironment Create(
        WorkerLaunchRequest request,
        WorkerIpcAuthenticator? authenticator,
        WindowsAppContainerProfile appContainer)
    {
        if (!WindowsNative.CreateEnvironmentBlock(out var pointer, IntPtr.Zero, inherit: false))
        {
            var error = Marshal.GetLastWin32Error();
            throw new Win32Exception(error, $"Unable to create the worker environment block (Win32 error {error}).");
        }

        try
        {
            var entries = ReadTemplate(pointer);
            var environment = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in entries)
            {
                var separator = entry.StartsWith('=') ? entry.IndexOf('=', 1) : entry.IndexOf('=');
                if (separator > 0 && (entry.StartsWith('=') || IsHostVariable(entry[..separator])))
                {
                    environment[entry[..separator]] = entry[(separator + 1)..];
                }
            }

            foreach (var (name, value) in request.EnvironmentVariables)
            {
                environment[name] = value;
            }

            if (authenticator is { } workerAuthenticator)
            {
                environment["DOTBOXD_WORKER_AUTH"] = workerAuthenticator.ExportToken();
            }

            // Starting an AppContainer process, Windows appends Packages\<profile>\AC to this value and points TEMP
            // and TMP below the result. It must therefore be the folder that holds Packages, not the profile's own.
            environment["LOCALAPPDATA"] = LocalAppDataRoot(appContainer.FolderPath);
            environment["TEMP"] = Path.Combine(appContainer.FolderPath, "Temp");
            environment["TMP"] = environment["TEMP"];
            environment["USERPROFILE"] = appContainer.FolderPath;
            environment["APPDATA"] = Path.Combine(appContainer.FolderPath, "Roaming");
            // CreateProcess expects names sorted case-insensitively, independent of locale.
            var block = string.Join('\0', environment
                .OrderBy(entry => entry.Key, StringComparer.OrdinalIgnoreCase)
                .Select(entry => $"{entry.Key}={entry.Value}")) + "\0\0";
            return new WindowsEnvironment(Marshal.StringToHGlobalUni(block));
        }
        finally
        {
            WindowsNative.DestroyEnvironmentBlock(pointer);
        }
    }

    public void Dispose() => Marshal.FreeHGlobal(Pointer);

    private static IReadOnlyList<string> ReadTemplate(IntPtr pointer)
    {
        var entries = new List<string>();
        var offset = 0;
        while (true)
        {
            var builder = new StringBuilder();
            while (true)
            {
                var character = (char)Marshal.ReadInt16(pointer, offset);
                offset += sizeof(char);
                if (character == '\0')
                {
                    break;
                }

                builder.Append(character);
            }

            if (builder.Length == 0)
            {
                return entries;
            }

            entries.Add(builder.ToString());
        }
    }

    /// <summary>The local application data folder above a profile's <c>Packages\&lt;profile&gt;\AC</c> folder.</summary>
    private static string LocalAppDataRoot(string profileFolder)
        => Path.GetFullPath(Path.Combine(profileFolder, "..", "..", ".."));

    private static bool IsHostVariable(string name)
        => name.Equals("SystemRoot", StringComparison.OrdinalIgnoreCase) ||
           name.Equals("WINDIR", StringComparison.OrdinalIgnoreCase) ||
           name.Equals("PATH", StringComparison.OrdinalIgnoreCase);
}
