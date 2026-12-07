using System.Runtime.InteropServices;

namespace NextORM.Core;

internal static class FileRunSort
{
    private const int EndOfRun = -1;
    private const int CellChunkChars = 2048;

    internal static IEnumerable<string[]> Sort(
        IEnumerable<string[]> rows, Comparison<string[]> compare, string scratch, int budgetBytes,
        CancellationToken cancellationToken, FileSortMetrics? metrics = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(budgetBytes);
        cancellationToken.ThrowIfCancellationRequested();

        var batch = new List<(string[] Row, int Index)>();
        Comparison<(string[] Row, int Index)> stableCompare = (left, right) =>
        {
            var order = compare(left.Row, right.Row);
            return order != 0 ? order : left.Index.CompareTo(right.Index);
        };
        long retained = 0;
        long runCount = 0;
        foreach (var row in rows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var size = EstimateBytes(row);
            // An individual row larger than the budget is allowed as a singleton run.
            if (batch.Count != 0 && retained + size > budgetBytes)
            {
                Spill();
                retained = 0;
            }

            batch.Add((row, batch.Count));
            retained += size;
            if (metrics is not null)
                metrics.PeakBatchBytes = Math.Max(metrics.PeakBatchBytes, retained);
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (runCount == 0)
        {
            batch.Sort(stableCompare);
            foreach (var entry in batch)
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return entry.Row;
            }

            yield break;
        }

        if (batch.Count != 0)
            Spill();

        // Merge adjacent runs in input order, with only two readers and one writer per merge.
        var pass = 0;
        while (runCount > 1)
        {
            long output = 0;
            for (long input = 0; input < runCount;)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var left = RunPath(pass, input++);
                var destination = RunPath(pass + 1, output++);
                if (input == runCount)
                {
                    System.IO.File.Move(left, destination);
                    break;
                }

                var right = RunPath(pass, input++);
                Merge(left, right, destination, compare, cancellationToken);
                if (metrics is not null)
                    metrics.Merges++;
                System.IO.File.Delete(left);
                System.IO.File.Delete(right);
            }

            runCount = output;
            pass++;
        }

        using var reader = OpenReader(RunPath(pass, 0));
        while (ReadRow(reader, cancellationToken) is { } row)
            yield return row;

        void Spill()
        {
            batch.Sort(stableCompare);
            if (metrics is not null)
                metrics.Spills++;
            using var writer = OpenWriter(RunPath(0, runCount++));
            foreach (var entry in batch)
                WriteRow(writer, entry.Row, cancellationToken);
            writer.Write(EndOfRun);
            batch.Clear();
            batch.Capacity = 0;
        }

        // Scratch is scoped to one operation. Keep sort runs separate from XLSX scratch files.
        string RunPath(int runPass, long run) =>
            Path.Combine(scratch, FormattableString.Invariant($"nextorm-sort-{runPass}-{run}.bin"));
    }

    private static long EstimateBytes(string[] row)
    {
        // Include array and string headers, reference slots, alignment, and List backing
        // storage (including old and new arrays during growth). Count shared strings twice.
        var size = 192L + 8L * row.Length;
        foreach (var cell in row)
        {
            if (cell is not null)
                size += 32L + 2L * cell.Length;
        }

        return size;
    }

    private static void Merge(
        string left, string right, string destination, Comparison<string[]> compare,
        CancellationToken cancellationToken)
    {
        using var leftReader = OpenReader(left);
        using var rightReader = OpenReader(right);
        using var writer = OpenWriter(destination);
        var leftRow = ReadRow(leftReader, cancellationToken);
        var rightRow = ReadRow(rightReader, cancellationToken);
        while (leftRow is not null || rightRow is not null)
        {
            // Left wins ties because it represents earlier input.
            if (leftRow is not null && (rightRow is null || compare(leftRow, rightRow) <= 0))
            {
                WriteRow(writer, leftRow, cancellationToken);
                leftRow = ReadRow(leftReader, cancellationToken);
            }
            else if (rightRow is not null)
            {
                WriteRow(writer, rightRow, cancellationToken);
                rightRow = ReadRow(rightReader, cancellationToken);
            }
        }

        writer.Write(EndOfRun);
    }

    private static BinaryReader OpenReader(string path) =>
        new(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read));

    private static BinaryWriter OpenWriter(string path) =>
        new(new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None));

    private static void WriteRow(BinaryWriter writer, string[] row, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        writer.Write(row.Length);
        foreach (var cell in row)
        {
            cancellationToken.ThrowIfCancellationRequested();
            writer.Write(cell?.Length ?? -1);
            // Native UTF-16 is lossless, including unpaired surrogates, and these files
            // are only read in the process that writes them.
            var remaining = cell.AsSpan();
            while (!remaining.IsEmpty)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var chunk = remaining[..Math.Min(CellChunkChars, remaining.Length)];
                writer.Write(MemoryMarshal.AsBytes(chunk));
                remaining = remaining[chunk.Length..];
            }
        }
    }

    private static string[]? ReadRow(BinaryReader reader, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var count = reader.ReadInt32();
        if (count == EndOfRun)
            return null;

        var row = new string[count];
        for (var i = 0; i < row.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var length = reader.ReadInt32();
            if (length >= 0)
            {
                row[i] = string.Create(length, (reader.BaseStream, cancellationToken), static (chars, state) =>
                {
                    var (stream, token) = state;
                    while (!chars.IsEmpty)
                    {
                        token.ThrowIfCancellationRequested();
                        var chunk = chars[..Math.Min(CellChunkChars, chars.Length)];
                        stream.ReadExactly(MemoryMarshal.AsBytes(chunk));
                        chars = chars[chunk.Length..];
                    }
                });
            }
        }

        return row;
    }
}
