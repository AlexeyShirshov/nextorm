using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using NextORM.Core;
using NextORM.LINQPad;

namespace NextormLinqPadDemo;

[SqlTable("authors")]
public interface IAuthor
{
    [Key]
    [Column("id")]
    long Id { get; set; }

    [Column("name")]
    string Name { get; set; }
}

[SqlTable("books")]
public interface IBook
{
    [Key]
    [Column("id")]
    long Id { get; set; }

    [Column("title")]
    string Title { get; set; }

    [Column("author_id")]
    long AuthorId { get; set; }

    [Column("year")]
    long? Year { get; set; }
}

/// <summary>
/// The user-shaped static context the LINQPad static driver expects: one public
/// <c>string</c> constructor (the normalized SQLite connection string supplied by the
/// driver), an <see cref="IDataContext"/> property, one table property per entity, and
/// disposal of the owned context. The class must not be sealed: LINQPad derives its
/// generated query type from the context type. Build this project and point the static
/// connection at the emitted assembly and the type
/// <c>NextormLinqPadDemo.StaticDemoContext</c>.
/// </summary>
public class StaticDemoContext(string connectionString) : IDisposable
{
    public IDataContext Db { get; } = NextormSqliteContextFactory.Create(connectionString);

    public EntityBuilder<IAuthor> Authors => Db.From<IAuthor>();

    public EntityBuilder<IBook> Books => Db.From<IBook>();

    public void Dispose() => Db.Dispose();
}
