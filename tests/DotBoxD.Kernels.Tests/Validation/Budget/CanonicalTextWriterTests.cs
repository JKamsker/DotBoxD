using DotBoxD.Kernels.Model;

namespace DotBoxD.Kernels.Tests.Validation.Budget;

// CanonicalTextWriter streams what CanonicalEncoding builds as nested strings. Module hashes depend on both agreeing.
public sealed class CanonicalTextWriterTests
{
    private static readonly string[] Texts =
    [
        "", "plain", "\\", "a\\b\\\\c", "line\nbreak\r\n\ttab", "\u0001\u007f\u0085", "é€", "\U0001F600", "\ud83d", "\ude00x", "s1:n;",
        new string('x', 4_000), string.Concat(Enumerable.Repeat("a\U0001F600", 2_000)), new string('\\', 300),
    ];

    [Fact]
    public void Records_have_the_same_text_length_and_hash_as_the_string_encoding()
    {
        var random = new Random(20261225);
        for (var iteration = 0; iteration < 500; iteration++)
        {
            var (record, expected) = Tree(random, depth: 6);

            using var text = CanonicalTextWriter.ForText(CancellationToken.None);
            text.Write(record);
            using var hash = CanonicalTextWriter.ForHash(CancellationToken.None);
            hash.Write(record);

            Assert.Equal(expected, text.FinishText());
            Assert.Equal(expected.Length, record.Length);
            Assert.Equal(CanonicalEncoding.HashRecords([expected]), hash.FinishHash());
        }
    }

    [Fact]
    public void Writing_stops_when_cancelled()
    {
        using var cancellation = new CancellationTokenSource();
        using var writer = CanonicalTextWriter.ForHash(cancellation.Token);
        writer.WriteLine("before");
        cancellation.Cancel();

        Assert.ThrowsAny<OperationCanceledException>(() => writer.WriteLine("after"));
    }

    // Everything here is one text, so only the check between pieces of it can stop the writer.
    [Fact]
    public void Writing_stops_in_the_middle_of_a_long_text()
    {
        using var cancellation = new CancellationTokenSource();
        using var writer = CanonicalTextWriter.ForHash(cancellation.Token);
        var record = Escaped(levels: 28);
        AdversarialInput.CancelSoon(cancellation);

        Assert.ThrowsAny<OperationCanceledException>(() => writer.Write(record));
    }

    [Fact]
    public void Records_count_together_towards_the_length_limit()
    {
        using var writer = CanonicalTextWriter.ForHash(CancellationToken.None);
        var record = Escaped(levels: 26);
        var fitting = CanonicalRecord.MaxLength / record.Length;

        for (var i = 0; i < fitting; i++)
        {
            writer.Write(record);
        }

        var refused = Assert.Throws<SandboxValidationException>(() => writer.Write(record));
        Assert.Equal("E-IR-LIMIT", Assert.Single(refused.Diagnostics).Code);
    }

    [Fact]
    public void A_line_break_counts_towards_the_length_limit()
    {
        using var writer = CanonicalTextWriter.ForHash(CancellationToken.None);
        var remaining = CanonicalRecord.MaxLength;
        for (var levels = 26; levels > 5; levels--)
        {
            for (var record = Escaped(levels); remaining >= record.Length + 2_000; remaining -= record.Length)
            {
                writer.Write(record);
            }
        }

        // What is left fits a text with its "s1234:" and ";" exactly, but not a line break after it.
        var text = new string('a', (int)remaining - 7);
        Assert.Equal(remaining, new CanonicalRecord(text).Length);
        Assert.Throws<SandboxValidationException>(() => writer.WriteLine(text));
    }

    private static CanonicalRecord Escaped(int levels)
    {
        var record = new CanonicalRecord("\\");
        for (var level = 1; level < levels; level++)
        {
            record = new CanonicalRecord(record);
        }

        return record;
    }

    private static (CanonicalRecord Record, string Expected) Tree(Random random, int depth)
    {
        var fields = new CanonicalField[random.Next(0, 4)];
        var strings = new string?[fields.Length];
        for (var i = 0; i < fields.Length; i++)
        {
            var kind = random.Next(0, 10);
            if (kind == 0)
            {
                fields[i] = (string?)null;
            }
            else if (kind < 7 && depth > 0)
            {
                (var nested, strings[i]) = Tree(random, depth - 1);
                fields[i] = nested;
            }
            else
            {
                strings[i] = Texts[random.Next(Texts.Length)];
                fields[i] = strings[i];
            }
        }

        return (new CanonicalRecord(fields), CanonicalEncoding.Record(strings));
    }
}
