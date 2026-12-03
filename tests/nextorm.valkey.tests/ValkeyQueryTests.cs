using FluentAssertions;
using NextORM.Core;
using Xunit;

namespace NextORM.Valkey.Tests;

public sealed class ValkeyQueryTests
{
    [Fact]
    public void PreparesTypedTextScoreAndUsesItsNativeValue()
    {
        using var context = new ValkeyDataContext(new ScriptedTransport());
        context.RegisterMapping(new ValkeyEntityMapping<Document>("documents", ValkeyStorageKind.Hash,
            [new(nameof(Document.Text), "body", "text", ValkeyFieldKind.Text)]));

        var results = context.From<Document>().Where(row => ValkeySearch.Term(row.Text, "hello"))
            .Select(row => new { row.Text, Score = ValkeySearch.Score() }).ToList();

        results.Should().ContainSingle().Which.Should().BeEquivalentTo(new { Text = "hello", Score = 0.25 });
    }

    [Fact]
    public void AnyUsesTrustedCoreArtifactAndNoContent()
    {
        var transport = new ScriptedTransport();
        using var context = new ValkeyDataContext(transport);
        context.RegisterMapping(new ValkeyEntityMapping<Document>("documents", ValkeyStorageKind.Hash,
            [new(nameof(Document.Text), "body", "text", ValkeyFieldKind.Text)]));

        context.From<Document>().Any().Should().BeTrue();
        transport.LastRequest.Should().BeEquivalentTo(new { NoContent = true, Count = 1 });
    }

    [Fact]
    public void CountUsesNativeUnpagedTotal()
    {
        var transport = new ScriptedTransport();
        using var context = CreateNumericContext(transport);
        context.From<Document>().Count().Should().Be(1);
        transport.LastRequest.Should().BeEquivalentTo(new { NoContent = true, Count = 0 });
    }

    [Fact]
    public void GroupedProjectionUsesServerGroupAndReducer()
    {
        var transport = new ScriptedTransport();
        using var context = CreateNumericContext(transport);
        var rows = context.From<Document>().GroupBy(row => new { row.Sequence })
            .Select(row => new { row.Sequence, Total = SqlFunctions.Sql.count() }).ToList();

        rows.Should().BeEmpty();
        transport.LastStages.Should().Contain("GROUPBY").And.Contain("REDUCE").And.Contain("COUNT");
        transport.LastRequest.Should().BeNull();
    }

    [Fact]
    public void PositionalValuesBindOnEachExecution()
    {
        var transport = new ScriptedTransport();
        using var context = CreateNumericContext(transport);
        var command = context.From<Document>()
            .Where(row => row.Sequence >= SqlFunctions.Parameter<long>(0))
            .Select(row => 1);
        command.ToList(3L);
        transport.LastRequest!.Query.Should().Contain("[3 ");
        command.ToList(8L);
        transport.LastRequest!.Query.Should().Contain("[8 ");
    }

    [Fact]
    public void KNearestDoesNotRetainVectorValuesAndClampsOutOfRangeOffset()
    {
        var transport = new ScriptedTransport();
        using var context = new ValkeyDataContext(transport);
        context.RegisterMapping(new ValkeyEntityMapping<Document>("documents", ValkeyStorageKind.Hash,
            [new(nameof(Document.Embedding), "vec", "embedding", ValkeyFieldKind.Vector, Loadable: false,
                Vector: new(2, "L2", "FLAT", "FLOAT32"))]));
        var query = context.From<Document>()
            .Where(row => ValkeySearch.Nearest(row.Embedding, SqlFunctions.Parameter<ReadOnlyMemory<float>>(0), 2))
            .Select(row => 7);

        query.ToList(new ReadOnlyMemory<float>([0, 0])).Should().Equal(7, 7);
        var first = transport.LastRequest!.Vector.ToArray();
        query.ToList(new ReadOnlyMemory<float>([2, 1])).Should().Equal(7, 7);
        transport.LastRequest!.Vector.ToArray().Should().NotEqual(first);
        var previousCalls = transport.SearchCalls;
        query.Offset(2).ToList(new ReadOnlyMemory<float>([2, 1])).Should().BeEmpty();
        transport.SearchCalls.Should().Be(previousCalls);
    }

    [Fact]
    public void TextContainsFailsBeforeAnyServerCommand()
    {
        var transport = new ScriptedTransport();
        using var context = new ValkeyDataContext(transport);
        context.RegisterMapping(new ValkeyEntityMapping<Document>("documents", ValkeyStorageKind.Hash,
            [new(nameof(Document.Text), "body", "text", ValkeyFieldKind.Text)]));

        var query = () => context.From<Document>().Where(row => row.Text.Contains("text")).ToList();
        query.Should().Throw<NotSupportedException>().WithMessage("*predicate node*");
        transport.SchemaReads.Should().Be(0);
        transport.LastRequest.Should().BeNull();
    }

    [Theory]
    [InlineData(EagerLoadMode.SplitQuery)]
    [InlineData(EagerLoadMode.SingleQuery)]
    public void LoadWithFailsBeforeParentAndChildCommands(EagerLoadMode mode)
    {
        var transport = new ScriptedTransport();
        using var context = CreateNumericContext(transport);
        var load = () => context.From<Document>().LoadWith(
            row => row.Children, _ => throw new InvalidOperationException("child factory ran"),
            row => row.Sequence, child => child.Sequence, mode);
        load.Should().Throw<NotSupportedException>().WithMessage("*LoadWith*");
        transport.SchemaReads.Should().Be(0);
        transport.LastRequest.Should().BeNull();
    }

    private static ValkeyDataContext CreateNumericContext(ScriptedTransport transport)
    {
        var context = new ValkeyDataContext(transport);
        context.RegisterMapping(new ValkeyEntityMapping<Document>("documents", ValkeyStorageKind.Hash,
            [new(nameof(Document.Sequence), "seq", "sequence", ValkeyFieldKind.Numeric)]));
        return context;
    }

    public sealed class Document
    {
        public string Text { get; set; } = "";
        public long Sequence { get; set; }
        public ICollection<Document> Children { get; set; } = [];
        public float[] Embedding { get; set; } = [];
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
                    ["seq"] = new("sequence", ValkeyFieldKind.Numeric, true, false),
                    ["vec"] = new("embedding", ValkeyFieldKind.Vector, false, false, Vector: new(2, "L2", "FLAT", "FLOAT32"))
                }));
        }

        public ValueTask<SearchPage> Search(SearchRequest request, CancellationToken cancellationToken)
        {
            LastRequest = request;
            SearchCalls++;
            return ValueTask.FromResult(new SearchPage(1, request.Count == 0 ? [] :
                [new("item:1"u8.ToArray(), 0.25, new Dictionary<string, object?> { ["body"] = "hello"u8.ToArray() })]));
        }

        public ValueTask<IReadOnlyList<IReadOnlyDictionary<string, object?>>> Aggregate(
            string index, string query, IReadOnlyList<string> stages, int offset, int count, CancellationToken cancellationToken)
        {
            LastStages = stages;
            return ValueTask.FromResult<IReadOnlyList<IReadOnlyDictionary<string, object?>>>([]);
        }
    }
}
