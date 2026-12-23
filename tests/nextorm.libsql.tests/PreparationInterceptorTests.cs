using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using Xunit;

namespace NextORM.LibSql.Tests;

/// <summary>
/// DOB-004-LIBSQL (unit lane): preparing a query on the libSQL context reports preparation
/// observations without opening the placeholder endpoint connection.
/// </summary>
public sealed class PreparationInterceptorTests
{
    [Fact]
    public void PreparationInterceptor_ObservesTheLibSqlQueryPreparation()
    {
        var receiver = new TimedPreparationReceiver();
        using var context = (LibSqlDataContext)new DataContextBuilder()
            .UseLibSql("Data Source=http://localhost:1")
            .AddPreparationInterceptor(new FaultingPreparationReceiver())
            .AddPreparationInterceptor(receiver)
            .CreateDataContext();

        context.PurgeQueryCache();
        var query = context.From<SimpleRow>().Select(x => x.Id);
        _ = context.GetPreparedQueryCommand(query, false, true, CancellationToken.None);

        var results = receiver.Observations.Where(x => x.Event == QueryPreparationEvents.Result);
        results.Should().ContainSingle().Which.Outcome.Should().Be(QueryPreparationOutcome.Miss);
        receiver.Observations[^1].Elapsed.Should().NotBeNull();
        receiver.Observations.Count(x => x.Event == QueryPreparationEvents.CacheProbe).Should().BeGreaterThan(1);
        receiver.Observations.Should().Contain(x => x.Event == QueryPreparationEvents.Publication);
        receiver.Observations.Where(x => x.Event != QueryPreparationEvents.Result)
            .Should().OnlyContain(x => x.Elapsed == null);
    }

    [SqlTable("simple_entity")]
    private sealed class SimpleRow
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }
    }

    private sealed class TimedPreparationReceiver : IQueryPreparationInterceptor
    {
        public QueryPreparationEvents TimedEvents => QueryPreparationEvents.Result;
        internal List<QueryPreparationObservation> Observations { get; } = [];
        public void OnPreparation(in QueryPreparationObservation observation) => Observations.Add(observation);
    }

    private sealed class FaultingPreparationReceiver : IQueryPreparationInterceptor
    {
        public void OnPreparation(in QueryPreparationObservation observation)
            => throw new InvalidOperationException("Preparation receiver failed.");
    }
}
