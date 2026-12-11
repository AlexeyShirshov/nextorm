using FluentAssertions;
using NextORM.ClickHouse;
using NextORM.Postgres;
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

    [SqlTable("Data")]
    private sealed class FilteredEntry
    {
        public int Amount { get; set; }
        public string Label { get; set; } = "";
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

    /// <summary>
    /// Every shape the source-provider validation refuses (distinct, grouping, unions, ties,
    /// windows, locks, hints, joins, CTE reads, FOR JSON) fails with the read-only provider's
    /// unsupported-shape error when the command is executed, before the file is opened.
    /// </summary>
    [Fact]
    public void ValidateSourceRejectsUnsupportedShapesBeforeOpeningFile()
    {
        using var context = CsvDataContext();
        var source = context.From<Entry>();

        var distinct = () => source.Distinct().Select(r => r.Amount).ToList();
        var grouped = () => source.GroupBy(r => r.Label)
            .Select(r => new { r.Label, Total = SqlFunctions.Sql.sum(r.Amount) }).ToList();
        var having = () => source.Having(r => r.Amount > 0).Select(r => r.Amount).ToList();
        var union = () => source.UnionAll(source).Select(r => r.Amount).ToList();
        var ties = () => source.OrderBy(r => r.Amount).Limit(2).WithTies().Select(r => r.Amount).ToList();
        var timeout = () => source.WithCommandTimeout(5).Select(r => r.Amount).ToList();
        var window = () => source.Window("w", new System.Linq.Expressions.Expression<Func<Entry, object?>>[] { r => r.Label })
            .Select(r => r.Amount).ToList();
        var rowLock = () => source.ForUpdate().Select(r => r.Amount).ToList();
        var scopeHint = () => source.WithTablesInScopeHint("x").Select(r => r.Amount).ToList();
        var join = () => source.Join(source, (a, b) => a.Amount == b.Amount).Select(p => p.Item1.Amount).ToList();
        var cte = source.Select(r => new { r.Amount }).AsCte("file_amounts");
        var fromCte = () => context.From(cte).Select(r => r.Amount).ToList();
        var forJson = () => source.Select(r => r.Amount).WithForJson().ToList();

        distinct.Should().Throw<NotSupportedException>();
        grouped.Should().Throw<NotSupportedException>();
        having.Should().Throw<NotSupportedException>();
        union.Should().Throw<NotSupportedException>();
        ties.Should().Throw<NotSupportedException>();
        timeout.Should().Throw<NotSupportedException>();
        window.Should().Throw<NotSupportedException>();
        rowLock.Should().Throw<NotSupportedException>();
        scopeHint.Should().Throw<NotSupportedException>();
        join.Should().Throw<NotSupportedException>();
        fromCte.Should().Throw<NotSupportedException>();
        forJson.Should().Throw<NotSupportedException>();
    }

    /// <summary>
    /// The provider-specific clause shapes (settings, prewhere, final, limit-by, totals,
    /// distinct-on, temporal, grouping sets, table sample, naming convention, FOR XML) are
    /// refused by the same validation before the file is opened.
    /// </summary>
    [Fact]
    public void ValidateSourceRejectsProviderSpecificShapesBeforeOpeningFile()
    {
        using var context = CsvDataContext();
        var source = context.From<Entry>();

        var settings = () => source.Settings(("max_threads", "1")).Select(r => r.Amount).ToList();
        var preWhere = () => source.PreWhere(r => r.Amount > 0).Select(r => r.Amount).ToList();
        var final = () => source.Final().Select(r => r.Amount).ToList();
        var limitBy = () => source.LimitBy(1, r => r.Label).Select(r => r.Amount).ToList();
        var totals = () => source.WithTotals().Select(r => r.Amount).ToList();
        var distinctOn = () => source.DistinctOn(r => r.Label).Select(r => r.Amount).ToList();
        var temporal = () => source.ForSystemTime(TemporalClause.All()).Select(r => r.Amount).ToList();
        var groupingSets = () => source.GroupByGroupingSets(r => r.Label, new[] { new[] { 0 } })
            .Select(r => r.Amount).ToList();
        var tableSample = () => context.From<Entry>(o => o.TableSample(50, TableSampleMethod.Bernoulli))
            .Select(r => r.Amount).ToList();
        var naming = () => source.WithNamingConvention(SnakeCaseNamingConvention.Instance)
            .Select(r => r.Amount).ToList();
        var forXml = () => source.Select(r => r.Amount).WithForXml().ToList();

        settings.Should().Throw<NotSupportedException>();
        preWhere.Should().Throw<NotSupportedException>();
        final.Should().Throw<NotSupportedException>();
        limitBy.Should().Throw<NotSupportedException>();
        totals.Should().Throw<NotSupportedException>();
        distinctOn.Should().Throw<NotSupportedException>();
        temporal.Should().Throw<NotSupportedException>();
        groupingSets.Should().Throw<NotSupportedException>();
        tableSample.Should().Throw<NotSupportedException>();
        naming.Should().Throw<NotSupportedException>();
        forXml.Should().Throw<NotSupportedException>();
    }

    /// <summary>
    /// Query components and hint shapes (query hint, table hint, index hint) are refused by the
    /// same validation before the file is opened.
    /// </summary>
    [Fact]
    public void ValidateSourceRejectsComponentsAndHintsBeforeOpeningFile()
    {
        using var context = CsvDataContext();
        var source = context.From<Entry>();

        var component = () => source.WithComponent(new RejectedComponent()).Select(r => r.Amount).ToList();
        var hint = () => source.Select(r => r.Amount).Hint("nolock").ToList();
        var tableHint = () => context.From<Entry>(o => o.WithTableHint("nolock")).Select(r => r.Amount).ToList();
        var indexHint = () => context.From<Entry>(o => o.WithIndex("ix_entry_amount")).Select(r => r.Amount).ToList();

        component.Should().Throw<NotSupportedException>();
        hint.Should().Throw<NotSupportedException>();
        tableHint.Should().Throw<NotSupportedException>();
        indexHint.Should().Throw<NotSupportedException>();
    }

    /// <summary>
    /// An <c>ARRAY JOIN</c> form (plain or <c>LEFT</c>) on an otherwise supported query is
    /// refused at execution with the read-only provider's unsupported-shape error, returning
    /// no rows, instead of executing silently without array expansion (#512).
    /// </summary>
    [Fact]
    public void ValidateSourceRejectsArrayJoinFormBeforeOpeningFile()
    {
        using var context = CsvDataContext();
        var source = context.From<Entry>();

        var arrayJoin = () => source.ArrayJoin(r => new[] { r.Amount }).Select(r => r.Amount).ToList();
        var leftArrayJoin = () => source.LeftArrayJoin(r => new[] { r.Amount }).Select(r => r.Amount).ToList();

        arrayJoin.Should().Throw<NotSupportedException>()
            .WithMessage("This read-only provider does not support the requested query shape*");
        leftArrayJoin.Should().Throw<NotSupportedException>()
            .WithMessage("This read-only provider does not support the requested query shape*");
    }

    private sealed class RejectedComponent : IQueryComponent
    {
        public Type Slot => typeof(RejectedComponent);

        public QueryComponentContribution Contribution => QueryComponentContribution.ExclusiveRowSource;

        public IQueryComponentDescriptor Prepare(IQueryComponentPrepareContext context) =>
            throw new InvalidOperationException("The file provider must reject the component before preparation.");

        public void BuildQuery(IQueryComponentBuildContext context) =>
            throw new InvalidOperationException("The file provider must reject the component before rendering.");
    }

    /// <summary>
    /// A model with a configured query filter cannot run on the file provider at all: silently
    /// dropping the filter would return unfiltered rows, so execution refuses instead.
    /// </summary>
    [Fact]
    public void ValidateSourceRejectsConfiguredQueryFilters()
    {
        using var context = CsvDataContext();
        context.From<FilteredEntry>(b => b.HasQueryFilter(r => r.Amount > 0));

        var act = () => context.From<FilteredEntry>().Select(r => r.Amount).ToList();
        act.Should().Throw<NotSupportedException>().WithMessage("*does not support configured query filters*");
    }

    private static DataContext CsvDataContext()
        => (DataContext)new DataContextBuilder().UseCsv("missing-file.csv").CreateDataContext();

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
