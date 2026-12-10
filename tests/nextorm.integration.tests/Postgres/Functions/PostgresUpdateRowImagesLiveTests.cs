using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Npgsql;

namespace NextORM.Integration.Tests;

[Collection("Postgres")]
public sealed class PostgresUpdateRowImagesLiveTests
{
    [Fact]
    public void Update_OnPg18_ReturnsBothImagesAndPreservesOrdinaryReturning()
    {
        Assert.SkipUnless(PostgresContainer.IsExternallyConfigured, "Requires an external PostgreSQL 18 endpoint.");
        using var connection = new NpgsqlConnection(PostgresContainer.ConnectionString);
        connection.Open();
        Assert.SkipUnless(connection.PostgreSqlVersion.Major >= 18, "Requires PostgreSQL 18 or later.");
        using var command = connection.CreateCommand();
        command.CommandText = "CREATE TEMP TABLE pg18_update_images (id integer primary key, amount integer NOT NULL); INSERT INTO pg18_update_images VALUES (1, 10), (2, 99);";
        command.ExecuteNonQuery();
        using var context = new PostgresDataContext(connection, new DataContextBuilder());

        using (var result = context.ExecuteRaw(
            "UPDATE pg_temp.pg18_update_images SET amount = @amount WHERE id = @id RETURNING old.amount AS before_amount, new.amount AS after_amount",
            new ProcedureParameter("amount", 15), new ProcedureParameter("id", 1)))
        {
            var row = result.Read<UpdateImages>().Should().ContainSingle().Which;
            row.BeforeAmount.Should().Be(10);
            row.AfterAmount.Should().Be(15);
        }

        var ordinary = context.CreateUpdateBuilder<UpdateRow>()
            .Set(row => row.Amount, 20).Where(row => row.Id == 1)
            .Returning(row => new { row.Amount }).Single();
        ordinary.Amount.Should().Be(20);
        command.CommandText = "SELECT amount FROM pg_temp.pg18_update_images WHERE id = 2";
        command.ExecuteScalar().Should().Be(99);
    }

    public sealed class UpdateImages
    {
        [Column("before_amount")]
        public int BeforeAmount { get; set; }

        [Column("after_amount")]
        public int AfterAmount { get; set; }
    }

    [SqlTable("pg18_update_images")]
    public sealed class UpdateRow
    {
        [Column("id")]
        public int Id { get; set; }

        [Column("amount")]
        public int Amount { get; set; }
    }
}
