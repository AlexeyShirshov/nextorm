using FluentAssertions;
using NextORM.ClickHouse;
using NextORM.Core;
using Xunit;

namespace NextORM.Integration.Tests;

/// <summary>
/// The ordered variant-batch surface on a provider without support (ClickHouse): the entry
/// point refuses immediately, before any fragment is built or any connection is opened.
/// </summary>
[Collection("ClickHouse")]
public sealed class OrderedVariantBatchUnsupportedClickHouseTests
{
    [Fact]
    public void ExecuteVariantBatch_RefusesOnUnsupportedProvider()
    {
        using var context = new ClickHouseDataContext(ClickHouseContainer.ConnectionString, new DataContextBuilder());

        var act = () => context.ExecuteVariantBatch([new("3")], _ => { });

        FluentActions.Invoking(act).Should().Throw<NotSupportedException>()
            .WithMessage("*does not support ordered variant batches*");
    }
}
