using System.Buffers.Binary;
using System.Globalization;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using NextORM.Core;
using NextORM.Extensions;
using Valkey.Glide;
using static Valkey.Glide.ConnectionConfiguration;
using Xunit;

namespace NextORM.Valkey.Integration.Tests;

[Trait("Category", "ValkeyLive")]
public sealed class LiveSearchTests
{
    [Fact]
    [Trait("Category", "Diagnostic")]
    public void NativeScoreOracleChecksDocumentAndShape()
    {
        var fields = new Dictionary<GlideString, object?> { [new("title_idx")] = new GlideString("quasar") };
        var docs = new Dictionary<GlideString, object?> { [new("doc:a")] = new object?[] { new GlideString("0.125"), fields } };
        object?[] reply = [1L, docs];
        SearchFixture.ReadNativeScoreReply(reply, "doc:a").Should().Be(0.125);
        var wrongKey = () => SearchFixture.ReadNativeScoreReply(reply, "doc:b");
        wrongKey.Should().Throw<InvalidDataException>();
        docs[new("doc:a")] = new object?[] { new GlideString("NaN"), fields };
        var wrongScore = () => SearchFixture.ReadNativeScoreReply(reply, "doc:a");
        wrongScore.Should().Throw<InvalidDataException>();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SharedVectorSearchFiltersBeforeTopKAndReturnsEuclideanDistance(bool json)
    {
        var token = TestContext.Current.CancellationToken;
        await using var fixture = await SearchFixture.Create(json, token);
        fixture.RegisterSharedVector();

        var hits = await fixture.Context.From<SharedVectorDocument>()
            .Where(doc => doc.Sequence >= 9_007_199_254_740_992L)
            .VectorSearch(doc => doc.Embedding, new Vector([0f, 0f]), VectorDistanceMetric.Euclidean, 2,
                (doc, distance) => new { doc.Title, Distance = distance }, VectorSearchMode.Exact)
            .ToListAsync(token);

        hits.Select(hit => hit.Title).Should().Equal("nebula", "pulsar");
        hits.Select(hit => hit.Distance).Should().Equal(1d, 3d);
    }

    [Fact]
    public async Task SharedVectorSearchReturnsEntitiesAndNegativeInnerProductFromHnsw()
    {
        var token = TestContext.Current.CancellationToken;
        var options = new ValkeyVectorOptions(2, "IP", "HNSW", "FLOAT32", StoredPayload: true);
        await using var fixture = await SearchFixture.Create(false, token, vectorOptions: options);
        fixture.RegisterSharedVector();

        var hits = await fixture.Context.From<SharedVectorDocument>()
            .VectorSearch(doc => doc.Embedding, new Vector([2f, 0f]), VectorDistanceMetric.DotProduct, 2,
                VectorSearchMode.Approximate)
            .ToListAsync(token);

        hits.Select(hit => hit.Entity.Title).Should().Equal("pulsar", "nebula");
        hits.Select(hit => hit.Distance).Should().Equal(-6d, -2d);
        hits[0].Entity.Embedding.ToArray().Should().Equal(3f, 0f);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SharedContainsPreservesNativeSearchScore(bool json)
    {
        var token = TestContext.Current.CancellationToken;
        await using var fixture = await SearchFixture.Create(json, token);
        var nativeScore = await fixture.ReadNativeScore(token);

        var hits = await fixture.Context.From<Document>()
            .Where(doc => SqlFunctions.Sql.contains(doc.Title, "quasar"))
            .Select(doc => new { doc.Title, Score = ValkeySearch.Score() })
            .Limit(3)
            .ToListAsync(token);

        var hit = hits.Should().ContainSingle().Which;
        hit.Title.Should().Be("quasar");
        double.IsFinite(hit.Score).Should().BeTrue();
        hit.Score.Should().BeApproximately(nativeScore, 1e-10);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NearestReturnsTopKInDistanceOrder(bool json)
    {
        var token = TestContext.Current.CancellationToken;
        await using var fixture = await SearchFixture.Create(json, token);
        ReadOnlyMemory<float> vector = new float[] { 0, 0 };

        var hits = await fixture.Context.From<Document>()
            .Where(doc => ValkeySearch.Nearest(doc.Embedding, vector, 2))
            .Select(doc => new { doc.Title, Distance = ValkeySearch.Distance() })
            .ToListAsync(token);

        hits.Select(hit => hit.Title).Should().Equal("quasar", "nebula");
        hits[0].Distance.Should().BeApproximately(0, 1e-6);
        hits[1].Distance.Should().BeApproximately(1, 1e-6);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NumericPredicateUsesIndexedDoubleBoundaryAndMapsStoredFields(bool json)
    {
        var token = TestContext.Current.CancellationToken;
        await using var fixture = await SearchFixture.Create(json, token);

        var below = await fixture.Context.From<Document>()
            .Where(doc => doc.Sequence == 9_007_199_254_740_991L)
            .Select(doc => new { doc.Title, doc.Sequence })
            .ToListAsync(token);
        var exact = below.Should().ContainSingle().Which;
        exact.Title.Should().Be("quasar");
        exact.Sequence.Should().Be(9_007_199_254_740_991L);

        // 2^53 and 2^53 + 1 share one indexed double, unlike the preceding integer.
        var atBoundary = await fixture.Context.From<Document>()
            .Where(doc => doc.Sequence == 9_007_199_254_740_992L)
            .Select(doc => doc.Title)
            .ToListAsync(token);
        atBoundary.Should().BeEquivalentTo(new[] { "nebula", "pulsar" });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DecimalSearchAndSumUseIndexedDoubleSemantics(bool json)
    {
        var token = TestContext.Current.CancellationToken;
        await using var fixture = await SearchFixture.Create(json, token, includeAmounts: true);
        var matching = fixture.Context.From<NumericDocument>().Where(doc => doc.Amount == 0.1m);

        var titles = await matching.Select(doc => doc.Title).ToListAsync(token);
        titles.Should().BeEquivalentTo(new[] { "quasar", "nebula" });

        var results = await matching
            .Select(doc => new { Total = SqlFunctions.Sql.sum(doc.Amount), Count = SqlFunctions.Sql.count() })
            .ToListAsync(token);
        var result = results.Should().ContainSingle().Which;
        result.Count.Should().Be(2);
        result.Total.Should().Be(0.2m);
    }

    [Fact]
    public async Task SortedProjectionWithoutLimitReturnsAllKeysInNumericOrder()
    {
        var token = TestContext.Current.CancellationToken;
        await using var fixture = await SearchFixture.Create(false, token, sortableSequence: true);
        var keys = await fixture.Context.From<SortedDocument>()
            .OrderBy(doc => doc.Sequence).Select(doc => doc.Key).Limit(0).ToListAsync(token);

        keys.Should().Equal("nebula", "pulsar", "quasar");
    }

    public sealed class SortedDocument
    {
        public string Key { get; set; } = "";
        public long Sequence { get; set; }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExplicitStoredVectorProjectionReturnsThePayload(bool json)
    {
        var token = TestContext.Current.CancellationToken;
        await using var fixture = await SearchFixture.Create(json, token);
        fixture.RegisterStoredVector();

        var rows = await fixture.Context.From<DocumentWithStoredVector>()
            .Where(doc => ValkeySearch.Term(doc.Title, "nebula"))
            .Select(doc => doc.Embedding).ToListAsync(token);

        rows.Should().ContainSingle().Which.Should().Equal(1f, 0f);
    }

    [Fact]
    public async Task NearestTerminalsRespectTheTopKBoundary()
    {
        var token = TestContext.Current.CancellationToken;
        await using var fixture = await SearchFixture.Create(false, token);
        ReadOnlyMemory<float> vector = new float[] { 0, 0 };
        var nearest = fixture.Context.From<Document>()
            .Where(doc => ValkeySearch.Nearest(doc.Embedding, vector, 1))
            .Select(doc => doc.Title).Limit(0);

        (await nearest.AnyAsync(token)).Should().BeTrue();
        (await nearest.FirstAsync(token)).Should().Be("quasar");
        (await nearest.SingleAsync(token)).Should().Be("quasar");
        (await nearest.Offset(1).AnyAsync(token)).Should().BeFalse();
    }

    [Fact]
    public async Task AggregateHavingFiltersTheReducedResult()
    {
        var token = TestContext.Current.CancellationToken;
        await using var fixture = await SearchFixture.Create(false, token, sortableSequence: true);
        var rows = await fixture.Context.From<SortedDocument>()
            .Having(doc => SqlFunctions.Sql.sum(doc.Sequence) > 40)
            .Select(doc => new
            {
                Min = SqlFunctions.Sql.min(doc.Sequence),
                Max = SqlFunctions.Sql.max(doc.Sequence),
                Average = SqlFunctions.Sql.avg(doc.Sequence)
            }).ToListAsync(token);

        var row = rows.Should().ContainSingle().Which;
        row.Min.Should().Be(10);
        row.Max.Should().Be(30);
        row.Average.Should().Be(20);

        var filtered = await fixture.Context.From<SortedDocument>()
            .Having(doc => SqlFunctions.Sql.sum(doc.Sequence) > 70)
            .Select(doc => SqlFunctions.Sql.max(doc.Sequence)).ToListAsync(token);
        filtered.Should().BeEmpty();
    }

    // PEX-001-VALKEY (live): SelectGroup infers the Sequence key and FT.AGGREGATE counts each group.
    [Fact]
    public async Task SelectGroupCountUsesServerReduction()
    {
        var token = TestContext.Current.CancellationToken;
        await using var fixture = await SearchFixture.Create(false, token, sortableSequence: true);

        var rows = await fixture.Context.From<SortedDocument>()
            .SelectGroup(doc => new { doc.Sequence, Total = SqlFunctions.Sql.count() }).ToListAsync(token);

        rows.OrderBy(row => row.Sequence).Should().Equal(
            new { Sequence = 10L, Total = 1 },
            new { Sequence = 20L, Total = 1 },
            new { Sequence = 30L, Total = 1 });
    }

    // PEX-002-VALKEY (live): SelectGroupHaving FILTERs the server-side reduction.
    [Fact]
    public async Task SelectGroupHavingCountFilterUsesServerReduction()
    {
        var token = TestContext.Current.CancellationToken;
        await using var fixture = await SearchFixture.Create(false, token, sortableSequence: true);

        var passing = await fixture.Context.From<SortedDocument>()
            .SelectGroupHaving(doc => new { doc.Sequence, Rows = SqlFunctions.Sql.count() },
                result => result.Rows > 0).ToListAsync(token);
        passing.Should().HaveCount(3);
        passing.Select(row => row.Sequence).OrderBy(sequence => sequence).Should().Equal(10L, 20L, 30L);

        var failing = await fixture.Context.From<SortedDocument>()
            .SelectGroupHaving(doc => new { doc.Sequence, Rows = SqlFunctions.Sql.count() },
                result => result.Rows > 1).ToListAsync(token);
        failing.Should().BeEmpty("every seeded Sequence group has exactly one row");
    }

    // DCX-002-VALKEY (live): the public ValkeyDataContext(GlideClient, ownsClient) ctor registered
    // as a scoped IDataContext factory resolves one instance per scope, executes against the live
    // server, and is disposed with its scope (the externally owned client survives for the next scope).
    // The generic core path AddNextOrmContext<ValkeyDataContext>() cannot construct this context:
    // its only public ctor additionally requires an unregisterable bool parameter (probe-verified, #626 n3).
    [Fact]
    public async Task Dcx002_DiRegistrationResolvesValkeyContextScoped()
    {
        var token = TestContext.Current.CancellationToken;
        await using var fixture = await SearchFixture.Create(false, token, sortableSequence: true);
        var services = new ServiceCollection();
        services.AddSingleton(fixture.Client);
        services.AddScoped<IDataContext>(sp => new ValkeyDataContext(sp.GetRequiredService<GlideClient>(), ownsClient: false));
        using var provider = services.BuildServiceProvider();
        var scope = provider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<IDataContext>();
        context.Should().NotBeNull();
        scope.ServiceProvider.GetRequiredService<IDataContext>().Should().BeSameAs(context);
        fixture.ConfigureSortedDocument((ValkeyDataContext)context);
        context.From<SortedDocument>().Count().Should().Be(3);
        scope.Dispose();
        FluentActions.Invoking(() => context.From<SortedDocument>().Count()).Should().Throw<ObjectDisposedException>();
        using var scope2 = provider.CreateScope();
        var context2 = scope2.ServiceProvider.GetRequiredService<IDataContext>();
        context2.Should().NotBeSameAs(context);
        fixture.ConfigureSortedDocument((ValkeyDataContext)context2);
        context2.From<SortedDocument>().Count().Should().Be(3);
    }

    public sealed class DocumentWithStoredVector
    {
        public string Title { get; set; } = "";
        public float[] Embedding { get; set; } = [];
    }

    public sealed class SharedVectorDocument
    {
        public string Title { get; set; } = "";
        public long Sequence { get; set; }
        public Vector Embedding { get; set; } = new([]);
    }

    public sealed class NumericDocument
    {
        public string Title { get; set; } = "";
        public decimal Amount { get; set; }
    }

    public sealed class Document
    {
        public string Title { get; set; } = "";
        public long Sequence { get; set; }
        public float[] Embedding { get; set; } = [];
    }

    [Fact]
    public async Task JsonProjectionDistinguishesMissingNullAndString()
    {
        var token = TestContext.Current.CancellationToken;
        await using var fixture = await SearchFixture.Create(true, token);

        var rows = await fixture.Context.From<JsonDocumentFields>()
            .Where(doc => ValkeySearch.Term(doc.Title, "quasar"))
            .Select(doc => new { doc.Missing, doc.ExplicitNull, doc.Literal })
            .Limit(1)
            .ToListAsync(token);

        var row = rows.Should().ContainSingle().Which;
        row.Missing.Should().BeNull();
        row.ExplicitNull.Should().BeNull();
        row.Literal.Should().Be("null");
    }

    public sealed class JsonDocumentFields
    {
        public string Title { get; set; } = "";
        public string? Missing { get; set; }
        public string? ExplicitNull { get; set; }
        public string Literal { get; set; } = "";
    }

    private sealed class SearchFixture(
        GlideClient client, bool json, bool includeAmounts, bool sortableSequence, ValkeyVectorOptions vectorOptions)
        : IAsyncDisposable
    {
        private readonly string _scope = $"nextorm-live-{Guid.NewGuid():N}";
        private string Index => $"{_scope}-index";
        private string Prefix => $"{_scope}:";
        private string TitlePath => json ? "$.details.caption" : "caption";
        private string SequencePath => json ? "$.details.sequence" : "sequence";
        private string AmountPath => json ? "$.amount" : "amount";
        private string VectorPath => json ? "$.embedding" : "embedding";
        private bool _indexCreated;

        public ValkeyDataContext Context { get; } = new(client, ownsClient: false);

        internal GlideClient Client => client;

        internal void ConfigureSortedDocument(ValkeyDataContext context) =>
            context.From<SortedDocument>(config =>
            {
                config.HasValkeyIndex(Index, ValkeyStorageKind.Hash, ValkeyKeyMode.StoredField);
                config.Property(doc => doc.Key).Key().HasValkeyField("title_idx", TitlePath, ValkeyFieldKind.Text);
                config.Property(doc => doc.Sequence).HasValkeyField("sequence_idx", SequencePath,
                    ValkeyFieldKind.Numeric, sortable: true);
            });

        internal static async Task<SearchFixture> Create(
            bool json, CancellationToken token, bool includeAmounts = false, bool sortableSequence = false,
            ValkeyVectorOptions? vectorOptions = null)
        {
            var client = await Connect(token);
            var fixture = new SearchFixture(client, json, includeAmounts, sortableSequence,
                vectorOptions ?? new(2, "L2", "FLAT", "FLOAT32"));
            try
            {
                await fixture.Seed(token);
                return fixture;
            }
            catch
            {
                await fixture.DisposeAsync();
                throw;
            }
        }

        private static async Task<GlideClient> Connect(CancellationToken token)
        {
            var value = Environment.GetEnvironmentVariable("NEXTORM_VALKEY_CONNECTION");
            if (string.IsNullOrWhiteSpace(value))
                value = Environment.GetEnvironmentVariable("VALKEY_URL");
            if (string.IsNullOrWhiteSpace(value))
                throw new InvalidOperationException("Set NEXTORM_VALKEY_CONNECTION or VALKEY_URL to run the Valkey live tests.");

            var address = value.Contains("://", StringComparison.Ordinal) ? value : $"valkey://{value}";
            if (!Uri.TryCreate(address, UriKind.Absolute, out var uri)
                || uri.Scheme is not ("valkey" or "valkeys" or "redis" or "rediss")
                || string.IsNullOrEmpty(uri.Host) || uri.Port == 0
                || uri.AbsolutePath is not ("" or "/" or "/0")
                || uri.Query.Length != 0 || uri.Fragment.Length != 0)
                throw new InvalidOperationException("The Valkey endpoint must be a host:port or a Valkey/Redis URL for database 0.");

            try
            {
                token.ThrowIfCancellationRequested();
                var builder = new StandaloneClientConfigurationBuilder()
                    .WithAddress(uri.IdnHost, uri.Port < 0 ? (ushort)6379 : checked((ushort)uri.Port))
                    .WithTls(uri.Scheme is "valkeys" or "rediss")
                    .WithProtocolVersion(ConnectionConfiguration.Protocol.RESP2)
                    .WithRequestTimeout(TimeSpan.FromSeconds(5));
                if (uri.UserInfo.Length != 0)
                {
                    if (uri.Scheme is not ("valkeys" or "rediss"))
                        throw new InvalidOperationException("Authenticated Valkey test endpoints require TLS.");
                    var credentials = uri.UserInfo.Split(':', 2);
                    var password = Uri.UnescapeDataString(credentials[^1]);
                    var username = credentials.Length == 2 ? Uri.UnescapeDataString(credentials[0]) : "";
                    builder.WithCredentials(username.Length == 0
                        ? new ServerCredentials(password)
                        : new ServerCredentials(password, username));
                }

                return await GlideClient.CreateClient(builder.Build());
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                // GLIDE connection errors can include the supplied connection details.
                throw new InvalidOperationException($"Could not connect to the configured Valkey service ({error.GetType().Name}).");
            }
        }

        private async Task Seed(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var indexArgs = new List<GlideString>([
                "FT.CREATE", Index, "ON", json ? "JSON" : "HASH", "PREFIX", "1", Prefix, "SCHEMA",
                TitlePath, "AS", "title_idx", "TEXT",
                SequencePath, "AS", "sequence_idx", "NUMERIC"
            ]);
            if (sortableSequence)
                indexArgs.Add("SORTABLE");
            indexArgs.AddRange([
                VectorPath, "AS", "vector_idx", "VECTOR", vectorOptions.Algorithm, "6",
                "TYPE", vectorOptions.ElementType, "DIM", vectorOptions.Dimension.ToString(CultureInfo.InvariantCulture),
                "DISTANCE_METRIC", vectorOptions.Metric
            ]);
            if (json)
                indexArgs.AddRange([
                    "$.missing", "AS", "missing_idx", "TEXT",
                    "$.explicit", "AS", "explicit_idx", "TEXT",
                    "$.literal", "AS", "literal_idx", "TEXT"
                ]);
            if (includeAmounts)
                indexArgs.AddRange([AmountPath, "AS", "amount_idx", "NUMERIC"]);
            await client.CustomCommand(indexArgs);
            _indexCreated = true;

            Context.From<Document>(config =>
            {
                config.HasValkeyIndex(Index, json ? ValkeyStorageKind.Json : ValkeyStorageKind.Hash);
                config.Property(doc => doc.Title).HasValkeyField("title_idx", TitlePath, ValkeyFieldKind.Text);
                config.Property(doc => doc.Sequence).HasValkeyField("sequence_idx", SequencePath,
                    ValkeyFieldKind.Numeric, sortable: sortableSequence);
                config.Property(doc => doc.Embedding).HasValkeyField("vector_idx", VectorPath, ValkeyFieldKind.Vector,
                    loadable: false, vector: vectorOptions with { StoredPayload = false });
            });
            if (json)
                Context.From<JsonDocumentFields>(config =>
                {
                    config.HasValkeyIndex(Index, ValkeyStorageKind.Json);
                    config.Property(doc => doc.Title).HasValkeyField("title_idx", TitlePath, ValkeyFieldKind.Text);
                    config.Property(doc => doc.Missing!).HasValkeyField("missing_idx", "$.missing", ValkeyFieldKind.Text,
                        nullSemantics: ValkeyNullSemantics.JsonMissing);
                    config.Property(doc => doc.ExplicitNull!).HasValkeyField("explicit_idx", "$.explicit", ValkeyFieldKind.Text,
                        nullSemantics: ValkeyNullSemantics.JsonNull);
                    config.Property(doc => doc.Literal).HasValkeyField("literal_idx", "$.literal", ValkeyFieldKind.Text);
                });

            if (includeAmounts)
                Context.From<NumericDocument>(config =>
                {
                    config.HasValkeyIndex(Index, json ? ValkeyStorageKind.Json : ValkeyStorageKind.Hash);
                    config.Property(doc => doc.Title).HasValkeyField("title_idx", TitlePath, ValkeyFieldKind.Text);
                    config.Property(doc => doc.Amount).HasValkeyField("amount_idx", AmountPath, ValkeyFieldKind.Numeric);
                });
            if (sortableSequence)
                Context.From<SortedDocument>(config =>
                {
                    config.HasValkeyIndex(Index, ValkeyStorageKind.Hash, ValkeyKeyMode.StoredField);
                    config.Property(doc => doc.Key).Key().HasValkeyField("title_idx", TitlePath, ValkeyFieldKind.Text);
                    config.Property(doc => doc.Sequence).HasValkeyField("sequence_idx", SequencePath,
                        ValkeyFieldKind.Numeric, sortable: true);
                });

            await Write("quasar", sortableSequence ? 30 : 9_007_199_254_740_991L, 0, token);
            await Write("nebula", sortableSequence ? 10 : 9_007_199_254_740_992L, 1, token);
            await Write("pulsar", sortableSequence ? 20 : 9_007_199_254_740_993L, 3, token);
            if (includeAmounts)
            {
                // The first two distinct decimal literals collapse to the same indexed double.
                await WriteAmount("quasar", "0.1", token);
                await WriteAmount("nebula", "0.1000000000000000001", token);
                await WriteAmount("pulsar", "0.5", token);
            }

            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            deadline.CancelAfter(TimeSpan.FromSeconds(10));
            try
            {
                while (true)
                {
                    var reply = await client.CustomCommand(["FT.SEARCH", Index, "*", "NOCONTENT", "LIMIT", "0", "3"])
                        .WaitAsync(deadline.Token);
                    if (HasExpectedDocuments(reply, Prefix))
                        return;
                    await Task.Delay(TimeSpan.FromMilliseconds(100), deadline.Token);
                }
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested)
            {
                throw new TimeoutException("The Valkey Search fixture did not index all three documents within ten seconds.");
            }
        }

        // GLIDE exposes the key-only FT.SEARCH payload as a map, even over RESP2.
        private static bool HasExpectedDocuments(object? reply, string prefix) =>
            reply is object?[] and [3L, IDictionary<GlideString, object?> { Count: 3 } documents]
            && documents.ContainsKey(new GlideString(prefix + "quasar"))
            && documents.ContainsKey(new GlideString(prefix + "nebula"))
            && documents.ContainsKey(new GlideString(prefix + "pulsar"));

        private async Task Write(string title, long sequence, float x, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (json)
            {
                var document = JsonSerializer.Serialize(new
                {
                    details = new { caption = title, sequence }, embedding = new[] { x, 0f },
                    @explicit = (string?)null, literal = "null"
                });
                await client.CustomCommand(["JSON.SET", Prefix + title, "$", document]);
            }
            else
            {
                var vector = new byte[8];
                BinaryPrimitives.WriteSingleLittleEndian(vector, x);
                await client.CustomCommand([
                    "HSET", Prefix + title, TitlePath, title,
                    SequencePath, sequence.ToString(CultureInfo.InvariantCulture), VectorPath, new GlideString(vector)
                ]);
            }
        }

        private Task<object?> WriteAmount(string title, string amount, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return json
                ? client.CustomCommand(["JSON.SET", Prefix + title, AmountPath, amount])
                : client.CustomCommand(["HSET", Prefix + title, AmountPath, amount]);
        }

        internal void RegisterStoredVector() => Context.From<DocumentWithStoredVector>(config =>
        {
            config.HasValkeyIndex(Index, json ? ValkeyStorageKind.Json : ValkeyStorageKind.Hash);
            config.Property(doc => doc.Title).HasValkeyField("title_idx", TitlePath, ValkeyFieldKind.Text);
            config.Property(doc => doc.Embedding).HasValkeyField("vector_idx", VectorPath, ValkeyFieldKind.Vector,
                vector: new ValkeyVectorOptions(2, "L2", "FLAT", "FLOAT32", StoredPayload: true));
        });

        internal void RegisterSharedVector() => Context.From<SharedVectorDocument>(config =>
        {
            config.HasValkeyIndex(Index, json ? ValkeyStorageKind.Json : ValkeyStorageKind.Hash);
            config.Property(doc => doc.Title).HasValkeyField("title_idx", TitlePath, ValkeyFieldKind.Text);
            config.Property(doc => doc.Sequence).HasValkeyField("sequence_idx", SequencePath, ValkeyFieldKind.Numeric);
            config.Property(doc => doc.Embedding).HasValkeyField("vector_idx", VectorPath, ValkeyFieldKind.Vector,
                loadable: vectorOptions.StoredPayload, vector: vectorOptions);
        });

        internal async Task<double> ReadNativeScore(CancellationToken token)
        {
            var reply = await client.CustomCommand([
                "FT.SEARCH", Index, "@title_idx:quasar", "WITHSCORES", "RETURN", "3",
                TitlePath, "AS", "title_idx", "LIMIT", "0", "3"
            ]).WaitAsync(token);

            return ReadNativeScoreReply(reply, Prefix + "quasar");
        }

        internal static double ReadNativeScoreReply(object? reply, string expectedKey)
        {
            if (reply is not object?[] values
                || values is not [1L, Dictionary<GlideString, object?> { Count: 1 } documents]
                || !documents.TryGetValue(new GlideString(expectedKey), out var document)
                || document is not object?[] pair
                || pair is not [GlideString text, Dictionary<GlideString, object?> { Count: 1 } fields]
                || !fields.TryGetValue(new GlideString("title_idx"), out var value)
                || value is not GlideString title || title.GetString() != "quasar"
                || !double.TryParse(text.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var score)
                || !double.IsFinite(score))
                throw new InvalidDataException("Expected one identified fixture document with a finite native FT.SEARCH score.");

            return score;
        }

        public async ValueTask DisposeAsync()
        {
            using (client)
            using (Context)
            {
                if (!_indexCreated)
                    return;
                try
                {
                    await client.CustomCommand(["FT.DROPINDEX", Index]);
                }
                finally
                {
                    await client.CustomCommand(["DEL", Prefix + "quasar", Prefix + "nebula", Prefix + "pulsar"]);
                }
            }
        }
    }
}
