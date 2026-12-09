using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Data.Common;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.Sqlite;

namespace NextORM.Integration.Tests;

public sealed class EntityAccessInterceptorTests
{
    private const string Denial = "*Entity access denied*";

    [Fact]
    public void CachedProjection_RechecksPolicyOnEachImplicitExecution()
    {
        using var connection = OpenDatabase();
        var interceptor = new AccessInterceptor();
        using var context = new SqliteDataContext(connection, new DataContextBuilder().AddInterceptor(interceptor));
        QueryCommand<int> Query() => context.From<AccessRow>()
            .WithTag("entity access implicit cache verification").Select(x => x.Value);

        var first = Query();
        first.ToList().Should().Equal(10);
        QueryPlanStore.TryGet(typeof(SqliteDataContext), first.GetOrCreatePlanKey(null), out var stored, out _)
            .Should().BeTrue();
        stored.Should().NotBeNull();

        interceptor.DeniedOperation = EntityOperation.Select;
        var second = Query();
        FluentActions.Invoking(() => second.ToList()).Should().Throw<UnauthorizedAccessException>()
            .WithMessage($"*Entity access denied: Select on '*{nameof(AccessRow)}'*");
        QueryPlanStore.TryGet(typeof(SqliteDataContext), second.GetOrCreatePlanKey(null), out var reused, out _)
            .Should().BeTrue();
        reused.Should().BeSameAs(stored);
        interceptor.CommandsExecuted.Should().Be(1);

        interceptor.DeniedOperation = null;
        Query().ToList().Should().Equal(10);
        interceptor.Requests.Should().Equal(
            (typeof(AccessRow), EntityOperation.Select, context),
            (typeof(AccessRow), EntityOperation.Select, context),
            (typeof(AccessRow), EntityOperation.Select, context));
        interceptor.CommandsExecuted.Should().Be(2);
    }

    [Fact]
    public async Task DeferredProjection_RechecksPolicyBeforeEveryEnumeration()
    {
        using var connection = OpenDatabase();
        var interceptor = new AccessInterceptor();
        using var context = new SqliteDataContext(connection, new DataContextBuilder().AddInterceptor(interceptor));
        var stream = context.From<AccessRow>().Select(x => x.Value)
            .ToAsyncEnumerable(TestContext.Current.CancellationToken);
        interceptor.Requests.Should().BeEmpty();

        var values = new List<int>();
        async Task Read()
        {
            await foreach (var value in stream)
                values.Add(value);
        }

        await Read();
        values.Should().Equal(10);
        values.Clear();
        interceptor.DeniedOperation = EntityOperation.Select;
        await FluentActions.Awaiting(Read).Should().ThrowAsync<UnauthorizedAccessException>()
            .WithMessage($"*Entity access denied: Select on '*{nameof(AccessRow)}'*");
        values.Should().BeEmpty();
        interceptor.CommandsExecuted.Should().Be(1);

        interceptor.DeniedOperation = null;
        await Read();
        values.Should().Equal(10);
        interceptor.Requests.Should().Equal(
            (typeof(AccessRow), EntityOperation.Select, context),
            (typeof(AccessRow), EntityOperation.Select, context),
            (typeof(AccessRow), EntityOperation.Select, context));
        interceptor.CommandsExecuted.Should().Be(2);
    }

