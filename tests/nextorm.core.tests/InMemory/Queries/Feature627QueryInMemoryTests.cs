using FluentAssertions;
using NextORM.Core.Repositories;

namespace NextORM.Core.Tests;

/// <summary>
/// #627 in-memory arm: direct evidence for the QEX-001, QLN-002, QLN-003,
/// DCX-001, DWR-004 and SPE-001 pairs on <see cref="InMemoryDataContext"/>.
/// </summary>
public class Feature627QueryInMemoryTests
{
    private readonly InMemoryRepository _sut;

    public Feature627QueryInMemoryTests(InMemoryRepository sut) => _sut = sut;

    private sealed class Row627
    {
        public int Id { get; set; }
        public int Score { get; set; }
        public string Name { get; set; } = "";
    }

    private sealed class Related627
    {
        public int RowId { get; set; }
        public string Label { get; set; } = "";
    }

    private sealed class MemoryRepository(IDataContext context) : RepositoryContext(context)
    {
        public IRepository<Row627> Rows => Repository<Row627>();
        public IRepository<Related627> RelatedRows => Repository<Related627>();
    }

    private void SeedRows()
    {
        _sut.DataProvider.From<Row627>().WithData(new[]
        {
            new Row627 { Id = 1, Score = 10, Name = "alpha" },
            new Row627 { Id = 2, Score = 20, Name = "beta" },
            new Row627 { Id = 3, Score = 30, Name = "gamma" },
        });
        _sut.DataProvider.From<Related627>().WithData(new[]
        {
            new Related627 { RowId = 2, Label = "two" },
            new Related627 { RowId = 3, Label = "three" },
            new Related627 { RowId = 99, Label = "orphan" },
        });
    }

    [Fact]
    public async Task Qex001Mem_PreparedCommand_ReexecutesWithNewExplicitParameters()
    {
        _sut.SimpleEntity.WithData(new[]
        {
            new SimpleEntity { Id = 1 },
            new SimpleEntity { Id = 2 },
            new SimpleEntity { Id = 3 },
        });
        var context = _sut.DataProvider;
        var token = TestContext.Current.CancellationToken;
        QueryCommand<int> command = context.From<SimpleEntity>()
            .Where(row => row.Id > SqlFunctions.Parameter<int>(0))
            .OrderBy(row => row.Id)
            .Select(row => row.Id);
        var prepared = context.GetPreparedQueryCommand(command, createEnumerator: false, storeInCache: true, token);

        (await prepared.ToListAsync(context, token, 1)).Should().Equal(2, 3);
        (await prepared.ToListAsync(context, token, 2)).Should().Equal(3);
    }

    [Fact]
    public void Qln002Mem_RepositoryAsQueryableRoot_ProjectsMappedRows()
    {
        SeedRows();
        var repository = new MemoryRepository(_sut.DataProvider).Rows;

        var rows = ((IQueryable<Row627>)repository)
            .Where(row => row.Score >= 20)
            .OrderBy(row => row.Id)
            .Select(row => row.Name)
            .ToList();

        rows.Should().Equal("beta", "gamma");
    }

    [Fact]
    public void Qln003Mem_RepositoryJoinWithKeySelectors_JoinsMappedSources()
    {
        SeedRows();
        var facade = new MemoryRepository(_sut.DataProvider);

        var rows = ((IQueryable<Row627>)facade.Rows)
            .Join((IQueryable<Related627>)facade.RelatedRows,
                row => row.Id, related => related.RowId,
                (row, related) => new { row.Name, related.Label })
            .OrderBy(pair => pair.Name)
            .ToList();

        rows.Should().Equal(
            new { Name = "beta", Label = "two" },
            new { Name = "gamma", Label = "three" });
    }

