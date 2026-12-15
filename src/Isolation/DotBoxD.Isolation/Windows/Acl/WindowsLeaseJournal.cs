using System.Runtime.Versioning;
using System.Security.Principal;
using System.Text;

namespace DotBoxD.Isolation;

internal sealed record WindowsLeaseGrant(bool Writable, WindowsFileId Id, string Path);

internal sealed record WindowsLeaseBaseline(WindowsFileId Id, string Sid);

/// <summary>A lease as recorded on disk, used to undo grants after a host crash.</summary>
internal sealed record WindowsLeaseRecord(
    string FilePath,
    string ProfileName,
    SecurityIdentifier Sid,
    IReadOnlyList<WindowsLeaseGrant> Grants,
    IReadOnlyList<WindowsLeaseBaseline> Baseline);

/// <summary>
/// Append-only, write-through record of one lease in a host-controlled directory. Every grant is
/// recorded before its DACL is written, so a crash at any point leaves enough to undo it.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class WindowsLeaseJournal : IDisposable
{
    private const string Extension = ".lease";
    private readonly FileStream _stream;

    private WindowsLeaseJournal(string path, FileStream stream)
    {
        FilePath = path;
        _stream = stream;
    }

    public string FilePath { get; }

    public static WindowsLeaseJournal Begin(string stateDirectory, string profileName, SecurityIdentifier sid)
    {
        Directory.CreateDirectory(stateDirectory);
        var path = Path.Combine(stateDirectory, profileName + Extension);
        var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read, 4096,
            FileOptions.WriteThrough);
        var journal = new WindowsLeaseJournal(path, stream);
        try
        {
            journal.Append($"profile\t{profileName}");
            journal.Append($"sid\t{sid.Value}");
            return journal;
        }
        catch
        {
            journal.Dispose();
            File.Delete(path);
            throw;
        }
    }

    public void RecordGrant(WindowsLeaseGrant grant)
        => Append($"grant\t{(grant.Writable ? 'w' : 'r')}\t{grant.Id}\t{grant.Path}");

    public void RecordBaseline(WindowsLeaseBaseline baseline) => Append($"baseline\t{baseline.Id}\t{baseline.Sid}");

    /// <summary>Removes the record once every grant and the profile are gone.</summary>
    public void Complete()
    {
        _stream.Dispose();
        File.Delete(FilePath);
    }

    public void Dispose() => _stream.Dispose();

    public static IReadOnlyList<WindowsLeaseRecord> ReadAll(string stateDirectory)
    {
        if (!Directory.Exists(stateDirectory))
        {
            return [];
        }

        var records = new List<WindowsLeaseRecord>();
        foreach (var file in Directory.EnumerateFiles(stateDirectory, "*" + Extension))
        {
            if (TryRead(file) is { } record)
            {
                records.Add(record);
            }
        }

        return records;
    }

    public static void Delete(WindowsLeaseRecord record) => File.Delete(record.FilePath);

    private static WindowsLeaseRecord? TryRead(string file)
    {
        string[] lines;
        try
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            lines = reader.ReadToEnd().Split('\n');
        }
        catch (IOException)
        {
            return null;
        }

        string? profile = null;
        SecurityIdentifier? sid = null;
        var grants = new List<WindowsLeaseGrant>();
        var baseline = new List<WindowsLeaseBaseline>();
        foreach (var line in lines)
        {
            var fields = line.TrimEnd('\r').Split('\t');
            switch (fields)
            {
                case ["profile", var name]:
                    profile = name;
                    break;
                case ["sid", var value] when TryParseSid(value, out var parsed):
                    sid = parsed;
                    break;
                case ["grant", var mode, var id, var path] when WindowsFileId.TryParse(id, out var fileId):
                    grants.Add(new WindowsLeaseGrant(mode == "w", fileId, path));
                    break;
                case ["baseline", var id, var value] when WindowsFileId.TryParse(id, out var fileId):
                    baseline.Add(new WindowsLeaseBaseline(fileId, value));
                    break;
            }
        }

        return profile is not null && sid is not null &&
            string.Equals(Path.GetFileNameWithoutExtension(file), profile, StringComparison.OrdinalIgnoreCase)
            ? new WindowsLeaseRecord(file, profile, sid, grants, baseline)
            : null;
    }

    private static bool TryParseSid(string value, out SecurityIdentifier? sid)
    {
        try
        {
            sid = new SecurityIdentifier(value);
            return true;
        }
        catch (ArgumentException)
        {
            sid = null;
            return false;
        }
    }

    private void Append(string line)
    {
        var bytes = Encoding.UTF8.GetBytes(line + "\n");
        _stream.Write(bytes);
        _stream.Flush(flushToDisk: true);
    }
}
