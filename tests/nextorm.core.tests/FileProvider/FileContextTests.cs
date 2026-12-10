using FluentAssertions;
using Xunit;

namespace NextORM.Core.Tests;

public sealed class FileContextTests(ITestOutputHelper output)
{
    [SqlTable("Data")]
    private sealed class Entry
    {
        public int Amount { get; set; }
        public string Label { get; set; } = "";
    }

    private sealed class SummaryEntry
    {
        public int Amount { get; set; }
    }

    [SqlTable("Data!A1:B8")]
    private sealed class RangeEntry { }

    private sealed class NamedRange { }
    private sealed class ExcelTable { }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DataContextExecutesFileQueriesThroughQueryCommand(bool xlsx)
    {
        using var root = Directory.CreateTempSubdirectory("nextorm-file-tests-").AsCleanup();
        var path = Path.Combine(root.Path, xlsx ? "fixture.xlsx" : "fixture.csv");
        if (xlsx)
            FileWorkbookFixture.Write(path, true, false, missingCache: false);
        else
            File.WriteAllText(path, "Label,Amount\nitem0,10\nitem1,2\nitem2,30\n");

        var builder = new DataContextBuilder();
        using var context = (DataContext)(xlsx ? builder.UseXlsx(path) : builder.UseCsv(path)).CreateDataContext();
        var token = TestContext.Current.CancellationToken;
        var source = context.From<Entry>();
        QueryCommand<int> command = source.Where(row => row.Amount > 0).OrderBy(row => row.Amount)
            .Limit(2).Select(row => row.Amount);
        (await command.FirstAsync(token)).Should().Be(2);
        (await command.PrepareBuffered(cancellationToken: token).ToListAsync(context, token)).Should().Equal(2, 10);
        FluentActions.Invoking(() => command.Single()).Should().Throw<InvalidOperationException>();
        command.ToEnumerable().Should().Equal(2, 10);
        using var reader = await command.CreateEnumeratorAsync(token);
        reader.MoveNext().Should().BeTrue();
        reader.Current.Should().Be(2);
        (await source.CountAsync(token)).Should().Be(3);
        var largerThanAverage = source.Where(row => row.Amount > source.Avg(inner => (decimal)inner.Amount))
            .Select(row => row.Amount);
        largerThanAverage.ToList().Should().Equal(30);
    }

