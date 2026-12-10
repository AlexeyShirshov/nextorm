using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Npgsql;

namespace NextORM.Integration.Tests;

[Collection("Postgres")]
public sealed class PostgresDeleteRowImagesLiveTests
{
    [Fact]
    public void Delete_OnPg18_ReturnsOldAndNullNewAndPreservesOrdinaryReturning()
    {
        Assert.SkipUnless(PostgresContainer.IsExternallyConfigured, "Requires an external PostgreSQL 18 endpoint.");
        using var connection = new NpgsqlConnection(PostgresContainer.ConnectionString);
        connection.Open();
        Assert.SkipUnless(connection.PostgreSqlVersion.Major >= 18, "Requires PostgreSQL 18 or later.");
        using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TEMP TABLE pg18_delete_images (id integer primary key, amount integer NOT NULL);
            INSERT INTO pg18_delete_images VALUES (1, 10), (2, 20), (3, 99);
            """;
        command.ExecuteNonQuery();
        using var context = new PostgresDataContext(connection, new DataContextBuilder());

        using (var result = context.ExecuteRaw(
            "DELETE FROM pg_temp.pg18_delete_images WHERE id = @id RETURNING old.amount AS before_amount, new.amount AS after_amount",
            new ProcedureParameter("id", 1)))
        {
            var row = result.Read<DeleteImages>().Should().ContainSingle().Which;
            row.BeforeAmount.Should().Be(10);
            row.AfterAmount.Should().BeNull();
        }

        var ordinary = context.CreateDeleteBuilder<DeleteRow>()
            .Where(row => row.Id == 2)
            .Returning(row => new { row.Amount }).Single();
        ordinary.Amount.Should().Be(20);
        command.CommandText = "SELECT id FROM pg_temp.pg18_delete_images";
        using var remaining = command.ExecuteReader();
        remaining.Read().Should().BeTrue();
        remaining.GetInt32(0).Should().Be(3);
        remaining.Read().Should().BeFalse();
    }

    public sealed class DeleteImages
    {
        [Column("before_amount")]
        public int BeforeAmount { get; set; }

        [Column("after_amount")]
        public int? AfterAmount { get; set; }
    }

    [SqlTable("pg18_delete_images")]
    public sealed class DeleteRow
    {
        [Column("id")]
        public int Id { get; set; }

        [Column("amount")]
        public int Amount { get; set; }
    }
}
