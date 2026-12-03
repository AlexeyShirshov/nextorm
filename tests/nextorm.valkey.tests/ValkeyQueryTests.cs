using FluentAssertions;
using NextORM.Core;
using Xunit;

namespace NextORM.Valkey.Tests;

public sealed class ValkeyQueryTests
{
    [Fact]
    public void UsesFluentEntityMetadataForFieldsAndReturnedKeys()
    {
        using var context = new ValkeyDataContext(new ScriptedTransport());
        var documents = context.From<ConvertedDocument>(config =>
        {
            config.HasValkeyIndex("documents", ValkeyStorageKind.Hash, ValkeyKeyMode.ReturnedKey);
            config.Property(doc => doc.Title).HasValkeyField("body", "text", ValkeyFieldKind.Text)
                .HasConversion(new CaptionConverter());
            config.Property(doc => doc.Key).Key().HasConversion(new CaptionConverter());
        });

        var document = documents.ToList().Should().ContainSingle().Which;
        document.Title.Should().Be(new Caption("hello"));
        document.Key.Should().Be(new Caption("item:1"));
        documents.Select(row => row).ToList().Should().ContainSingle().Which.Should().BeEquivalentTo(document);
    }

    [Fact]
    public void KeepsIndexMetadataLocalToEachContext()
    {
        var firstTransport = new ScriptedTransport();
        var secondTransport = new ScriptedTransport();
        using var first = new ValkeyDataContext(firstTransport);
        using var second = new ValkeyDataContext(secondTransport);

        first.From<Document>(config => config.HasValkeyIndex("first", ValkeyStorageKind.Hash));
        second.From<Document>(config => config.HasValkeyIndex("second", ValkeyStorageKind.Hash));

        first.From<Document>().Count().Should().Be(1);
        second.From<Document>().Count().Should().Be(1);
        firstTransport.LastRequest!.Index.Should().Be("first");
        secondTransport.LastRequest!.Index.Should().Be("second");
    }

    [Fact]
    public void PreparesTypedTextScoreAndUsesItsNativeValue()
    {
        using var context = new ValkeyDataContext(new ScriptedTransport());
        var results = FromText(context).Where(row => ValkeySearch.Term(row.Text, "hello"))
            .Select(row => new { row.Text, Score = ValkeySearch.Score() }).ToList();

        results.Should().ContainSingle().Which.Should().BeEquivalentTo(new { Text = "hello", Score = 0.25 });
    }

    [Fact]
    public void SharedContainsBindsOneLiteralTokenAndRejectsMultipleWords()
    {
        var transport = new ScriptedTransport();
        using var context = new ValkeyDataContext(transport);
        var query = FromText(context)
            .Where(row => SqlFunctions.Sql.contains(row.Text, SqlFunctions.Parameter<string>(0)))
            .Select(row => row.Text);

        query.ToList("hello").Should().ContainSingle().Which.Should().Be("hello");
        transport.LastRequest!.Query.Should().Be("@body:(hello)");
        query.ToList("hello*").Should().ContainSingle();
        transport.LastRequest!.Query.Should().Be(@"@body:(hello\*)");

        var multipleWords = () => query.ToList("hello world");
        multipleWords.Should().Throw<ArgumentException>().WithMessage("*whitespace*");
        transport.SearchCalls.Should().Be(2);
    }

