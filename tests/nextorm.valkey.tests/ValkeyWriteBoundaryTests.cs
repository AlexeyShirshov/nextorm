using FluentAssertions;
using NextORM.Core;
using Xunit;

namespace NextORM.Valkey.Tests;

public sealed class ValkeyWriteBoundaryTests
{
    [Fact]
    public void DeleteRejectsBeforeTransport()
    {
        var transport = new ObservedTransport();
        using var context = new ValkeyDataContext(transport);
        var delete = context.CreateDeleteBuilder<Document>().Where(row => row.Id == 1);

        var run = () => delete.Delete();

        run.Should().Throw<NotSupportedException>()
            .WithMessage("ValkeyDataContext does not support data modification.*");
        transport.Calls.Should().BeEmpty();
    }

    [Fact]
    public void DeleteReturningRejectsBeforeTransport()
    {
        var transport = new ObservedTransport();
        using var context = new ValkeyDataContext(transport);
        var delete = context.CreateDeleteBuilder<Document>().Where(row => row.Id == 1).Returning(row => row.Id);

        var run = () => delete.ToList();

        run.Should().Throw<NotSupportedException>()
            .WithMessage("ValkeyDataContext does not support returning removed rows.*");
        transport.Calls.Should().BeEmpty();
    }

    [Fact]
    public void DeleteOutputIntoRejectsBeforeTransport()
    {
        var transport = new ObservedTransport();
        using var context = new ValkeyDataContext(transport);
        var delete = context.CreateDeleteBuilder<Document>().Where(row => row.Id == 1)
            .Returning(row => row.Id).OutputInto("archive");

        var run = () => delete.Execute();

        run.Should().Throw<NotSupportedException>()
            .WithMessage("ValkeyDataContext does not support data modification.*for OUTPUT ... INTO.");
        transport.Calls.Should().BeEmpty();
    }

    [Fact]
    public void BulkInsertRejectsBeforeTransport()
    {
        var transport = new ObservedTransport();
        using var context = new ValkeyDataContext(transport);
        var bulk = context.CreateBulkInsertBuilder<Document>().Values(new[] { new Document { Id = 1 } });

        var run = () => bulk.BulkInsert();

        run.Should().Throw<NotSupportedException>()
            .WithMessage("ValkeyDataContext does not support data modification.*");
        transport.Calls.Should().BeEmpty();
    }

    [Fact]
    public void NativeBulkInsertRejectsBeforeTransport()
    {
        var transport = new ObservedTransport();
        using var context = new ValkeyDataContext(transport);
        var bulk = context.CreateBulkInsertBuilder<Document>(new BulkInsertOptions { Mode = BulkInsertMode.Native })
            .Values(new[] { new Document { Id = 1 } });

        var run = () => bulk.BulkInsert();

        run.Should().Throw<NotSupportedException>()
            .WithMessage("Bulk insert Mode.Native was requested,*has no native bulk path.*");
        transport.Calls.Should().BeEmpty();
    }

    [Fact]
    public void BatchRejectsBeforeTransport()
    {
        var transport = new ObservedTransport();
        using var context = new ValkeyDataContext(transport);

        var run = () => context.CreateBatchBuilder();

        run.Should().Throw<NotSupportedException>()
            .WithMessage("ValkeyDataContext does not support batches.*");
        transport.Calls.Should().BeEmpty();
    }

    public sealed class Document
    {
        public int Id { get; set; }
    }

    private sealed class ObservedTransport : IValkeyTransport
    {
        internal List<string> Calls { get; } = [];

        public ValueTask<ValkeyIndexSchema> Schema(string index, CancellationToken cancellationToken) =>
            Record<ValkeyIndexSchema>(nameof(Schema));

        public ValueTask<SearchPage> Search(SearchRequest request, CancellationToken cancellationToken) =>
            Record<SearchPage>(nameof(Search));

        public ValueTask<IReadOnlyList<IReadOnlyDictionary<string, object?>>> Aggregate(
            string index, string query, IReadOnlyList<string> stages, int offset, int count, CancellationToken cancellationToken) =>
            Record<IReadOnlyList<IReadOnlyDictionary<string, object?>>>(nameof(Aggregate));

        private ValueTask<T> Record<T>(string call)
        {
            Calls.Add(call);
            return ValueTask.FromException<T>(new InvalidOperationException($"Unexpected transport call: {call}."));
        }
    }
}