    [Fact]
    public void XlsxReadsDifferentWorksheetsFromTheSameContext()
    {
        using var root = Directory.CreateTempSubdirectory("nextorm-file-tests-").AsCleanup();
        var path = Path.Combine(root.Path, "fixture.xlsx");
        FileWorkbookFixture.Write(path, xlsx: true, reorder: false);
        using var context = new DataContextBuilder().UseXlsx(path).CreateDataContext();

        var entries = context.From<Entry>().Select(row => row.Amount);
        var summary = context.From<SummaryEntry>(configEntity: mapping => mapping.Table("Summary"))
            .Select(row => row.Amount);

        summary.ToList().Should().Equal(42);
        entries.ToList().Should().Equal(10, 2, 30);
        summary.ToList().Should().Equal(42);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void TypedOperatorsAndIndependentAverage(bool xlsx, bool reorder)
    {
        WithSource(xlsx, reorder, (context, scratch) =>
        {
            var source = context.From<Entry>();
            var ordered = source.Where(r => r.Amount > 0).OrderBy(r => r.Amount).Take(2);
            ordered.ToList().Select(r => r.Amount).Should().Equal(2, 10);
            ordered.Stream().Select(r => r.Label).Should().Equal("item1", "item0");
            int opens = 0;
            context.SourceOpened = () => opens++;
            source.Where(r => r.Amount > source.Average(a => a.Amount)).Stream().Select(r => r.Amount).Should().Equal(30);
            opens.Should().Be(2);
            Directory.EnumerateFileSystemEntries(scratch).Should().BeEmpty();
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ScratchIsRemovedAfterCompletionFailureEarlyDisposalAndCancellation(bool xlsx)
    {
        WithSource(xlsx, false, (context, scratch) =>
        {
            context.SortBudget = 300;
            var source = context.From<Entry>();
            var sorted = source.OrderBy(r => r.Amount);
            sorted.ToList().Should().HaveCount(3);
            Directory.EnumerateFileSystemEntries(scratch).Should().BeEmpty();

            var failure = () => source.Where(r => FailAtThirty(r.Amount)).OrderBy(r => r.Amount).ToList();
            failure.Should().Throw<InvalidOperationException>().WithMessage("injected");
            Directory.EnumerateFileSystemEntries(scratch).Should().BeEmpty();

            using (var early = sorted.Stream().GetEnumerator())
            {
                early.MoveNext().Should().BeTrue();
                Directory.EnumerateFileSystemEntries(scratch).Should().ContainSingle();
            }
            Directory.EnumerateFileSystemEntries(scratch).Should().BeEmpty();

            using var stop = new CancellationTokenSource();
            using (var canceled = sorted.Stream(stop.Token).GetEnumerator())
            {
                canceled.MoveNext().Should().BeTrue();
                stop.Cancel();
                var moveNext = () => canceled.MoveNext();
                moveNext.Should().Throw<OperationCanceledException>();
                Directory.EnumerateFileSystemEntries(scratch).Should().BeEmpty();
            }
        });
    }

    [Fact]
    public void RejectsUnsupportedOperationsBeforeOpeningFile()
    {
        var context = FileContext.Csv("missing-file.csv");
        int opens = 0;
        context.SourceOpened = () => opens++;
        var source = context.From<Entry>();
        var join = () => source.Join(source, (a, b) => a.Amount == b.Amount);
        var correlated = () => source.Where(row => row.Amount > source.Average(inner => inner.Amount + row.Amount));
        var correlatedReceiver = () => source.Where(row => row.Amount > source.Where(inner => inner.Amount > row.Amount).Average(inner => inner.Amount));
        var insert = () => source.Insert(new Entry());
        var update = () => source.Update(new Entry());
        var delete = source.Delete;
        join.Should().Throw<NotSupportedException>();
        correlated.Should().Throw<NotSupportedException>();
        correlatedReceiver.Should().Throw<NotSupportedException>();
        insert.Should().Throw<NotSupportedException>();
        update.Should().Throw<NotSupportedException>();
        delete.Should().Throw<NotSupportedException>();
        opens.Should().Be(0);
        var xls = () => FileContext.Xlsx("old.xls");
        var range = () => FileContext.Xlsx("source.xlsx").From<RangeEntry>();
        var remote = () => FileContext.Csv("https://example.invalid/data.csv");
        remote.Should().Throw<NotSupportedException>();
        xls.Should().Throw<NotSupportedException>();
        range.Should().Throw<InvalidOperationException>().WithMessage("*Data!A1:B8*worksheet name*");
    }

    [Fact]
    public void ExcelReadsCachedFormulaAndNamesMissingCache()
    {
        using var root = Directory.CreateTempSubdirectory("nextorm-file-tests-").AsCleanup();
        var path = Path.Combine(root.Path, "fixture.xlsx");
        FileWorkbookFixture.Write(path, true, false, missingCache: true);
        var workbook = FileContext.Xlsx(path);
        var query = workbook.From<Entry>();
        var consume = () => query.ToList();
        consume.Should().Throw<InvalidDataException>().WithMessage("*Data*A2*cached*");
        FluentActions.Invoking(() => workbook.From<NamedRange>().ToList())
            .Should().Throw<InvalidDataException>().WithMessage("*NamedRange*not found*");
        FluentActions.Invoking(() => workbook.From<ExcelTable>().ToList())
            .Should().Throw<InvalidDataException>().WithMessage("*ExcelTable*not found*");
    }

    [Theory]
    [InlineData(false, 32768)]
    [InlineData(false, 262144)]
    [InlineData(true, 32768)]
    [InlineData(true, 262144)]
    public void CompleteStreamsRespectSameSortBudget(bool xlsx, int count)
    {
        WithSource(xlsx, false, (context, scratch) =>
        {
            var source = context.From<Entry>();
            var metrics = new FileSortMetrics();
            context.SortMetrics = metrics;
            Consume(source, count, descending: true);
            metrics.PeakBatchBytes.Should().Be(0);
            metrics.Spills.Should().Be(0);
            metrics.Merges.Should().Be(0);
            output.WriteLine($"format={xlsx} rows={count} mode=unordered batch={metrics.PeakBatchBytes} spills={metrics.Spills} merges={metrics.Merges}");
            Consume(source.OrderBy(r => r.Amount), count, descending: false);
            metrics.PeakBatchBytes.Should().BeInRange(1, 4 * 1024 * 1024);
            metrics.Spills.Should().BeGreaterThan(1);
            metrics.Merges.Should().Be(metrics.Spills - 1);
            output.WriteLine($"format={xlsx} rows={count} mode=sorted batch={metrics.PeakBatchBytes} spills={metrics.Spills} merges={metrics.Merges}");
            Directory.EnumerateFileSystemEntries(scratch).Should().BeEmpty();
        }, count, wide: true);
    }

    private static void Consume(FileQuery<Entry> query, int count, bool descending)
    {
        var seen = 0;
        foreach (var row in query.Stream())
        {
            var expected = descending ? count - seen : seen + 1;
            if (row.Amount != expected || row.Label.Length != 512)
                throw new InvalidDataException($"Expected row {expected} with a 512-character label; got {row.Amount}.");
            seen++;
        }
        seen.Should().Be(count);
    }

    private static bool FailAtThirty(int amount) => amount < 30 ? true : throw new InvalidOperationException("injected");

    private static void WithSource(bool xlsx, bool reorder, Action<FileContext, string> action, int count = 3, bool wide = false)
    {
        using var root = Directory.CreateTempSubdirectory("nextorm-file-tests-").AsCleanup();
        var path = Path.Combine(root.Path, xlsx ? "fixture.xlsx" : "fixture.csv");
        var scratch = Directory.CreateDirectory(Path.Combine(root.Path, "scratch")).FullName;
        FileWorkbookFixture.Write(path, xlsx, reorder, count, wide);
        var context = xlsx ? FileContext.Xlsx(path) : FileContext.Csv(path);
        context.ScratchRoot = scratch;
        action(context, scratch);
    }
}

internal static class FileTestCleanup
{
    internal static TemporaryDirectory AsCleanup(this DirectoryInfo directory) => new(directory);

    internal sealed class TemporaryDirectory(DirectoryInfo directory) : IDisposable
    {
        internal string Path => directory.FullName;
        public void Dispose() => directory.Delete(recursive: true);
    }
}