    [Fact]
    public async Task Dcx001Mem_DisposalReleasesTheContext_AndIsIdempotent()
    {
        var context = new InMemoryDataContext();
        context.Data[typeof(Row627)] = new List<Row627>
        {
            new() { Id = 1, Score = 10, Name = "alpha" },
        };

        IDataContext viaInterface = context;
        viaInterface.Should().BeAssignableTo<IDisposable>();
        viaInterface.Should().BeAssignableTo<IAsyncDisposable>();
        context.From<Row627>().Select(row => row.Name).ToList().Should().Equal("alpha");
        context.IsDisposed.Should().BeFalse();

        context.Dispose();

        context.IsDisposed.Should().BeTrue();
        FluentActions.Invoking(context.Dispose).Should().NotThrow();
        await context.DisposeAsync();
        context.IsDisposed.Should().BeTrue();
    }

    [Fact]
    public async Task Dcx001Mem_DisposeAsyncAsFirstCall_ReleasesTheContext()
    {
        var context = new InMemoryDataContext();
        context.Data[typeof(Row627)] = new List<Row627>
        {
            new() { Id = 1, Score = 10, Name = "alpha" },
        };

        context.From<Row627>().Select(row => row.Name).ToList().Should().Equal("alpha");
        context.IsDisposed.Should().BeFalse();

        await context.DisposeAsync();

        context.IsDisposed.Should().BeTrue();
        // Actual in-memory contract: Dispose(bool) only sets the disposed flag
        // (no owned disposable resources), so queries still execute afterwards.
        context.From<Row627>().Select(row => row.Name).ToList().Should().Equal("alpha");
        FluentActions.Invoking(context.Dispose).Should().NotThrow();
        await context.DisposeAsync();
        context.IsDisposed.Should().BeTrue();
    }

    [Fact]
    public void Dwr004Mem_MergeByKey_UpdatesTheMatchedRowAndInsertsTheNewOne()
    {
        var context = new InMemoryDataContext();
        var rows = new List<Row627>
        {
            new() { Id = 1, Score = 1, Name = "old" },
            new() { Id = 2, Score = 2, Name = "keep" },
        };
        context.Data[typeof(Row627)] = rows;
        try
        {
            var affected = context.CreateMergeBuilder<Row627>()
                .Using(new[]
                {
                    new Row627 { Id = 1, Score = 11, Name = "new" },
                    new Row627 { Id = 3, Score = 3, Name = "added" },
                })
                .OnKeys()
                .WhenMatchedUpdate()
                .WhenNotMatchedInsert()
                .Merge();

            affected.Should().Be(2);
            context.From<Row627>().OrderBy(row => row.Id)
                .Select(row => new { row.Id, row.Name, row.Score })
                .ToList()
                .Should().Equal(
                    new { Id = 1, Name = "new", Score = 11 },
                    new { Id = 2, Name = "keep", Score = 2 },
                    new { Id = 3, Name = "added", Score = 3 });
        }
        finally
        {
            context.Dispose();
        }
    }

    [Fact]
    public async Task Spe001Mem_PlanningAndExecutionRoles_PrepareAndExecuteThroughTheRoleInterfaces()
    {
        _sut.SimpleEntity.WithData(new[]
        {
            new SimpleEntity { Id = 1 },
            new SimpleEntity { Id = 2 },
            new SimpleEntity { Id = 3 },
        });
        IDataContext context = _sut.DataProvider;
        IQueryPlanner planner = context;
        IQueryExecutor executor = context;
        var token = TestContext.Current.CancellationToken;
        QueryCommand<int> command = context.From<SimpleEntity>()
            .Where(row => row.Id > 1)
            .OrderBy(row => row.Id)
            .Select(row => row.Id);

        context.Should().BeAssignableTo<IQueryPlanner>();
        context.Should().BeAssignableTo<IQueryExecutor>();
        planner.GetFrom(typeof(SimpleEntity), command).Should().NotBeNull();

        var prepared = planner.GetPreparedQueryCommand(command, createEnumerator: false, storeInCache: true, token);
        (await executor.ToListAsync(prepared, null, token)).Should().Equal(2, 3);
        (await executor.FirstAsync(prepared, null, token)).Should().Be(2);
    }
}
