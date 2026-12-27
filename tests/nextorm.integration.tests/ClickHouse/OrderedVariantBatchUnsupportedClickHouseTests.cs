using FluentAssertions;
using NextORM.ClickHouse;
using NextORM.Core;
using Xunit;

namespace NextORM.Integration.Tests;

/// <summary>
/// The scoped-batch surface on a provider without support (ClickHouse): the unified entry
/// refuses immediately, before any fragment is built or any connection is opened.
/// </summary>
[Collection("ClickHouse")]
public sealed class OrderedVariantBatchUnsupportedClickHouseTests
{
    [Fact]
    public void AcrossBuckets_RefusesOnUnsupportedProvider()
    {
        using var context = new ClickHouseDataContext(ClickHouseContainer.ConnectionString, new DataContextBuilder());

        var act = () => context.CreateBatchBuilder()
            .AddQuery(context.FromSql("select 1 as id").Select(row => row["id"].AsInt))
            .AcrossBuckets([new("3")])
            .Execute();

        FluentActions.Invoking(act).Should().Throw<NotSupportedException>()
            .WithMessage("*does not support ordered variant batches*");
    }
}
