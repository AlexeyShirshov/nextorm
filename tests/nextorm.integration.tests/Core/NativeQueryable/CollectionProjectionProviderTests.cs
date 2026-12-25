using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;
using NextORM.Sqlite;
using Xunit;

namespace NextORM.Integration.Tests;

/// <summary>
/// Live SQLite coverage for the collection-slot forms: the adapter chain
/// (<c>nav.AsEntityBuilder&lt;T&gt;()...ToList()</c>) and the direct LINQ chain over the navigation
/// (<c>nav.Where(...).OrderBy(...).ThenByDescending(...).Take(...).Select(...)</c>, terminal optional),
/// through both the builder and the native LINQ provider. Both forms bind to the same per-parent
/// in-memory pipeline, so their results must agree exactly.
/// </summary>
public sealed class CollectionProjectionProviderTests
{
    [Fact]
    public void BuilderAdapterForm_Control()
    {
        WithDb(context =>
        {
            var pageSize = 2;
            var authorId = 7;
            var posts = context.From<ProbePost>()
                .Where(p => p.Published)
                .OrderBy(p => p.Id)
                .Select(p => new
                {
                    p.Id,
                    Recent = p.Comments
                        .AsEntityBuilder<ProbeComment>()
                        .Where(c => c.Active && c.AuthorId == authorId)
                        .OrderBy(c => c.CreatedAt)
                        .ThenBy(c => c.Id, OrderDirection.Desc)
                        .Limit(pageSize)
                        .Select(c => new CommentRow { Id = c.Id, CreatedAt = c.CreatedAt })
                        .ToList(),
                })
                .ToList();

            posts.Should().HaveCount(1);
            posts[0].Recent.Select(r => r.Id).Should().Equal(10, 12);
        });
    }

    [Fact]
    public void ProviderDirectLinqChainSlot()
    {
        WithDb(context =>
        {
            var pageSize = 2;
            var authorId = 7;
            var posts = context.From<ProbePost>().AsQueryable()
                .Where(p => p.Published)
                .OrderBy(p => p.Id)
                .Select(p => new
                {
                    p.Id,
                    Recent = p.Comments
                        .Where(c => c.Active && c.AuthorId == authorId)
                        .OrderBy(c => c.CreatedAt)
                        .ThenByDescending(c => c.Id)
                        .Take(pageSize)
                        .Select(c => new CommentRow { Id = c.Id, CreatedAt = c.CreatedAt }),
                })
                .ToList();

            posts.Should().HaveCount(1);
            posts[0].Recent.Select(r => r.Id).Should().Equal(10, 12);
        });
    }

    [Fact]
    public void ProviderDirectLinqChainSlotWithToList()
    {
        WithDb(context =>
        {
            var pageSize = 2;
            var authorId = 7;
            var posts = context.From<ProbePost>().AsQueryable()
                .Where(p => p.Published)
                .OrderBy(p => p.Id)
                .Select(p => new
                {
                    p.Id,
                    Recent = p.Comments
                        .Where(c => c.Active && c.AuthorId == authorId)
                        .OrderBy(c => c.CreatedAt)
                        .ThenByDescending(c => c.Id)
                        .Take(pageSize)
                        .Select(c => new CommentRow { Id = c.Id, CreatedAt = c.CreatedAt })
                        .ToList(),
                })
                .ToList();

            posts.Should().HaveCount(1);
            posts[0].Recent.Select(r => r.Id).Should().Equal(10, 12);
        });
    }

    [Fact]
    public void ProviderAdapterForm()
    {
        WithDb(context =>
        {
            var pageSize = 2;
            var authorId = 7;
            var posts = context.From<ProbePost>().AsQueryable()
                .Where(p => p.Published)
                .OrderBy(p => p.Id)
                .Select(p => new
                {
                    p.Id,
                    Recent = p.Comments
                        .AsEntityBuilder<ProbeComment>()
                        .Where(c => c.Active && c.AuthorId == authorId)
                        .OrderBy(c => c.CreatedAt)
                        .ThenBy(c => c.Id, OrderDirection.Desc)
                        .Limit(pageSize)
                        .Select(c => new CommentRow { Id = c.Id, CreatedAt = c.CreatedAt })
                        .ToList(),
                })
                .ToList();

            posts.Should().HaveCount(1);
            posts[0].Recent.Select(r => r.Id).Should().Equal(10, 12);
        });
    }

