using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Npgsql;

namespace NextORM.Integration.Tests;

[Collection("Postgres")]
public sealed class PostgresMergeRowImagesLiveTests
{
    [Fact]
    public void Merge_OnPg18_ReturnsActionSpecificImagesAndPreservesOrdinaryReturning()
    {
        Assert.SkipUnless(PostgresContainer.IsExternallyConfigured, "Requires an external PostgreSQL 18 endpoint.");
        using var connection = new NpgsqlConnection(PostgresContainer.ConnectionString);
        connection.Open();
        Assert.SkipUnless(connection.PostgreSqlVersion.Major >= 18, "Requires PostgreSQL 18 or later.");
        using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TEMP TABLE pg18_merge_images (id integer primary key, amount integer NOT NULL);
            INSERT INTO pg18_merge_images VALUES (1, 10), (3, 30), (4, 40), (5, 99);
            """;
        command.ExecuteNonQuery();
        using var context = new PostgresDataContext(connection, new DataContextBuilder());

        using (var result = context.ExecuteRaw(
            """
            MERGE INTO pg_temp.pg18_merge_images AS t
            USING (VALUES (1, @updated, false), (2, @inserted, false), (3, 0, true)) AS s(id, amount, remove_row)
            ON t.id = s.id
            WHEN MATCHED AND s.remove_row THEN DELETE
            WHEN MATCHED THEN UPDATE SET amount = s.amount
            WHEN NOT MATCHED THEN INSERT (id, amount) VALUES (s.id, s.amount)
            RETURNING s.id, old.amount AS before_amount, new.amount AS after_amount
            """, new ProcedureParameter("updated", 15), new ProcedureParameter("inserted", 20)))
        {
            result.Read<MergeImages>().OrderBy(row => row.Id)
                .Select(row => (row.Id, row.BeforeAmount, row.AfterAmount))
                .Should().Equal((1, (int?)10, (int?)15), (2, null, 20), (3, 30, null));
        }

        var ordinary = context.CreateMergeBuilder<MergeRow>()
            .Using(new MergeRow { Id = 4, Amount = 45 })
            .OnKeys().WhenMatched().ThenUpdate().WhenNotMatched().ThenInsert()
            .Returning(row => new { row.Amount }).Single();
        ordinary.Amount.Should().Be(45);

        command.CommandText = "SELECT id, amount FROM pg_temp.pg18_merge_images ORDER BY id";
        using var reader = command.ExecuteReader();
        var rows = new List<(int, int)>();
        while (reader.Read())
            rows.Add((reader.GetInt32(0), reader.GetInt32(1)));
        rows.Should().Equal((1, 15), (2, 20), (4, 45), (5, 99));
    }

    public sealed class MergeImages
    {
        [Column("id")]
        public int Id { get; set; }

        [Column("before_amount")]
        public int? BeforeAmount { get; set; } = -1;

        [Column("after_amount")]
        public int? AfterAmount { get; set; } = -1;
    }

    [SqlTable("pg18_merge_images")]
    public sealed class MergeRow
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("amount")]
        public int Amount { get; set; }
    }
}