    [Fact]
    public void Batch_DeniedReadPreventsEarlierInsertsAndAllowedExecutionDeduplicatesPairs()
    {
        using var connection = OpenDatabase();
        var interceptor = new AccessInterceptor { DeniedOperation = EntityOperation.Select };
        using var context = new SqliteDataContext(connection, new DataContextBuilder().AddInterceptor(interceptor));
        var batch = context.CreateBatchBuilder()
            .Insert<AccessRow>(insert => insert.Values(new AccessRow { Id = 2, Value = 20 }))
            .Insert<AccessRow>(insert => insert.Values(new AccessRow { Id = 3, Value = 30 }))
            .Query(context.From<AccessRow>().OrderBy(x => x.Id).Select(x => x.Value));

        FluentActions.Invoking(() => batch.ToList()).Should().Throw<UnauthorizedAccessException>()
            .WithMessage($"*Entity access denied: Select on '*{nameof(AccessRow)}'*");
        interceptor.CommandsExecuted.Should().Be(0);
        using var read = connection.CreateCommand();
        read.CommandText = "SELECT COUNT(*) FROM access_interceptor_rows";
        read.ExecuteScalar().Should().Be(1L);

        interceptor.DeniedOperation = null;
        interceptor.Requests.Clear();
        batch.ToList().Should().Equal(10, 20, 30);
        interceptor.Requests.Should().BeEquivalentTo(
            new (Type, EntityOperation, IDataContext)[]
            {
                (typeof(AccessRow), EntityOperation.Insert, context),
                (typeof(AccessRow), EntityOperation.Select, context),
            });
        read.ExecuteScalar().Should().Be(3L);
    }

    [Fact]
    public void KeyUpsert_AuthorizesBothWriteOperationsBeforeChangingTheRow()
    {
        using var connection = OpenDatabase();
        var interceptor = new AccessInterceptor { DeniedOperation = EntityOperation.Update };
        using var context = new SqliteDataContext(connection, new DataContextBuilder().AddInterceptor(interceptor));
        int Upsert() => context.CreateMergeBuilder<AccessRow>()
            .Using(new AccessRow { Id = 1, Value = 20 }).OnKeys()
            .WhenMatchedUpdate((_, source) => new { source.Value }).WhenNotMatchedInsert().Merge();

        FluentActions.Invoking(() => Upsert()).Should().Throw<UnauthorizedAccessException>()
            .WithMessage($"*Entity access denied: Update on '*{nameof(AccessRow)}'*");
        interceptor.CommandsExecuted.Should().Be(0);
        context.From<AccessRow>().Select(x => x.Value).ToList().Should().Equal(10);

        interceptor.DeniedOperation = null;
        interceptor.Requests.Clear();
        Upsert().Should().Be(1);
        interceptor.Requests.Should().BeEquivalentTo(
            new (Type, EntityOperation, IDataContext)[]
            {
                (typeof(AccessRow), EntityOperation.Insert, context),
                (typeof(AccessRow), EntityOperation.Update, context),
            });
        context.From<AccessRow>().Select(x => x.Value).ToList().Should().Equal(20);
    }

    [Fact]
    public void JoinWithCte_ReportsTheMappedSourcesOnce()
    {
        using var connection = OpenDatabase();
        var interceptor = new AccessInterceptor { DeniedEntity = typeof(AccessChild) };
        using var context = new SqliteDataContext(connection, new DataContextBuilder().AddInterceptor(interceptor));
        var cte = context.From<AccessRow>().Select(row => new { row.Id }).AsCte("access_rows_cte");
        var query = context.From<AccessRow>().Join(cte, (left, right) => left.Id == right.Id)
            .Join<AccessChild>((left, child) => left.Item1.Id == child.ParentId)
            .Select(joined => new { ParentId = joined.Item1.Id, ChildId = joined.Item3.Id });

        FluentActions.Invoking(() => query.ToList()).Should().Throw<UnauthorizedAccessException>()
            .WithMessage($"*Entity access denied: Select on '*{nameof(AccessChild)}'*");
        interceptor.CommandsExecuted.Should().Be(0);

        interceptor.DeniedEntity = null;
        interceptor.Requests.Clear();
        var row = query.ToList().Should().ContainSingle().Which;
        row.ParentId.Should().Be(1);
        row.ChildId.Should().Be(11);
        interceptor.Requests.Should().BeEquivalentTo(
            new (Type, EntityOperation, IDataContext)[]
            {
                (typeof(AccessRow), EntityOperation.Select, context),
                (typeof(AccessChild), EntityOperation.Select, context),
            });
    }

