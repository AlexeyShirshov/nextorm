using System.Collections.Concurrent;
using System.ComponentModel.DataAnnotations;
using FluentAssertions;
using MongoDB.Bson;
using MongoDB.Driver;
using MongoDB.Driver.Core.Events;
using NextORM.Core;
using Xunit;

namespace NextORM.MongoDB.Tests;

public sealed class MongoCrudTests
{
    private static MongoClient Client(string connection, ConcurrentQueue<(string CommandName, BsonDocument Command)> commands)
    {
        var settings = MongoClientSettings.FromConnectionString(connection);
        settings.ServerSelectionTimeout = TimeSpan.FromSeconds(3);
        settings.ClusterConfigurator = cluster => cluster.Subscribe<CommandStartedEvent>(e => commands.Enqueue((e.CommandName, BsonDocument.Parse(e.Command.ToJson()))));
        return new MongoClient(settings);
    }

    [Fact]
    public void Unsupported_operations_send_no_data_commands()
    {
        var commands = new ConcurrentQueue<(string CommandName, BsonDocument Command)>();
        using var client = Client(Environment.GetEnvironmentVariable("NEXTORM_MONGODB_TEST_URI") ?? "mongodb://127.0.0.1:1", commands);
        using var context = new DataContextBuilder().UseMongoDB(client.GetDatabase("unused")).CreateDataContext();

        FluentActions.Invoking(() => context.From<Item>().Where(x => x.Name.StartsWith("a")).ToList())
            .Should().Throw<NotSupportedException>().WithMessage("This query shape is not supported*");
        FluentActions.Invoking(() => context.From<FilteredItem>(m => m.HasQueryFilter(x => x.Visible)).ToList())
            .Should().Throw<NotSupportedException>().WithMessage("*without SQL-specific mappings or query filters*");
        FluentActions.Invoking(() => context.CreateDeleteBuilder<Item>().Delete())
            .Should().Throw<InvalidOperationException>().WithMessage("A delete requires Where*All*to delete every row.");
        FluentActions.Invoking(() => context.CreateUpdateBuilder<Item>().Set(x => x.Code, "new").Update())
            .Should().Throw<NotSupportedException>().WithMessage("This mutation shape is not supported*");
        FluentActions.Invoking(() => context.CreateDeleteBuilder<FilteredItem>().All().Delete())
            .Should().Throw<NotSupportedException>().WithMessage("*without SQL-specific mappings or query filters*");
        commands.Should().BeEmpty();
    }

