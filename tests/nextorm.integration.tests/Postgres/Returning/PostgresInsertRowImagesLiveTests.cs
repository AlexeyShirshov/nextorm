using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Npgsql;

namespace NextORM.Integration.Tests;

[Collection("Postgres")]
public sealed class PostgresInsertRowImagesLiveTests
{
    [Fact]
    public void Insert_OnPg18_ReturnsNullOldAndNewAndPreservesOrdinaryReturning()
    {
        Assert.SkipUnless(PostgresContainer.IsExternallyConfigured, "Requires an external PostgreSQL 18 endpoint.");
        using var connection = new NpgsqlConnection(PostgresContainer.ConnectionString);
        connection.Open();
        Assert.SkipUnless(connection.PostgreSqlVersion.Major >= 18, "Requires PostgreSQL 18 or later.");
        using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TEMP TABLE pg18_insert_images (id integer primary key, amount integer NOT NULL);
            INSERT INTO pg18_insert_images VALUES (3, 99);
            """;
        command.ExecuteNonQuery();
        using var context = new PostgresDataContext(connection, new DataContextBuilder());

        using (var result = context.ExecuteRaw(
            "INSERT INTO pg_temp.pg18_insert_images (id, amount) VALUES (@id, @amount) RETURNING old.amount AS before_amount, new.amount AS after_amount",
            new ProcedureParameter("id", 1), new ProcedureParameter("amount", 15)))
        {
            var row = result.Read<InsertImages>().Should().ContainSingle().Which;
            row.BeforeAmount.Should().BeNull("SQL NULL must replace the non-null initializer");
            row.AfterAmount.Should().Be(15);
        }

        var ordinary = context.CreateInsertBuilder<InsertRow>()
            .Value(row => row.Id, 2).Value(row => row.Amount, 20)
            .Returning(row => new { row.Amount }).Single();
        ordinary.Amount.Should().Be(20);
        command.CommandText = "SELECT amount FROM pg_temp.pg18_insert_images ORDER BY id";
        using var reader = command.ExecuteReader();
        var amounts = new List<int>();
        while (reader.Read())
            amounts.Add(reader.GetInt32(0));
        amounts.Should().Equal(15, 20, 99);
    }

    public sealed class InsertImages
    {
        [Column("before_amount")]
        public int? BeforeAmount { get; set; } = -1;

        [Column("after_amount")]
        public int AfterAmount { get; set; }
    }

    [SqlTable("pg18_insert_images")]
    public sealed class InsertRow
    {
        [Column("id")]
        public int Id { get; set; }

        [Column("amount")]
        public int Amount { get; set; }
    }
}