    [Fact]
    public async Task SplitManyToMany_DeniedJunctionPreventsParentExecution()
    {
        using var connection = OpenDatabase();
        var interceptor = new AccessInterceptor { DeniedEntity = typeof(AccessLink) };
        using var context = new SqliteDataContext(connection, new DataContextBuilder().AddInterceptor(interceptor));
        var parent = context.From<AccessGroup>(mapping => mapping.HasManyThrough<AccessChild, AccessLink>(
            row => row.Children, link => link.ParentId, link => link.ChildId));
        var query = parent.LoadWith(row => row.Children, EagerLoadMode.SplitQuery);
        var cancellationToken = TestContext.Current.CancellationToken;

        await FluentActions.Awaiting(() => query.ToListAsync(cancellationToken)).Should().ThrowAsync<UnauthorizedAccessException>()
            .WithMessage($"*Entity access denied: Select on '*{nameof(AccessLink)}'*");
        interceptor.CommandsExecuted.Should().Be(0);

        interceptor.DeniedEntity = null;
        interceptor.Requests.Clear();
        var rows = await query.ToListAsync(cancellationToken);
        rows.Should().ContainSingle().Which.Children.Select(child => child.Id).Should().Equal(11);
        interceptor.Requests.Should().BeEquivalentTo(
            new (Type, EntityOperation, IDataContext)[]
            {
                (typeof(AccessGroup), EntityOperation.Select, context),
                (typeof(AccessChild), EntityOperation.Select, context),
                (typeof(AccessLink), EntityOperation.Select, context),
            });
        interceptor.CommandsExecuted.Should().Be(3);
    }

    [Fact]
    public void PreparedProjection_RechecksPolicyOnTheExecutingContext()
    {
        using var connection = OpenDatabase();
        // The preparing context carries an interceptor so the plan stores its access requirements;
        // a plan prepared with audit off has none and cannot execute under an interceptor (below).
        using var preparationContext = new SqliteDataContext(connection, new DataContextBuilder().AddInterceptor(new AccessInterceptor()));
        var interceptor = new AccessInterceptor();
        using var executionContext = new SqliteDataContext(connection, new DataContextBuilder().AddInterceptor(interceptor));
        var query = preparationContext.From<AccessRow>().Select(x => x.Value);
        var plan = preparationContext.GetPreparedQueryCommand(query, false, true, TestContext.Current.CancellationToken);

        plan.ToList(executionContext).Should().Equal(10);
        interceptor.DeniedOperation = EntityOperation.Select;
        FluentActions.Invoking(() => plan.ToList(executionContext)).Should()
            .Throw<UnauthorizedAccessException>().WithMessage(Denial);
        interceptor.DeniedOperation = null;
        plan.ToList(executionContext).Should().Equal(10);

        interceptor.Requests.Should().HaveCount(3);
        foreach (var request in interceptor.Requests)
        {
            request.EntityType.Should().Be(typeof(AccessRow));
            request.Operation.Should().Be(EntityOperation.Select);
            request.Context.Should().BeSameAs(executionContext);
        }

        interceptor.CommandsExecuted.Should().Be(2);
    }

    [Fact]
    public void PreparedWithoutAudit_CannotExecuteUnderAnInterceptor()
    {
        using var connection = OpenDatabase();
        using var preparationContext = new SqliteDataContext(connection, new DataContextBuilder());
        var interceptor = new AccessInterceptor();
        using var executionContext = new SqliteDataContext(connection, new DataContextBuilder().AddInterceptor(interceptor));
        var query = preparationContext.From<AccessRow>().Where(x => x.Id == 1).Select(x => x.Value + 1);
        var plan = preparationContext.GetPreparedQueryCommand(query, false, true, TestContext.Current.CancellationToken);

        ((DbPreparedQueryCommand<int>)plan).AccessRequirements.Should().BeNull();
        FluentActions.Invoking(() => plan.ToList(executionContext)).Should()
            .Throw<UnauthorizedAccessException>()
            .WithMessage("*provenance cannot be established*");
        interceptor.Requests.Should().BeEmpty();
        interceptor.CommandsExecuted.Should().Be(0);
    }

