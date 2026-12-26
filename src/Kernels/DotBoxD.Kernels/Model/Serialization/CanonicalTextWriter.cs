using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace DotBoxD.Kernels.Model;

/// <summary>
/// Writes <see cref="CanonicalRecord"/>s as text in small pieces, to a hash or to a string. The text is exactly what
/// <see cref="CanonicalEncoding"/> produces for the same fields.
/// </summary>
internal sealed class CanonicalTextWriter : IDisposable
{
    private const int BufferLength = 2048;

    private readonly CancellationToken _cancellationToken;
    private readonly StringBuilder? _text;
    private readonly IncrementalHash? _hash;
    private readonly Encoder? _encoder;
    private readonly byte[] _bytes = [];
    private readonly char[] _buffer = new char[BufferLength];
    private int _buffered;
    private long _written;

    private CanonicalTextWriter(StringBuilder? text, IncrementalHash? hash, CancellationToken cancellationToken)
    {
        _cancellationToken = cancellationToken;
        _text = text;
        _hash = hash;
        if (hash is not null)
        {
            _encoder = Encoding.UTF8.GetEncoder();
            _bytes = new byte[Encoding.UTF8.GetMaxByteCount(BufferLength)];
        }
    }

    public static CanonicalTextWriter ForText(CancellationToken cancellationToken)
        => new(new StringBuilder(), hash: null, cancellationToken);

    public static CanonicalTextWriter ForHash(CancellationToken cancellationToken)
        => new(text: null, IncrementalHash.CreateHash(HashAlgorithmName.SHA256), cancellationToken);

    /// <summary>Writes one record and a line break.</summary>
    public void WriteLine(params CanonicalField[] fields)
    {
        var record = new CanonicalRecord(fields);
        CountWritten(record.Length + 1);
        WriteRecord(record, outerEscapes: 0);
        Append('\n');
    }

    public void Write(CanonicalRecord record)
    {
        CountWritten(record.Length);
        WriteRecord(record, outerEscapes: 0);
    }

    public string FinishText()
    {
        Flush(last: true);
        return _text!.ToString();
    }

    public string FinishHash()
    {
        Flush(last: true);
        return Convert.ToHexString(_hash!.GetHashAndReset()).ToLowerInvariant();
    }

    public void Dispose() => _hash?.Dispose();

    /// <summary>Length of the "s123:" that precedes a field whose escaped text has the given length.</summary>
    public static int HeaderLength(long length)
    {
        var digits = 1;
        for (; length >= 10; length /= 10)
        {
            digits++;
        }

        return digits + 2;
    }

    public static (long Length, long Backslashes) MeasureEscaped(string text)
    {
        long length = text.Length;
        long backslashes = 0;
        foreach (var character in text)
        {
            if (character == '\\')
            {
                length++;
                backslashes += 2;
            }
            else if (char.IsControl(character))
            {
                length += character is '\r' or '\n' or '\t' ? 1 : 5;
                backslashes++;
            }
        }

        return (length, backslashes);
    }

    private void CountWritten(long length)
    {
        _written += length;
        CanonicalRecord.ThrowIfTooLong(_written);
    }

    // outerEscapes counts the fields around this record: each of them escapes the record's text once more.
    private void WriteRecord(CanonicalRecord record, int outerEscapes)
    {
        ModuleWalk.Enter(_cancellationToken);
        foreach (var field in record.Fields)
        {
            if (field.Text is null && field.Record is null)
            {
                Append("n;");
                continue;
            }

            Append('s');
            Append(field.MeasureEscaped().Length.ToString(CultureInfo.InvariantCulture));
            Append(':');
            if (field.Record is { } nested)
            {
                WriteRecord(nested, outerEscapes + 1);
            }
            else
            {
                WriteEscaped(field.Text!, outerEscapes);
            }

            Append(';');
        }
    }

    private void WriteEscaped(string text, int outerEscapes)
    {
        foreach (var character in text)
        {
            if (character == '\\')
            {
                AppendBackslashes(2, outerEscapes);
            }
            else if (!char.IsControl(character))
            {
                Append(character);
            }
            else
            {
                AppendBackslashes(1, outerEscapes);
                switch (character)
                {
                    case '\r':
                        Append('r');
                        break;
                    case '\n':
                        Append('n');
                        break;
                    case '\t':
                        Append('t');
                        break;
                    default:
                        Append('u');
                        Append(((int)character).ToString("x4", CultureInfo.InvariantCulture));
                        break;
                }
            }
        }
    }

    // Cannot overflow: the record's length includes these characters and was checked before writing began.
    private void AppendBackslashes(long count, int outerEscapes)
    {
        count <<= outerEscapes;
        while (count > 0)
        {
            if (_buffered == BufferLength)
            {
                Flush(last: false);
            }

            var part = (int)Math.Min(count, BufferLength - _buffered);
            _buffer.AsSpan(_buffered, part).Fill('\\');
            _buffered += part;
            count -= part;
        }
    }

    private void Append(string text)
    {
        foreach (var character in text)
        {
            Append(character);
        }
    }

    private void Append(char character)
    {
        if (_buffered == BufferLength)
        {
            Flush(last: false);
        }

        _buffer[_buffered++] = character;
    }

    private void Flush(bool last)
    {
        _cancellationToken.ThrowIfCancellationRequested();
        var text = _buffer.AsSpan(0, _buffered);
        _buffered = 0;
        if (_hash is null)
        {
            _text!.Append(text);
            return;
        }

        var count = _encoder!.GetBytes(text, _bytes, flush: last);
        _hash.AppendData(_bytes.AsSpan(0, count));
    }
}
