namespace DotBoxD.Kernels.Tests._TestSupport;

/// <summary>Creates a private cache root even when the shell allows group writes by default.</summary>
internal sealed class TemporaryCacheDirectory : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("dotboxd-cache-").FullName;

    public void Dispose()
    {
        if (Directory.Exists(Path))
        {
            Directory.Delete(Path, recursive: true);
        }
    }
}