    [Fact]
    public void AddEntityAccessPolicy_RegistersAPolicyWithoutAnInterceptor()
    {
        using var connection = OpenDatabase();
        var policy = new PlainPolicy();
        using var context = new SqliteDataContext(connection, new DataContextBuilder().AddEntityAccessPolicy(policy));

        context.From<AccessRow>().Where(x => x.Id == 1).Select(x => x.Value).ToList().Should().Equal(10);
        context.From<AccessRow>().Where(x => x.Id == 1).Select(x => x.Value).ToList().Should().Equal(10);

        policy.Requests.Should().Equal(
            (typeof(AccessRow), EntityOperation.Select),
            (typeof(AccessRow), EntityOperation.Select));
    }

    [Fact]
    public void QueryCommandIsAllowed_EvaluatesPoliciesWithoutExecuting()
    {
        using var connection = OpenDatabase();
        var interceptor = new AccessInterceptor();
        using var context = new SqliteDataContext(connection, new DataContextBuilder().AddInterceptor(interceptor));
        var query = context.From<AccessRow>().Where(x => x.Id == 1).Select(x => x.Value);

        query.IsAllowed().Should().BeTrue();
        interceptor.CommandsExecuted.Should().Be(0);
        QueryPlanStore.TryGet(typeof(SqliteDataContext), query.GetOrCreatePlanKey(null), out _, out _)
            .Should().BeTrue("the miss path of IsAllowed publishes the plan like an execution");

        interceptor.DeniedOperation = EntityOperation.Select;
        query.IsAllowed().Should().BeFalse();
        interceptor.CommandsExecuted.Should().Be(0);
        FluentActions.Invoking(() => query.ToList()).Should().Throw<UnauthorizedAccessException>();

        interceptor.DeniedOperation = null;
        query.IsAllowed().Should().BeTrue();
        query.ToList().Should().Equal(10);

        using var unguarded = new SqliteDataContext(connection, new DataContextBuilder());
        unguarded.From<AccessRow>().Where(x => x.Id == 1).Select(x => x.Value).IsAllowed().Should().BeTrue();
    }