    [Fact]
    public void BuilderDirectLinqChainSlot()
    {
        WithDb(context =>
        {
            var pageSize = 2;
            var authorId = 7;
            var posts = context.From<ProbePost>()
                .Where(p => p.Published)
                .OrderBy(p => p.Id)
                .Select(p => new
                {
                    p.Id,
                    Recent = p.Comments
                        .Where(c => c.Active && c.AuthorId == authorId)
                        .OrderBy(c => c.CreatedAt)
                        .ThenByDescending(c => c.Id)
                        .Take(pageSize)
                        .Select(c => new CommentRow { Id = c.Id, CreatedAt = c.CreatedAt }),
                })
                .ToList();

            posts.Should().HaveCount(1);
            posts[0].Recent.Select(r => r.Id).Should().Equal(10, 12);
        });
    }

    [Fact]
    public void ProviderNestedDirectLinqChainSlot()
    {
        WithDb(context =>
        {
            var posts = context.From<ProbePost>().AsQueryable()
                .Where(p => p.Id == 1)
                .Select(p => new
                {
                    p.Id,
                    Comments = p.Comments
                        .Where(c => c.Active)
                        .OrderBy(c => c.CreatedAt)
                        .Select(c => new
                        {
                            c.Id,
                            Reactions = c.Reactions
                                .OrderBy(r => r.Kind)
                                .Take(3)
                                .Select(r => r.Kind),
                        }),
                })
                .ToList();

            posts.Should().HaveCount(1);
            var comments = posts[0].Comments.ToList();
            comments.Select(c => c.Id).Should().Equal(13, 10, 11, 12);
            comments.Single(c => c.Id == 11).Reactions.Should().Equal("a", "a", "b");
            comments.Single(c => c.Id == 12).Reactions.Should().Equal("d");
            comments.Single(c => c.Id == 10).Reactions.Should().BeEmpty();
        });
    }

    private static void WithDb(Action<SqliteDataContext> test)
    {
        var path = Path.Combine(Path.GetTempPath(), $"nextorm-collproj-probe-{Guid.NewGuid():N}.db");
        try
        {
            using var connection = new SqliteConnection($"Data Source={path};Pooling=False");
            connection.Open();
            using var setup = connection.CreateCommand();
            setup.CommandText =
                "create table probe_post (id integer not null primary key, title text null, published integer not null);"
                + "create table probe_comment (id integer not null primary key, post_id integer not null, author_id integer not null, created_at text not null, active integer not null);"
                + "create table probe_reaction (id integer not null primary key, comment_id integer not null, kind text null);"
                + "insert into probe_post values (1,'t',1),(2,'u',0);"
                // post 1 comments: id 10 (author 7, active, t1), 11 (author 7, active, t2), 12 (author 7, active, t2), 13 (author 8, active, t0), 14 (author 7, inactive, t9)
                + "insert into probe_comment values "
                + "(10,1,7,'2024-01-01',1),(11,1,7,'2024-01-02',1),(12,1,7,'2024-01-02',1),(13,1,8,'2023-12-31',1),(14,1,7,'2024-01-09',0),(15,2,7,'2024-01-05',1);"
                + "insert into probe_reaction values (1,11,'b'),(2,11,'a'),(3,11,'c'),(4,11,'a'),(5,12,'d');";
            setup.ExecuteNonQuery();

            using var context = new SqliteDataContext(connection, new DataContextBuilder());
            test(context);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [SqlTable("probe_post")]
    public sealed class ProbePost
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("title")]
        public string? Title { get; set; }

        [Column("published")]
        public bool Published { get; set; }

        [Relationship(ForeignKey = nameof(ProbeComment.PostId))]
        public List<ProbeComment> Comments { get; } = new List<ProbeComment>();
    }

    [SqlTable("probe_comment")]
    public sealed class ProbeComment
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("post_id")]
        public int PostId { get; set; }

        [Column("author_id")]
        public int AuthorId { get; set; }

        [Column("created_at")]
        public string CreatedAt { get; set; } = string.Empty;

        [Column("active")]
        public bool Active { get; set; }

        [Relationship(ForeignKey = nameof(ProbeReaction.CommentId))]
        public List<ProbeReaction> Reactions { get; } = new List<ProbeReaction>();
    }

    [SqlTable("probe_reaction")]
    public sealed class ProbeReaction
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("comment_id")]
        public int CommentId { get; set; }

        [Column("kind")]
        public string? Kind { get; set; }
    }

    public sealed class CommentRow
    {
        public int Id { get; set; }

        public string CreatedAt { get; set; } = string.Empty;
    }
}
