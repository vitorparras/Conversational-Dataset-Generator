using System.Globalization;
using System.Text;
using Core.Ingestion.Reading;
using Core.Tests.Support.Harness;
using CsCheck;

namespace Core.Ingestion.Tests;

/// <summary>
/// Every reader of the installation, fed files broken in every way the generators know, gives one of the two outcomes and never an exception.
/// A pull request runs the declared cases; the night raises them and keeps the file CsCheck reduced, made only of synthetic bytes, with the message that names the seed.
/// </summary>
public sealed class ReaderFuzzTests
{
    private const string CasesVariable = "CDG_FUZZ_CASES";
    private const string FolderVariable = "CDG_FUZZ_DIR";
    private const string BrokenFile = "arquivo-que-quebrou.bin";
    private const string FailureFile = "falha.txt";

    private static readonly TimeSpan NightDeadline = TimeSpan.FromMinutes(15);

    private static readonly byte[][] Tokens =
    [
        .. new[] { "{", "}", "[", "]", "\"", ",", ":", "\\", "\\u0000", "\\ud800", "null", "true", "-0", "1e999", "\"formato\"", "\"mensagens\"", "\"cdg-conversa/1\"" }
            .Select(Encoding.UTF8.GetBytes),
        [0xEF, 0xBB, 0xBF],
        [0xFF, 0xFE],
        [0xC0, 0x80],
        [0xF4, 0x90, 0x80, 0x80],
    ];

    private static readonly Gen<Edit> Edits =
        Gen.Select(Gen.Enum<EditKind>(), Gen.Int[0, int.MaxValue], Gen.Int[0, 64], Gen.Int[0, Tokens.Length - 1], Gen.Byte, (kind, at, length, token, value) => new Edit(kind, at, length, token, value));

    private static readonly Gen<byte[]> Mutated =
        Gen.Select(ReaderInvariantsTests.Messages, Edits.List[1, 16], (messages, edits) => Applied(Encoding.UTF8.GetBytes(ReaderInvariantsTests.Document(messages)), edits));

    private static readonly Gen<byte[]> Files = Gen.OneOf(Mutated, Gen.Byte.Array[0, 64 * 1024]);

    private enum EditKind
    {
        Replace,
        Insert,
        Delete,
        Cut,
        Duplicate,
        Token,
        Nest,
    }

    [Fact]
    [Trait("Kind", "Fuzz")]
    public void BrokenFilesAreAlwaysOneOfTheTwoOutcomesInEveryReader() =>
        Fuzz(Installed(), Files, Budget(Environment.GetEnvironmentVariable(CasesVariable)), Environment.GetEnvironmentVariable(FolderVariable));