    [Fact]
    public void DataContextIsAllowed_AnswersPerPairAndForQuery()
    {
        using var connection = OpenDatabase();
        var interceptor = new AccessInterceptor();
        using var context = new SqliteDataContext(connection, new DataContextBuilder().AddInterceptor(interceptor));

        context.IsAllowed(typeof(AccessRow), EntityOperation.Select).Should().BeTrue();
        context.IsAllowed(typeof(AccessRow), EntityOperation.Delete).Should().BeTrue();

        interceptor.DeniedOperation = EntityOperation.Delete;
        context.IsAllowed(typeof(AccessRow), EntityOperation.Delete).Should().BeFalse();
        context.IsAllowed(typeof(AccessRow), EntityOperation.Select).Should().BeTrue();

        var query = context.From<AccessRow>().Where(x => x.Id == 1).Select(x => x.Value);
        context.IsAllowed(query).Should().BeTrue();

        interceptor.DeniedOperation = EntityOperation.Select;
        context.IsAllowed(query).Should().BeFalse();
        interceptor.CommandsExecuted.Should().Be(0);

        FluentActions.Invoking(() => context.IsAllowed(null!, EntityOperation.Select))
            .Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => context.IsAllowed<object>(null!))
            .Should().Throw<ArgumentNullException>();
    }

    private sealed class PlainPolicy : IEntityAccessPolicy
    {
        public List<(Type, EntityOperation)> Requests { get; } = [];

        public bool IsDenied(Type entityType, EntityOperation operation, IDataContext dataContext)
        {
            Requests.Add((entityType, operation));
            return false;
        }
    }

    [Theory]
    [InlineData(EntityOperation.Insert)]
    [InlineData(EntityOperation.Update)]
    [InlineData(EntityOperation.Delete)]
    public void MappedMutation_AppliesThePolicyBeforeChangingRows(EntityOperation operation)
    {
        using var connection = OpenDatabase();
        var interceptor = new AccessInterceptor { DeniedOperation = operation };
        using var context = new SqliteDataContext(connection, new DataContextBuilder().AddInterceptor(interceptor));
        int Mutate() => operation switch
        {
            EntityOperation.Insert => context.CreateInsertBuilder<AccessRow>()
                .Values(new AccessRow { Id = 2, Value = 20 }).Insert(),
            EntityOperation.Update => context.CreateUpdateBuilder<AccessRow>()
                .Where(x => x.Id == 1).Set(x => x.Value, 20).Update(),
            EntityOperation.Delete => context.CreateDeleteBuilder<AccessRow>()
                .Where(x => x.Id == 1).Delete(),
            _ => throw new ArgumentOutOfRangeException(nameof(operation), operation, null),
        };

        FluentActions.Invoking(() => Mutate()).Should().Throw<UnauthorizedAccessException>().WithMessage(Denial);
        interceptor.Requests.Should().Contain(x => x.EntityType == typeof(AccessRow) && x.Operation == operation);
        interceptor.CommandsExecuted.Should().Be(0);
        context.From<AccessRow>().Select(x => x.Value).ToList().Should().Equal(10);

        interceptor.DeniedOperation = null;
        Mutate().Should().Be(1);
        int[] expected = operation switch
        {
            EntityOperation.Insert => [10, 20],
            EntityOperation.Update => [20],
            _ => [],
        };
        context.From<AccessRow>().OrderBy(x => x.Id).Select(x => x.Value).ToList().Should().Equal(expected);
    }

    [Fact]
    public void InsertFromQuery_RequiresBothSelectAndInsertForTheSameType()
    {
        using var connection = OpenDatabase();
        var interceptor = new AccessInterceptor { DeniedOperation = EntityOperation.Select };
        using var context = new SqliteDataContext(connection, new DataContextBuilder().AddInterceptor(interceptor));
        int Copy() => context.CreateInsertBuilder<AccessRow>()
            .Values(context.From<AccessRow>().Where(x => x.Id == 1),
                x => new AccessRow { Id = x.Id + 1, Value = x.Value })
            .Insert();

        FluentActions.Invoking(() => Copy()).Should().Throw<UnauthorizedAccessException>().WithMessage(Denial);
        interceptor.CommandsExecuted.Should().Be(0);
        interceptor.DeniedOperation = null;
        context.From<AccessRow>().Count().Should().Be(1);
        interceptor.Requests.Clear();

        Copy().Should().Be(1);
        interceptor.Requests.Select(x => (x.EntityType, x.Operation)).Should().BeEquivalentTo(
            new[] { (typeof(AccessRow), EntityOperation.Select), (typeof(AccessRow), EntityOperation.Insert) });
        context.From<AccessRow>().OrderBy(x => x.Id).Select(x => x.Id).ToList().Should().Equal(1, 2);
    }

    [Fact]
    public async Task CsvStreaming_DenialDoesNotWriteToTheDestination()
    {
        using var connection = OpenDatabase();
        var interceptor = new AccessInterceptor { DeniedOperation = EntityOperation.Select };
        using var context = new SqliteDataContext(connection, new DataContextBuilder().AddInterceptor(interceptor));
        using var output = new MemoryStream();
        var query = context.From<AccessRow>().Select(x => x.Value);

        await FluentActions.Awaiting(() => query.WriteCsvAsync(output, cancellationToken: TestContext.Current.CancellationToken)).Should()
            .ThrowAsync<UnauthorizedAccessException>().WithMessage(Denial);
        output.Length.Should().Be(0);
        interceptor.CommandsExecuted.Should().Be(0);

        interceptor.DeniedOperation = null;
        await query.WriteCsvAsync(output, cancellationToken: TestContext.Current.CancellationToken);
        output.Length.Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task SplitLoad_DenialOnChildPreventsParentExecution()
    {
        using var connection = OpenDatabase();
        var interceptor = new AccessInterceptor { DeniedEntity = typeof(AccessChild) };
        using var context = new SqliteDataContext(connection, new DataContextBuilder().AddInterceptor(interceptor));
        context.From<AccessChild>();
        var parent = context.From<AccessParent>(mapping => mapping.HasMany(p => p.Children, c => c.ParentId));
        var query = parent.LoadWith(p => p.Children, c => c.From<AccessChild>(),
            p => p.Id, c => c.ParentId, EagerLoadMode.SplitQuery);

        FluentActions.Invoking(() => query.ToList()).Should().Throw<UnauthorizedAccessException>()
            .WithMessage($"*Entity access denied: Select on '*{nameof(AccessChild)}'*");
        interceptor.CommandsExecuted.Should().Be(0);

        interceptor.DeniedEntity = null;
        interceptor.Requests.Clear();
        var rows = await query.ToListAsync(TestContext.Current.CancellationToken);
        rows.Single().Children.Select(c => c.Id).Should().Equal(11);
        interceptor.Requests.Select(x => (x.EntityType, x.Operation)).Should()
            .BeEquivalentTo(new[] { (typeof(AccessParent), EntityOperation.Select), (typeof(AccessChild), EntityOperation.Select) });
        interceptor.CommandsExecuted.Should().Be(2);
    }

    private static SqliteConnection OpenDatabase()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        try
        {
            connection.Open();
            using var seed = connection.CreateCommand();
            seed.CommandText = """
                CREATE TABLE access_interceptor_rows (id INTEGER PRIMARY KEY, value INTEGER NOT NULL);
                INSERT INTO access_interceptor_rows (id, value) VALUES (1, 10);
                CREATE TABLE access_interceptor_children (id INTEGER PRIMARY KEY, parent_id INTEGER NOT NULL);
                INSERT INTO access_interceptor_children (id, parent_id) VALUES (11, 1);
                CREATE TABLE access_interceptor_links (parent_id INTEGER NOT NULL, child_id INTEGER NOT NULL);
                INSERT INTO access_interceptor_links (parent_id, child_id) VALUES (1, 11);
                """;
            seed.ExecuteNonQuery();
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    [Table("access_interceptor_rows")]
    public sealed class AccessRow
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("value")]
        public int Value { get; set; }

    }

    [Table("access_interceptor_rows")]
    public sealed class AccessParent
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        public ICollection<AccessChild> Children { get; } = [];
    }

    [Table("access_interceptor_children")]
    public sealed class AccessChild
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("parent_id")]
        public int ParentId { get; set; }
    }

    [Table("access_interceptor_rows")]
    public sealed class AccessGroup
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        public ICollection<AccessChild> Children { get; } = [];
    }

    [Table("access_interceptor_links")]
    public sealed class AccessLink
    {
        [Column("parent_id")]
        public int ParentId { get; set; }

        [Column("child_id")]
        public int ChildId { get; set; }
    }

    private sealed class AccessInterceptor : IEntityAccessPolicy, IQueryInterceptor
    {
        public EntityOperation? DeniedOperation { get; set; }
        public Type? DeniedEntity { get; set; }
        public List<(Type EntityType, EntityOperation Operation, IDataContext Context)> Requests { get; } = [];
        public int CommandsExecuted { get; private set; }

        public bool IsDenied(Type entityType, EntityOperation operation, IDataContext dataContext)
        {
            Requests.Add((entityType, operation, dataContext));
            return operation == DeniedOperation || entityType == DeniedEntity;
        }

        public void CommandExecuted(CommandEventData eventData, DbCommand command, TimeSpan elapsed)
            => CommandsExecuted++;
    }
}
