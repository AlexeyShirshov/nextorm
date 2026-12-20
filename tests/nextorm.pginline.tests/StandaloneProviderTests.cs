using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using NextORM.Core;
using NextORM.Postgres;
using Xunit;

namespace NextORM.PgInline.Tests;

public sealed class StandaloneProviderTests
{
    [Fact]
    public void StandaloneProvider_ShouldRunParameterizedQueryAndMutationInTheConsumerProcess()
    {
        var dataDirectory = Directory.CreateTempSubdirectory("nextorm-pginline-");
        try
        {
            using var executor = new PgInlinePostgresExecutor(dataDirectory.FullName);
            using var context = new PostgresSqlDataContext(new DataContextBuilder());
            executor.Scalar<int>("select pg_backend_pid()").Should().Be(Environment.ProcessId);
            executor.Execute("create table standalone_items (id integer primary key, name text not null)");

            var expected = new Item { Id = 10, Name = "standalone" };
            var insert = context.CreateInsertBuilder<Item>().Values(expected).Returning();
            executor.ExecuteInsertReturning(insert).Should().ContainSingle().Which.Should().BeEquivalentTo(expected);

            var id = expected.Id;
            var query = context.From<Item>().Where(x => x.Id == id);
            executor.ToList<Item>(context, query).Should().ContainSingle().Which.Should().BeEquivalentTo(expected);
            id++;
            executor.ToList<Item>(context, query).Should().BeEmpty();
        }
        finally
        {
            dataDirectory.Delete(recursive: true);
        }
    }

    [SqlTable("standalone_items")]
    private sealed class Item
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("name")]
        public string Name { get; set; } = string.Empty;
    }
}
