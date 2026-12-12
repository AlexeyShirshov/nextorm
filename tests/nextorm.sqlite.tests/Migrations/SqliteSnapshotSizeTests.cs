using FluentAssertions;
using NextORM.Core;

namespace NextORM.Sqlite.Tests;

public sealed class SqliteSnapshotSizeTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Snapshot_size_limit_applies_before_parsing_either_history_format(bool multiTable)
    {
        const int limit = 1024 * 1024;
        var options = new DataContextBuilder();
        var snapshot = SqliteInitialMigration.Generate<SqliteAdditiveMigrationTests.Before>(options).Snapshot;
        if (multiTable)
            snapshot = "{\"Tables\":[" + snapshot + "]}";

        var atLimit = snapshot.PadRight(limit);
        var model = typeof(SqliteAdditiveMigrationTests.Before);
        SqliteAdditiveMigration.Generate(options, atLimit, model).Should().BeNull();
        FluentActions.Invoking(() => SqliteAdditiveMigration.Generate(options, atLimit + " ", model))
            .Should().Throw<ArgumentException>().WithParameterName("previousSnapshot")
            .WithMessage("*1,048,576 UTF-16 code units*");
        FluentActions.Invoking(() => SqliteAdditiveMigration.Generate(options, "!" + atLimit, model))
            .Should().Throw<ArgumentException>().WithParameterName("previousSnapshot")
            .WithMessage("*1,048,576 UTF-16 code units*");
    }
}
