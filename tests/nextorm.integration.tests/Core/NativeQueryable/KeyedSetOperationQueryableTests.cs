using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.Sqlite;

namespace NextORM.Integration.Tests;

/// <summary>
/// Keyed set operations (#510) through <see cref="NextormQueryProvider"/> over a live SQLite
/// database: <c>Queryable.UnionBy</c>/<c>IntersectBy</c>/<c>ExceptBy</c> mapping, duplicate and
/// NULL key semantics, comparer-overload refusal, and composition with ordering/projection.
/// </summary>
public sealed class KeyedSetOperationQueryableTests
{
    [SqlTable("keyed_entity")]
    public interface IKeyedEntity
    {
        [Key]
        [Column("id")]
        int Id { get; set; }
        [Column("grp")]
        int? Grp { get; set; }
        [Column("name")]
        string? Name { get; set; }
    }

    private static (SqliteDataContext Context, string Path) CreateContext()
    {
        var path = Path.Combine(Path.GetTempPath(), $"nextorm-keyed-{Guid.NewGuid():N}.db");
        var connectionString = $"Data Source={path};Pooling=False";
        using (var connection = new SqliteConnection(connectionString))
        {
            connection.Open();
            using var setup = connection.CreateCommand();
            setup.CommandText = "create table keyed_entity (id integer primary key, grp integer null, name text);" +
                "insert into keyed_entity (id, grp, name) values" +
                "(1, null, 'a'), (2, 1, 'b'), (3, 1, 'c'), (4, 2, 'd'), (5, null, 'e');";
            setup.ExecuteNonQuery();
        }

        return (new SqliteDataContext(connectionString, new DataContextBuilder()), path);
    }

    [Fact]
    public void UnionBy_ShouldDeduplicateByKeyKeepingFirstOccurrence()
    {
        var (context, path) = CreateContext();
        try
        {
            using var ctx = context;
            var right = ctx.From<IKeyedEntity>().Where(it => it.Id > 3).AsQueryable();

            var rows = ctx.From<IKeyedEntity>().AsQueryable().UnionBy(right, it => it.Grp).ToList();

            rows.Select(it => it.Id).Should().BeEquivalentTo(new[] { 1, 2, 4 });
            rows.Single(it => it.Grp == 1).Name.Should().Be("b", "the first occurrence of key 1 wins");
            rows.Single(it => it.Grp is null).Id.Should().Be(1);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void IntersectBy_NullKey_ShouldMatchNullKeyOnce()
    {
        var (context, path) = CreateContext();
        try
        {
            using var ctx = context;
            var keys = ctx.From<IKeyedEntity>().Where(it => it.Id == 1).Select(it => it.Grp).AsQueryable();

            var rows = ctx.From<IKeyedEntity>().AsQueryable().IntersectBy(keys, it => it.Grp).ToList();

            rows.Should().ContainSingle().Which.Id.Should().Be(1);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ExceptBy_ShouldExcludePresentKeys()
    {
        var (context, path) = CreateContext();
        try
        {
            using var ctx = context;
            var keys = ctx.From<IKeyedEntity>().Where(it => it.Id == 2).Select(it => it.Grp).AsQueryable();

            var rows = ctx.From<IKeyedEntity>().AsQueryable().ExceptBy(keys, it => it.Grp).ToList();

            rows.Select(it => it.Id).Should().BeEquivalentTo(new[] { 1, 4 });
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void UnionBy_ComparerOverload_ShouldRefuseWithReason()
    {
        var (context, path) = CreateContext();
        try
        {
            using var ctx = context;
            var left = ctx.From<IKeyedEntity>().AsQueryable();
            var right = ctx.From<IKeyedEntity>().AsQueryable();

            var act = () => left.UnionBy(right, it => it.Grp, EqualityComparer<int?>.Default).ToList();

            act.Should().Throw<NotSupportedException>().WithMessage("*comparer*");
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void UnionBy_ThenOrderByAndSelect_ShouldCompose()
    {
        var (context, path) = CreateContext();
        try
        {
            using var ctx = context;
            var right = ctx.From<IKeyedEntity>().Where(it => it.Id > 3).AsQueryable();

            var names = ctx.From<IKeyedEntity>().AsQueryable()
                .UnionBy(right, it => it.Grp)
                .OrderBy(it => it.Id)
                .Select(it => it.Name!)
                .ToList();

            names.Should().Equal("a", "b", "d");
        }
        finally
        {
            File.Delete(path);
        }
    }
}
