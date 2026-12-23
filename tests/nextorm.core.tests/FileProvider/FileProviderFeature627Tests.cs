using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using NextORM.Core.Repositories;

namespace NextORM.Core.Tests;

/// <summary>
/// #627 file arm: direct xUnit evidence for the QCC-002, QLN-001, QLN-002
/// and DCX-002 pairs against temp CSV fixtures.
/// </summary>
public sealed class FileProviderFeature627Tests
{
    [SqlTable("Data")]
    private sealed class Entry627
    {
        public int Amount { get; set; }
        public string Label { get; set; } = "";
    }

    [SqlTable("Data")]
    private sealed class NullableEntry627
    {
        public string? Label { get; set; }
        public int? Amount { get; set; }
    }

    private sealed class FileRepository(IDataContext context) : RepositoryContext(context)
    {
        public IRepository<Entry627> Entries => Repository<Entry627>();
    }

    [Fact]
    public void Qcc002File_NullableColumnsCoalesceFilter_UsesTheFallbackForEmptyCells()
    {
        using var root = Directory.CreateTempSubdirectory("nextorm-file627-").AsCleanup();
        var path = Path.Combine(root.Path, "nullable.csv");
        File.WriteAllText(path, "Label,Amount\n,10\nitem1,2\nitem2,\n");
        using var context = new DataContextBuilder().UseCsv(path).CreateDataContext();

        var nullAmounts = context.From<NullableEntry627>()
            .Where(row => (row.Amount ?? 0) == 0)
            .Select(row => row.Label)
            .ToList();
        var fallbackAmounts = context.From<NullableEntry627>()
            .Where(row => (row.Amount ?? 2) == 2)
            .OrderBy(row => row.Label)
            .Select(row => row.Label)
            .ToList();

        nullAmounts.Should().Equal("item2");
        fallbackAmounts.Should().Equal("item1", "item2");
    }

    [Fact]
    public void Qcc002File_NullableColumnsCoalesceFilter_XlsxUsesTheFallbackForAMissingAmountCell()
    {
        using var root = Directory.CreateTempSubdirectory("nextorm-file627-").AsCleanup();
        var path = Path.Combine(root.Path, "nullable.xlsx");
        FileWorkbookFixture.WriteWithMissingAmountCell(path);
        using var context = new DataContextBuilder().UseXlsx(path).CreateDataContext();

        var nullAmounts = context.From<NullableEntry627>()
            .Where(row => (row.Amount ?? 0) == 0)
            .Select(row => row.Label)
            .ToList();
        var fallbackAndExplicitAmounts = context.From<NullableEntry627>()
            .Where(row => (row.Amount ?? 30) == 30)
            .Select(row => row.Label)
            .ToList();

        nullAmounts.Should().Equal("item1");
        // item1 matches only via the fallback (missing Amount cell); item2
        // matches via its explicit Amount=30, preserved by the same filter.
        fallbackAndExplicitAmounts.Should().Equal("item1", "item2");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Qln001File_AsQueryableWhereSelect_ProjectsMappedRows(bool xlsx)
    {
        using var root = Directory.CreateTempSubdirectory("nextorm-file627-").AsCleanup();
        var path = Path.Combine(root.Path, xlsx ? "fixture.xlsx" : "fixture.csv");
        FileWorkbookFixture.Write(path, xlsx, reorder: false);
        using var context = (xlsx
            ? new DataContextBuilder().UseXlsx(path)
            : new DataContextBuilder().UseCsv(path)).CreateDataContext();

        var rows = context.From<Entry627>().AsQueryable()
            .Where(row => row.Amount > 2)
            .OrderBy(row => row.Amount)
            .Select(row => row.Amount)
            .ToList();

        rows.Should().Equal(10, 30);
    }

    [Fact]
    public void Qln002File_RepositoryAsQueryableRoot_ProjectsMappedRows()
    {
        using var root = Directory.CreateTempSubdirectory("nextorm-file627-").AsCleanup();
        var path = Path.Combine(root.Path, "fixture.csv");
        FileWorkbookFixture.Write(path, xlsx: false, reorder: false);
        using var context = new DataContextBuilder().UseCsv(path).CreateDataContext();
        var repository = new FileRepository(context).Entries;

        repository.DataContext.Should().BeSameAs(context);
        var rows = ((IQueryable<Entry627>)repository)
            .Where(row => row.Amount > 2)
            .OrderBy(row => row.Amount)
            .Select(row => row.Label)
            .ToList();

        rows.Should().Equal("item0", "item2");
    }

    [Fact]
    public void Dcx002File_DiRegistration_ResolvesAScopedContextThatQueries()
    {
        using var root = Directory.CreateTempSubdirectory("nextorm-file627-").AsCleanup();
        var path = Path.Combine(root.Path, "fixture.csv");
        FileWorkbookFixture.Write(path, xlsx: false, reorder: false);
        var services = new ServiceCollection();
        services.AddNextOrmContext(builder => builder.UseCsv(path));
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<IDataContext>();

        scope.ServiceProvider.GetRequiredService<IDataContext>().Should().BeSameAs(context);
        context.From<Entry627>().OrderBy(row => row.Amount).Select(row => row.Amount).ToList()
            .Should().Equal(2, 10, 30);
    }
}