    [Fact]
    public async Task Native_commands_preserve_unmapped_fields_and_crud_counts()
    {
        var token = TestContext.Current.CancellationToken;
        var connection = Environment.GetEnvironmentVariable("NEXTORM_MONGODB_TEST_URI");
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connection), "Set NEXTORM_MONGODB_TEST_URI to run MongoDB tests.");
        var commands = new ConcurrentQueue<(string CommandName, BsonDocument Command)>();
        using var client = Client(connection!, commands);
        var database = client.GetDatabase($"nextorm_test_{Guid.NewGuid():N}");
        await using var context = new DataContextBuilder().UseMongoDB(database).CreateDataContext();
        var collection = database.GetCollection<BsonDocument>(nameof(Item));

        try
        {
            context.CreateInsertBuilder<Item>().Value(x => x.Code, "a").Value(x => x.Name, "A").Value(x => x.Rank, 1).Insert().Should().Be(1);
            (await context.CreateInsertBuilder<Item>().Value(x => x.Code, "b").Value(x => x.Name, "B").Value(x => x.Rank, 2).InsertAsync(token)).Should().Be(1);
            (await context.CreateInsertBuilder<Item>().Value(x => x.Code, "c").Value(x => x.Name, "C").Value(x => x.Rank, 3).InsertAsync(token)).Should().Be(1);
            var key = "a";
            context.From<Item>().Where(x => x.Code == key).First().Code.Should().Be("a");
            var find = commands.Last(command => command.CommandName == "find").Command;
            find["filter"].AsBsonDocument["_id"].AsBsonDocument["$eq"].AsString.Should().Be("a");

            var projected = await context.From<Item>().Where(x => x.Rank >= 1).OrderByDescending(x => x.Rank)
                .Offset(1).Limit(1).Select(x => new { x.Name }).ToListAsync(token);
            projected.Select(x => x.Name).Should().Equal("B");
            find = commands.Last(command => command.CommandName == "find").Command;
            find["filter"].AsBsonDocument["Rank"].AsBsonDocument["$gte"].AsInt32.Should().Be(1);
            find["sort"].AsBsonDocument["Rank"].AsInt32.Should().Be(-1);
            find["skip"].AsInt32.Should().Be(1);
            find["limit"].AsInt32.Should().Be(1);
            find["projection"].AsBsonDocument.ToJson().Should().Be(new BsonDocument { { "Name", 1 }, { "_id", 0 } }.ToJson());

            context.From<Item>().Where(x => x.Code == key).Select(x => x.Name).Single().Should().Be("A");

            await collection.UpdateOneAsync(new BsonDocument("_id", "a"), new BsonDocument("$set", new BsonDocument("extra", 42)), cancellationToken: token);
            context.Update(new Item { Code = "a", Name = "changed", Rank = 1 }).Should().Be(1);
            (await context.CreateUpdateBuilder<Item>().Set(x => x.Name, "same").Where(x => x.Rank >= 2).UpdateAsync(token)).Should().Be(2);
            (await context.CreateUpdateBuilder<Item>().Set(x => x.Name, "same").Where(x => x.Rank >= 2).UpdateAsync(token)).Should().Be(2);
            context.CreateUpdateBuilder<Item>().Set(x => x.Name, "none").Where(x => x.Rank < 0).Update().Should().Be(0);
            var raw = await collection.Find(new BsonDocument("_id", "a")).SingleAsync(token);
            raw["extra"].AsInt32.Should().Be(42);
            raw["Name"].AsString.Should().Be("changed");
            raw.Contains("Code").Should().BeFalse();
            var update = commands.Last(command => command.CommandName == "update").Command["updates"][0];
            update["u"].AsBsonDocument.Names.Should().Equal("$set");

            context.Delete(new Item { Code = "a" }).Should().Be(1);
            (await context.CreateDeleteBuilder<Item>().Where(x => x.Rank >= 2).DeleteAsync(token)).Should().Be(2);
            context.CreateDeleteBuilder<Item>().All().Delete().Should().Be(0);
            context.Delete(new Item { Code = "a" }).Should().Be(0);
            context.Update(new Item { Code = "a", Name = "missing" }).Should().Be(0);

            var number = new NumericItem { Code = 8675309 };
            context.CreateInsertBuilder<NumericItem>().Value(x => x.Code, number.Code).Insert().Should().Be(1);
            var numericCollection = database.GetCollection<BsonDocument>(nameof(NumericItem));
            var rawNumber = await numericCollection.Find(new BsonDocument()).SingleAsync(token);
            rawNumber["_id"].AsInt64.Should().Be(number.Code);
            (await context.From<NumericItem>().SingleAsync(token)).Code.Should().Be(number.Code);
            (await context.DeleteAsync(number, token)).Should().Be(1);
        }
        finally
        {
            await client.DropDatabaseAsync(database.DatabaseNamespace.DatabaseName, CancellationToken.None);
        }
    }

    public sealed class Item
    {
        [Key] public string Code { get; set; } = "";
        public string Name { get; set; } = "";
        public int Rank { get; set; }
    }

    public sealed class NumericItem
    {
        [Key] public long Code { get; set; }
    }

    public sealed class FilteredItem
    {
        [Key] public int Code { get; set; }
        public bool Visible { get; set; }
    }
}