    [Fact]
    public void AnyUsesTrustedCoreArtifactAndNoContent()
    {
        var transport = new ScriptedTransport();
        using var context = new ValkeyDataContext(transport);
        FromText(context).Any().Should().BeTrue();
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
        var query = context.From<Document>(config =>
        {
            config.HasValkeyIndex("documents", ValkeyStorageKind.Hash);
            config.Property(row => row.Embedding).HasValkeyField("vec", "embedding", ValkeyFieldKind.Vector,
                loadable: false, vector: new(2, "L2", "FLAT", "FLOAT32"));
        })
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
    public void SharedVectorSearchUsesServerFilterAndProjectsOnlyRequestedFields()
    {
        var transport = new ScriptedTransport();
        using var context = CreateVectorContext(transport);
        var query = context.From<VectorDocument>().Where(row => row.Sequence >= 3)
            .VectorSearch(row => row.Embedding, new Vector([2f, 1f]), VectorDistanceMetric.Euclidean, 1,
                (row, distance) => new { row.Text, Distance = distance }, VectorSearchMode.Exact);

        var hit = query.ToList().Should().ContainSingle().Which;
        hit.Text.Should().Be("hello");
        hit.Distance.Should().Be(3);
        var request = transport.LastRequest!;
        request.Query.Should().Contain("@seq:[3 ").And.EndWith("=>[KNN 1 @vec $nextorm_vector AS nextorm_distance]");
        request.Returns.Select(field => field.Alias).Should().Equal("body", "nextorm_distance");
        request.Sort.Should().Be("nextorm_distance");
        request.Descending.Should().BeFalse();
    }

    [Theory]
    [InlineData(VectorDistanceMetric.Cosine, VectorSearchMode.Exact, "*requires a COSINE*")]
    [InlineData(VectorDistanceMetric.Euclidean, VectorSearchMode.Approximate, "*requires a HNSW*")]
    public void SharedVectorSearchRejectsIncompatibleIndexBeforeTransport(
        VectorDistanceMetric metric, VectorSearchMode mode, string message)
    {
        var transport = new ScriptedTransport();
        using var context = CreateVectorContext(transport);
        var execute = () => context.From<VectorDocument>()
            .VectorSearch(row => row.Embedding, new Vector([2f, 1f]), metric, 1, (row, distance) => distance, mode)
            .ToList();

        execute.Should().Throw<NotSupportedException>().WithMessage(message);
        transport.SchemaReads.Should().Be(0);
        transport.SearchCalls.Should().Be(0);
    }

    [Fact]
    public void TextContainsFailsBeforeAnyServerCommand()
    {
        var transport = new ScriptedTransport();
        using var context = new ValkeyDataContext(transport);
        var query = () => FromText(context).Where(row => row.Text.Contains("text")).ToList();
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

    [Theory]
    [InlineData("join", "*does not support joins*")]
    [InlineData("subquery", "*not raw SQL or subqueries*")]
    [InlineData("raw SQL", "*does not support raw SQL commands*")]
    [InlineData("insert", "*does not support data modification*")]
    public void UnsupportedOperationsFailBeforeTransport(string operation, string reason)
    {
        var transport = new ScriptedTransport();
        using var context = CreateNumericContext(transport);
        Action execute = operation switch
        {
            "join" => () => context.From<Document>().CrossJoin(context.From<Document>())
                .Select(row => row.Item1.Sequence).ToList(),
            "subquery" => () => context.From(context.From<Document>().Select(row => row.Sequence))
                .Select(row => row).ToList(),
            "raw SQL" => () => ((IRawCommandExecutor)context).ExecuteRaw("select 1"),
            "insert" => () => context.CreateInsertBuilder<Document>().Insert(),
            _ => throw new ArgumentOutOfRangeException(nameof(operation))
        };

        execute.Should().Throw<NotSupportedException>().WithMessage(reason);
        transport.SchemaReads.Should().Be(0);
        transport.SearchCalls.Should().Be(0);
        transport.LastStages.Should().BeNull();
    }

    [Fact]
    public void KNearestRejectsCountAndGroupingBeforeTransport()
    {
        var transport = new ScriptedTransport();
        using var context = new ValkeyDataContext(transport);
        context.From<Document>(config =>
        {
            config.HasValkeyIndex("documents", ValkeyStorageKind.Hash);
            config.Property(row => row.Sequence).HasValkeyField("seq", "sequence", ValkeyFieldKind.Numeric);
            config.Property(row => row.Embedding).HasValkeyField("vec", "embedding", ValkeyFieldKind.Vector,
                loadable: false, vector: new(2, "L2", "FLAT", "FLOAT32"));
        });
        ReadOnlyMemory<float> vector = new float[] { 0, 0 };

        var count = () => context.From<Document>()
            .Where(row => ValkeySearch.Nearest(row.Embedding, vector, 2)).Count();
        var group = () => context.From<Document>()
            .Where(row => ValkeySearch.Nearest(row.Embedding, vector, 2))
            .GroupBy(row => new { row.Sequence })
            .Select(row => new { row.Sequence, Total = SqlFunctions.Sql.count() }).ToList();

        count.Should().Throw<NotSupportedException>().WithMessage("*KNN does not support scalar Count*");
        group.Should().Throw<NotSupportedException>().WithMessage("*KNN does not support grouping*");
        transport.SchemaReads.Should().Be(0);
        transport.SearchCalls.Should().Be(0);
        transport.LastStages.Should().BeNull();
    }

    [Fact]
    public void UpdateAndMergeRejectBeforeTransport()
    {
        var transport = new ScriptedTransport();
        using var context = CreateNumericContext(transport);

        var update = () => context.CreateUpdateBuilder<Document>().Update();
        var merge = () => context.CreateMergeBuilder<Document>().Merge();

        update.Should().Throw<NotSupportedException>().WithMessage("*does not support data modification*");
        merge.Should().Throw<NotSupportedException>().WithMessage("*does not support data modification*");
        transport.SchemaReads.Should().Be(0);
        transport.SearchCalls.Should().Be(0);
        transport.LastStages.Should().BeNull();
    }

    [Fact]
    public void UserExistsProjectionIsNotTreatedAsTrustedAny()
    {
        var transport = new ScriptedTransport();
        using var context = CreateNumericContext(transport);
        var subquery = context.From<Document>().Select(row => row.Sequence);
        var query = () => context.From<Document>()
            .Select(row => SqlFunctions.Sql.exists(subquery)).ToList();

        query.Should().Throw<NotSupportedException>().WithMessage("*cannot translate projection*Call*");
        transport.SchemaReads.Should().Be(0);
        transport.SearchCalls.Should().Be(0);
        transport.LastStages.Should().BeNull();
    }

    private static EntityBuilder<Document> FromText(ValkeyDataContext context) =>
        context.From<Document>(config =>
        {
            config.HasValkeyIndex("documents", ValkeyStorageKind.Hash);
            config.Property(row => row.Text).HasValkeyField("body", "text", ValkeyFieldKind.Text);
        });

    private static ValkeyDataContext CreateNumericContext(ScriptedTransport transport)
    {
        var context = new ValkeyDataContext(transport);
        context.From<Document>(config =>
        {
            config.HasValkeyIndex("documents", ValkeyStorageKind.Hash);
            config.Property(row => row.Sequence).HasValkeyField("seq", "sequence", ValkeyFieldKind.Numeric);
        });
        return context;
    }

    private static ValkeyDataContext CreateVectorContext(ScriptedTransport transport)
    {
        var context = new ValkeyDataContext(transport);
        context.From<VectorDocument>(config =>
        {
            config.HasValkeyIndex("documents", ValkeyStorageKind.Hash);
            config.Property(row => row.Text).HasValkeyField("body", "text", ValkeyFieldKind.Text);
            config.Property(row => row.Sequence).HasValkeyField("seq", "sequence", ValkeyFieldKind.Numeric);
            config.Property(row => row.Embedding).HasValkeyField("vec", "embedding", ValkeyFieldKind.Vector,
                loadable: false, vector: new(2, "L2", "FLAT", "FLOAT32"));
        });
        return context;
    }

    public sealed class VectorDocument
    {
        public string Text { get; set; } = "";
        public long Sequence { get; set; }
        public Vector Embedding { get; set; } = new([]);
    }

    public sealed class Document
    {
        public string Text { get; set; } = "";
        public long Sequence { get; set; }
        public ICollection<Document> Children { get; set; } = [];
        public float[] Embedding { get; set; } = [];
    }

    public sealed record Caption(string Value);

    public sealed class ConvertedDocument
    {
        public Caption Title { get; set; } = new("");
        public Caption Key { get; set; } = new("");
    }

    private sealed class CaptionConverter : ValueConverter<Caption, string>
    {
        public override string? ConvertToProvider(Caption? model) => model?.Value;

        public override Caption? ConvertFromProvider(string? provider) => provider is null ? null : new(provider);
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
                [new("item:1"u8.ToArray(), 0.25, new Dictionary<string, object?>
                {
                    ["body"] = "hello"u8.ToArray(),
                    ["nextorm_distance"] = "9"u8.ToArray()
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
