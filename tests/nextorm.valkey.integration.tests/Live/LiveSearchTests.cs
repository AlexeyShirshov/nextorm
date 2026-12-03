using System.Buffers.Binary;
using System.Globalization;
using System.Text.Json;
using FluentAssertions;
using NextORM.Core;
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
    public async Task TextProjectionPreservesNativeSearchScore(bool json)
    {
        var token = TestContext.Current.CancellationToken;
        await using var fixture = await SearchFixture.Create(json, token);
        var nativeScore = await fixture.ReadNativeScore(token);

        var hits = await fixture.Context.From<Document>()
            .Where(doc => ValkeySearch.Term(doc.Title, "quasar"))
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

    private sealed class SearchFixture(GlideClient client, bool json) : IAsyncDisposable
    {
        private readonly string _scope = $"nextorm-live-{Guid.NewGuid():N}";
        private string Index => $"{_scope}-index";
        private string Prefix => $"{_scope}:";
        private string TitlePath => json ? "$.details.caption" : "caption";
        private string SequencePath => json ? "$.details.sequence" : "sequence";
        private string VectorPath => json ? "$.embedding" : "embedding";
        private bool _indexCreated;

        public ValkeyDataContext Context { get; } = new(client, ownsClient: false);

        internal static async Task<SearchFixture> Create(bool json, CancellationToken token)
        {
            var client = await Connect(token);
            var fixture = new SearchFixture(client, json);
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
                SequencePath, "AS", "sequence_idx", "NUMERIC",
                VectorPath, "AS", "vector_idx", "VECTOR", "FLAT", "6",
                "TYPE", "FLOAT32", "DIM", "2", "DISTANCE_METRIC", "L2"
            ]);
            if (json)
                indexArgs.AddRange([
                    "$.missing", "AS", "missing_idx", "TEXT",
                    "$.explicit", "AS", "explicit_idx", "TEXT",
                    "$.literal", "AS", "literal_idx", "TEXT"
                ]);
            await client.CustomCommand(indexArgs);
            _indexCreated = true;

            Context.RegisterMapping(new ValkeyEntityMapping<Document>(
                Index, json ? ValkeyStorageKind.Json : ValkeyStorageKind.Hash,
                [
                    new(nameof(Document.Title), "title_idx", TitlePath, ValkeyFieldKind.Text),
                    new(nameof(Document.Sequence), "sequence_idx", SequencePath, ValkeyFieldKind.Numeric),
                    new(nameof(Document.Embedding), "vector_idx", VectorPath, ValkeyFieldKind.Vector,
                        Loadable: false, Vector: new ValkeyVectorOptions(2, "L2", "FLAT", "FLOAT32"))
                ]));
            if (json)
                Context.RegisterMapping(new ValkeyEntityMapping<JsonDocumentFields>(
                    Index, ValkeyStorageKind.Json,
                    [
                        new(nameof(JsonDocumentFields.Title), "title_idx", TitlePath, ValkeyFieldKind.Text),
                        new(nameof(JsonDocumentFields.Missing), "missing_idx", "$.missing", ValkeyFieldKind.Text,
                            NullSemantics: ValkeyNullSemantics.JsonMissing),
                        new(nameof(JsonDocumentFields.ExplicitNull), "explicit_idx", "$.explicit", ValkeyFieldKind.Text,
                            NullSemantics: ValkeyNullSemantics.JsonNull),
                        new(nameof(JsonDocumentFields.Literal), "literal_idx", "$.literal", ValkeyFieldKind.Text)
                    ]));

            await Write("quasar", 9_007_199_254_740_991L, 0, token);
            await Write("nebula", 9_007_199_254_740_992L, 1, token);
            await Write("pulsar", 9_007_199_254_740_993L, 3, token);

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
