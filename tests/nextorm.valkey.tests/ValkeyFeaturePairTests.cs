using FluentAssertions;
using NextORM.Core;
using NextORM.Core.Repositories;
using NextORM.Extensions;
using Xunit;

namespace NextORM.Valkey.Tests;

// Direct xUnit evidence for the Valkey Search pairs of #626 that were not mapped in the
// provider feature test matrix: QEX-001, QEX-003, QLN-001, QLN-002, DCX-001, SPE-001,
// PEX-001, PEX-002. The PEX scripted cases here verify the FT.AGGREGATE GROUPBY/REDUCE/FILTER
// stages; the same pairs run live against a real Valkey Search server in
// tests/nextorm.valkey.integration.tests (SelectGroup*, Dcx002_*). DCX-002-VALKEY has no
// scripted test here: GlideClient cannot be constructed without a server, and generic
// AddNextOrmContext<ValkeyDataContext>() cannot construct its (GlideClient, bool) ctor; the
// live test registers that public ctor as a scoped IDataContext factory over a live
// GlideClient instead. The DataContextBuilder registration (DCX-003-VALKEY, UseValkey) is
// covered scripted in ValkeyBuilderRegistrationTests through the internal transport seam.
// The scripted transport mirrors ValkeyQueryTests: one stored row (body = "hello").
public sealed class ValkeyFeaturePairTests
{
    // QEX-001-VALKEY: a prepared typed command rebinds its positional parameter per execution.
    [Fact]
    public void Qex001_PreparedBufferedCommandRebindsPositionalParameter()
    {
        var transport = new ScriptedTransport();
        using var context = CreateContext(transport);
        var prepared = context.From<Document>()
            .Where(row => row.Sequence >= SqlFunctions.Parameter<long>(0))
            .Select(row => row.Text)
            .PrepareBuffered(cancellationToken: TestContext.Current.CancellationToken);

        prepared.ToList(context, 3L).Should().Equal("hello");
        transport.LastRequest!.Query.Should().Contain("[3 ");
        prepared.ToList(context, 8L).Should().Equal("hello");
        transport.LastRequest!.Query.Should().Contain("[8 ");
        transport.SearchCalls.Should().Be(2);
    }

    // QEX-003-VALKEY: ToAsyncEnumerable streams rows through the scripted transport.
    [Fact]
    public async Task Qex003_ToAsyncEnumerableStreamsScriptedRows()
    {
        var token = TestContext.Current.CancellationToken;
        var transport = new ScriptedTransport();
        using var context = CreateContext(transport);

        var names = new List<string>();
        await foreach (var name in context.From<Document>().Where(row => row.Sequence >= 3)
                           .Select(row => row.Text).ToAsyncEnumerable(token))
            names.Add(name);

        names.Should().Equal("hello");
        transport.SearchCalls.Should().BeGreaterThan(0);
        transport.LastRequest!.Query.Should().Contain("[3 ");
    }

    // QLN-001-VALKEY: AsQueryable().Where().Select() over a mapped source.
    [Fact]
    public void Qln001_AsQueryableWhereSelect()
    {
        var transport = new ScriptedTransport();
        using var context = CreateContext(transport);

        var names = context.From<Document>().AsQueryable()
            .Where(row => row.Sequence >= 3).Select(row => row.Text).ToList();

        names.Should().Equal("hello");
        transport.LastRequest!.Query.Should().Contain("[3 ");
    }

    // QLN-002-VALKEY: IRepository<T> itself is the root of a simple LINQ query. The
    // repository configure callback binds the Valkey index/fields on first use.
    [Fact]
    public void Qln002_RepositoryRootLinq()
    {
        var transport = new ScriptedTransport();
        using var context = new ValkeyDataContext(transport);
        var repositories = new DocumentRepositories(context);
        IQueryable<Document> root = repositories.Documents;

        var names = root.Where(row => row.Sequence >= 3).Select(row => row.Text).ToList();

        names.Should().Equal("hello");
        transport.LastRequest!.Query.Should().Contain("[3 ");
    }

    // DCX-001-VALKEY: disposal blocks further queries, repeated disposal is a no-op,
    // and no transport call happens after disposal.
    [Fact]
    public async Task Dcx001_DisposeBlocksFurtherQueries()
    {
        var transport = new ScriptedTransport();
        var context = CreateContext(transport);
        context.From<Document>().Count().Should().Be(1);
        var callsBeforeDispose = transport.SearchCalls;

        context.Dispose();
        FluentActions.Invoking(() => context.From<Document>().Count())
            .Should().Throw<ObjectDisposedException>();
        transport.SearchCalls.Should().Be(callsBeforeDispose);
        FluentActions.Invoking(() => context.Dispose()).Should().NotThrow();

        var asyncTransport = new ScriptedTransport();
        var asyncContext = CreateContext(asyncTransport);
        await asyncContext.DisposeAsync();
        FluentActions.Invoking(() => asyncContext.From<Document>().Count())
            .Should().Throw<ObjectDisposedException>();
        asyncTransport.SearchCalls.Should().Be(0);
    }

