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
            using var context = (PgInlineDataContext)new DataContextBuilder()
                .UsePgInline(dataDirectory.FullName)
                .CreateDataContext();
            context.Engine.Scalar<int>("select pg_backend_pid()").Should().Be(Environment.ProcessId);
            context.Engine.Execute("create table standalone_items (id integer primary key, name text not null)");

            var expected = new Item { Id = 10, Name = "standalone" };
            context.CreateInsertBuilder<Item>().Values(expected).Returning().ToList()
                .Should().ContainSingle().Which.Should().BeEquivalentTo(expected);

            var id = expected.Id;
            var query = context.From<Item>().Where(x => x.Id == id);
            query.ToList().Should().ContainSingle().Which.Should().BeEquivalentTo(expected);
            id++;
            query.ToList().Should().BeEmpty();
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
