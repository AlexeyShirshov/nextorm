using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.Sqlite;
using Xunit;

namespace NextORM.Integration.Tests;

/// <summary>
/// Live SQLite coverage for <c>LoadWith</c> relations and nested-collection projections executed
/// through the native LINQ provider. Eager loads declared on the builder before <c>AsQueryable()</c>
/// must populate navigations (never silently empty), and shapes the provider cannot stitch must
/// refuse with <see cref="NotSupportedException"/> instead of returning empty collections.
/// </summary>
public sealed class LoadWithProviderTests
{
    [Fact]
    public void LoadWithSplit_ThroughProvider_PopulatesCollections()
    {
        WithDb(context =>
        {
            var rows = context.From<ProbeCustomer>()
                .LoadWith(customer => customer.Orders)
                .AsQueryable()
                .Where(customer => customer.Id > 0)
                .OrderBy(customer => customer.Id)
                .ToList();

            rows.Should().HaveCount(2);
            rows[0].Orders.Select(order => order.Label).Should().Equal("o1", "o2");
            rows[1].Orders.Select(order => order.Label).Should().Equal("o3");
        });
    }

    [Fact]
    public void ProviderRootLoadWith_NoComposition_PopulatesCollections()
    {
        WithDb(context =>
        {
            var rows = context.From<ProbeCustomer>()
                .LoadWith(customer => customer.Orders)
                .AsQueryable()
                .ToList();

            rows.Should().HaveCount(2);
            rows.OrderBy(customer => customer.Id).First().Orders
                .Select(order => order.Label).Should().Equal("o1", "o2");
        });
    }

    [Fact]
    public void LoadWithSingleQuery_ThroughProvider_PopulatesCollections()
    {
        WithDb(context =>
        {
            var rows = context.From<ProbeCustomer>()
                .LoadWith(customer => customer.Orders, EagerLoadMode.SingleQuery)
                .AsQueryable()
                .OrderBy(customer => customer.Id)
                .ToList();

            rows.Should().HaveCount(2);
            rows[0].Orders.Select(order => order.Label).Should().Equal("o1", "o2");
            rows[1].Orders.Select(order => order.Label).Should().Equal("o3");
        });
    }

    [Fact]
    public void LoadWithNested_ThroughProvider_PopulatesLevel2()
    {
        WithDb(context =>
        {
            var rows = context.From<ProbeCustomer>()
                .LoadWith(
                    customer => customer.Orders,
                    childContext => childContext.From<ProbeOrder>().LoadWith(order => order.Approver))
                .AsQueryable()
                .OrderBy(customer => customer.Id)
                .ToList();

            rows[0].Orders.Should().HaveCount(2);
            rows[0].Orders.First(order => order.Label == "o2").Approver?.Name.Should().Be("Bob");
            rows[0].Orders.First(order => order.Label == "o1").Approver.Should().BeNull();
        });
    }

    [Fact]
    public void CountOverLoadWithRoot_EvaluatesParentOnly()
    {
        WithDb(context =>
        {
            var root = context.From<ProbeCustomer>()
                .LoadWith(customer => customer.Orders)
                .AsQueryable();

            root.Count().Should().Be(2);
        });
    }

    [Fact]
    public void LoadWithThenProjection_ThroughProvider_ThrowsNotSupported()
    {
        WithDb(context =>
        {
            var act = () => context.From<ProbeCustomer>()
                .LoadWith(customer => customer.Orders)
                .AsQueryable()
                .Select(customer => new { customer.Id })
                .ToList();

            act.Should().Throw<NotSupportedException>().WithMessage("*LoadWith cannot be combined with Select*");
        });
    }

    [Fact]
    public void LoadWithFromQueryCommandRoot_ThroughProvider_ThrowsNotSupported()
    {
        WithDb(context =>
        {
            var command = context.From<ProbeCustomer>()
                .LoadWith(customer => customer.Orders)
                .ToCommand();
            var query = command.AsQueryable();

            var act = () => query.ToList();
            act.Should().Throw<NotSupportedException>().WithMessage("*LoadWith*QueryCommand root*");
        });
    }

    [Fact]
    public void SelectNavigationReference_ThroughProvider()
    {
        WithDb(context =>
        {
            var rows = context.From<ProbeOrder>().AsQueryable()
                .OrderBy(order => order.Id)
                .Select(order => new { order.Id, CustomerName = order.Customer!.Name })
                .ToList();

            rows.Select(row => row.CustomerName).Should().Equal("Ann", "Ann", "Bob");
        });
    }

    [Fact]
    public void SelectCollectionCountProjection_ThroughProvider()
    {
        WithDb(context =>
        {
            var rows = context.From<ProbeCustomer>().AsQueryable()
                .OrderBy(customer => customer.Id)
                .Select(customer => new { customer.Id, OrderCount = customer.Orders.Count() })
                .ToList();

            rows.Select(row => row.OrderCount).Should().Equal(2, 1);
        });
    }

    [Fact]
    public void SelectNestedCollectionProjection_ThroughProvider_MaterializesChildren()
    {
        WithDb(context =>
        {
            var rows = context.From<ProbeCustomer>().AsQueryable()
                .OrderBy(customer => customer.Id)
                .Select(customer => new ProbeCustomerDto { Id = customer.Id, Orders = customer.Orders })
                .ToList();

            rows.Should().HaveCount(2);
            rows[0].Orders.Select(order => order.Label).Should().Equal("o1", "o2");
            rows[1].Orders.Select(order => order.Label).Should().Equal("o3");
        });
    }

    private static void WithDb(Action<SqliteDataContext> test)
    {
        var path = Path.Combine(Path.GetTempPath(), $"nextorm-loadwith-provider-{Guid.NewGuid():N}.db");
        try
        {
            using var connection = new SqliteConnection($"Data Source={path};Pooling=False");
            connection.Open();
            using var setup = connection.CreateCommand();
            setup.CommandText =
                "create table probe_customer (id integer not null primary key, name text null);"
                + "create table probe_order (id integer not null primary key, customer_id integer not null, label text null, approver_id integer null);"
                + "insert into probe_customer values (1,'Ann'),(2,'Bob');"
                + "insert into probe_order values (1,1,'o1',null),(2,1,'o2',2),(3,2,'o3',1);";
            setup.ExecuteNonQuery();

            using var context = new SqliteDataContext(connection, new DataContextBuilder());
            test(context);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [SqlTable("probe_customer")]
    public sealed class ProbeCustomer
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("name")]
        public string? Name { get; set; }

        [Relationship(ForeignKey = nameof(ProbeOrder.CustomerId))]
        public ICollection<ProbeOrder> Orders { get; } = new List<ProbeOrder>();
    }

    [SqlTable("probe_order")]
    public sealed class ProbeOrder
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("customer_id")]
        public int CustomerId { get; set; }

        [Column("label")]
        public string? Label { get; set; }

        [Column("approver_id")]
        public int? ApproverId { get; set; }

        [Relationship(ForeignKey = nameof(CustomerId))]
        public ProbeCustomer? Customer { get; set; }

        [Relationship(ForeignKey = nameof(ApproverId))]
        public ProbeCustomer? Approver { get; set; }
    }

    public sealed class ProbeCustomerDto
    {
        public int Id { get; set; }

        public ICollection<ProbeOrder> Orders { get; set; } = new List<ProbeOrder>();
    }
}