    // SPE-001-VALKEY: the IDataContext planning role prepares typed commands (both the
    // policy-less IQueryMaterializer overload and PreparedCommandCache.None), the execution
    // role runs them, and an undefined cache policy is refused instead of substituted.
    [Fact]
    public void Spe001_DataContextRolesPrepareAndExecute()
    {
        var transport = new ScriptedTransport();
        using var context = CreateContext(transport);
        IDataContext dataContext = context;

        var command = context.From<Document>().Where(row => row.Sequence >= 3).Select(row => row.Text);
        var prepared = dataContext.GetPreparedQueryCommand(command, createEnumerator: false, storeInCache: false, TestContext.Current.CancellationToken);
        prepared.Should().NotBeNull();
        prepared.ToList(dataContext).Should().Equal("hello");
        transport.LastRequest!.Query.Should().Contain("[3 ");

        var noneCommand = context.From<Document>().Where(row => row.Sequence >= 3).Select(row => row.Text);
        var nonePrepared = dataContext.GetPreparedQueryCommand(noneCommand, createEnumerator: false, storeInCache: false, PreparedCommandCache.None, TestContext.Current.CancellationToken);
        nonePrepared.ToList(dataContext).Should().Equal("hello");

        var rejected = context.From<Document>().Select(row => row.Text);
        FluentActions.Invoking(() => dataContext.GetPreparedQueryCommand(rejected, createEnumerator: false, storeInCache: false, (PreparedCommandCache)42, TestContext.Current.CancellationToken))
            .Should().Throw<ArgumentOutOfRangeException>();
    }

    // PEX-001-VALKEY: SelectGroup infers the Sequence key and reduces server-side (FT.AGGREGATE).
    [Fact]
    public void Pex001_SelectGroupCountUsesServerReduction()
    {
        var transport = new ScriptedTransport();
        using var context = CreateContext(transport);

        var rows = context.From<Document>()
            .SelectGroup(row => new { row.Sequence, Total = SqlFunctions.Sql.count() }).ToList();

        rows.Should().BeEmpty();
        transport.LastStages.Should().Contain("GROUPBY").And.Contain("REDUCE").And.Contain("COUNT");
        transport.LastRequest.Should().BeNull();
    }

    // PEX-002-VALKEY: SelectGroupHaving adds a FILTER stage over the server reduction.
    [Fact]
    public void Pex002_SelectGroupHavingCountFilterUsesServerReduction()
    {
        var transport = new ScriptedTransport();
        using var context = CreateContext(transport);

        var rows = context.From<Document>()
            .SelectGroupHaving(row => new { row.Sequence, Rows = SqlFunctions.Sql.count() }, result => result.Rows > 1)
            .ToList();

        rows.Should().BeEmpty();
        transport.LastStages.Should().Contain("GROUPBY").And.Contain("REDUCE").And.Contain("COUNT").And.Contain("FILTER");
        transport.LastRequest.Should().BeNull();
    }

    private static ValkeyDataContext CreateContext(ScriptedTransport transport)
    {
        var context = new ValkeyDataContext(transport);
        context.From<Document>(config =>
        {
            config.HasValkeyIndex("documents", ValkeyStorageKind.Hash);
            config.Property(row => row.Text).HasValkeyField("body", "text", ValkeyFieldKind.Text);
            config.Property(row => row.Sequence).HasValkeyField("seq", "sequence", ValkeyFieldKind.Numeric);
        });
        return context;
    }

    private sealed class DocumentRepositories(IDataContext dataContext) : RepositoryContext(dataContext)
    {
        public IRepository<Document> Documents => Repository<Document>(config =>
        {
            config.HasValkeyIndex("documents", ValkeyStorageKind.Hash);
            config.Property(row => row.Text).HasValkeyField("body", "text", ValkeyFieldKind.Text);
            config.Property(row => row.Sequence).HasValkeyField("seq", "sequence", ValkeyFieldKind.Numeric);
        });
    }

    public sealed class Document
    {
        public string Text { get; set; } = "";
        public long Sequence { get; set; }
    }

    private sealed class ScriptedTransport : IValkeyTransport
    {
        internal SearchRequest? LastRequest { get; private set; }
        internal IReadOnlyList<string>? LastStages { get; private set; }
        internal int SchemaReads { get; private set; }
        internal int SearchCalls { get; private set; }

        public ValueTask<ValkeyIndexSchema> Schema(string index, CancellationToken cancellationToken)
        {
            SchemaReads++;
            return ValueTask.FromResult(new ValkeyIndexSchema(index, ValkeyStorageKind.Hash,
                new Dictionary<string, ValkeySchemaField>
                {
                    ["body"] = new("text", ValkeyFieldKind.Text, true, false),
                    ["seq"] = new("sequence", ValkeyFieldKind.Numeric, true, false)
                }));
        }

        public ValueTask<SearchPage> Search(SearchRequest request, CancellationToken cancellationToken)
        {
            LastRequest = request;
            SearchCalls++;
            return ValueTask.FromResult(new SearchPage(1, request.Count == 0 ? [] :
                [new("item:1"u8.ToArray(), 0.25, new Dictionary<string, object?>
                {
                    ["body"] = "hello"u8.ToArray()
                })]));
        }

        public ValueTask<IReadOnlyList<IReadOnlyDictionary<string, object?>>> Aggregate(
            string index, string query, IReadOnlyList<string> stages, int offset, int count, CancellationToken cancellationToken)
        {
            LastStages = stages;
            return ValueTask.FromResult<IReadOnlyList<IReadOnlyDictionary<string, object?>>>([]);
        }
    }
}