    /// <summary>The generator counts down, so the input CsCheck reduces to is the longest that breaks the reader, not the shortest one tried.</summary>
    [Fact]
    public void AReaderThatThrowsLeavesTheFileCsCheckReducedAndOnlyTheMessageWithTheSeed()
    {
        var folder = Directory.CreateTempSubdirectory("cdg-fuzz-");
        try
        {
            var failure = Assert.ThrowsAny<Exception>(() => Fuzz([new ThrowingReader()], Gen.Int[0, 100].Select(count => new byte[100 - count]), PropertyBudget.Declared, folder.FullName));

            var kept = File.ReadAllBytes(Path.Combine(folder.FullName, BrokenFile));
            Assert.Throws<InvalidOperationException>(() => new ThrowingReader().Read(kept));
            Assert.Equal(FailedSample.CounterexampleIn(failure.Message), Check.Print(kept));
            var written = File.ReadAllText(Path.Combine(folder.FullName, FailureFile));
            Assert.Contains(PropertyRunner.SeedVariable, written, StringComparison.Ordinal);
            Assert.Equal(failure.Message, written);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public void AFailureWithNoFileThatBrokeAReaderLeavesOnlyItsMessage()
    {
        var folder = Directory.CreateTempSubdirectory("cdg-fuzz-");
        try
        {
            var late = new PropertyBudget(Cases: 1000, Deadline: TimeSpan.FromMilliseconds(200));

            var failure = Assert.Throws<TimeoutException>(() => Fuzz([new SlowReader()], Gen.Int[0, 10].Select(length => new byte[length]), late, folder.FullName));

            Assert.Equal(failure.Message, File.ReadAllText(Path.Combine(folder.FullName, FailureFile)));
            Assert.False(File.Exists(Path.Combine(folder.FullName, BrokenFile)));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    private static void Fuzz(IReadOnlyList<ISourceReader> readers, Gen<byte[]> files, PropertyBudget budget, string? folder)
    {
        // CsCheck prints the input it reduced to when it builds the failure, so the print keeps that input.
        byte[]? reduced = null;
        try
        {
            new PropertyRunner(Environment.GetEnvironmentVariable, budget, TestContext.Current.SendDiagnosticMessage).Check(
                files,
                bytes =>
                {
                    foreach (var reader in readers)
                    {
                        var outcome = reader.Read(bytes);
                        Assert.True((outcome.Material is null) != (outcome.Reason is null));
                        reader.Recognizes(bytes.AsSpan(0, Math.Min(bytes.Length, reader.Limits.HeadBytes)));
                    }
                },
                bytes =>
                {
                    reduced = bytes;
                    return Check.Print(bytes);
                });
        }
        catch (Exception failure) when (folder is not null)
        {
            // Only the message, with the seed: the stack carries the paths of the runner.
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, FailureFile), failure.Message);
            if (failure is CsCheckException && reduced is { } bytes)
            {
                File.WriteAllBytes(Path.Combine(folder, BrokenFile), bytes);
            }

            throw;
        }
    }

    private static PropertyBudget Budget(string? cases) =>
        cases is null ? PropertyBudget.Declared : new(int.Parse(cases, CultureInfo.InvariantCulture), NightDeadline);

    private static ISourceReader[] Installed()
    {
        var readers = SourceReaders.Default();
        return [.. readers.Formats.Select(format => readers.TryGet(format, out var reader) ? reader : throw new InvalidOperationException($"No reader for {format}."))];
    }

    private static byte[] Applied(byte[] document, List<Edit> edits)
    {
        var bytes = new List<byte>(document);
        foreach (var edit in edits)
        {
            var at = edit.At % (bytes.Count + 1);
            var length = Math.Min(edit.Length, bytes.Count - at);
            switch (edit.Kind)
            {
                case EditKind.Replace when at < bytes.Count:
                    bytes[at] = edit.Value;
                    break;
                case EditKind.Insert:
                    bytes.Insert(at, edit.Value);
                    break;
                case EditKind.Delete:
                    bytes.RemoveRange(at, length);
                    break;
                case EditKind.Cut:
                    bytes.RemoveRange(at, bytes.Count - at);
                    break;
                case EditKind.Duplicate:
                    bytes.InsertRange(at + length, bytes.GetRange(at, length));
                    break;
                case EditKind.Token:
                    bytes.InsertRange(at, Tokens[edit.Token]);
                    break;
                case EditKind.Nest:
                    bytes.InsertRange(at, Enumerable.Repeat(Tokens[edit.Token], edit.Length * edit.Length).SelectMany(token => token));
                    break;
            }
        }

        return [.. bytes];
    }

    private readonly record struct Edit(EditKind Kind, int At, int Length, int Token, byte Value);

    /// <summary>A reader that answers, but slower than any deadline of the test allows.</summary>
    private sealed class SlowReader : ISourceReader
    {
        public string Format => "fuzz-lento/1";

        public MaterialForm Form => MaterialForm.Conversation;

        public ReadLimits Limits { get; } = new(MaxDepth: 1, MaxUnits: 1, MaxTextBytes: 1, HeadBytes: 1);

        public ReadOutcome Read(ReadOnlyMemory<byte> content)
        {
            Thread.Sleep(TimeSpan.FromMilliseconds(50));
            return ReadOutcome.Unreadable(UnreadableReason.Corrupted);
        }

        public bool Recognizes(ReadOnlySpan<byte> head) => false;
    }

    /// <summary>A reader with a defect: past <see cref="MostBytes" /> it throws instead of answering, so the shortest files never break it.</summary>
    private sealed class ThrowingReader : ISourceReader
    {
        public const int MostBytes = 50;

        public string Format => "fuzz-defeito/1";

        public MaterialForm Form => MaterialForm.Conversation;

        public ReadLimits Limits { get; } = new(MaxDepth: 1, MaxUnits: 1, MaxTextBytes: 1, HeadBytes: 1);

        public ReadOutcome Read(ReadOnlyMemory<byte> content) =>
            content.Length > MostBytes ? throw new InvalidOperationException("Defect planted by the test.") : ReadOutcome.Unreadable(UnreadableReason.Corrupted);

        public bool Recognizes(ReadOnlySpan<byte> head) => false;
    }
}
