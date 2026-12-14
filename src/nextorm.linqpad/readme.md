# Nextorm LINQPad driver

Third-party [LINQPad](https://www.linqpad.net/) data-context driver for
[Nextorm](https://github.com/AlexeyShirshov/nextorm), a zero-SQL ORM for .NET.

The driver offers two context modes in one assembly:

- **Dynamic** — the driver reads the SQLite schema and builds a typed context with one
  `EntityBuilder<T>` property per table, plus `Db` (the underlying `IDataContext`).
- **Static** — you point LINQPad at your own context assembly/type; the driver passes the
  configured SQLite connection string to its `string` constructor, attaches generated-SQL
  visibility, and disposes it after the query.

```csharp
// Dynamic mode, after choosing a table property in Schema Explorer:
Customers.Where(c => c.Name.Contains("a"))
         .Select(c => new { c.Id, c.Name })
         .Dump();

// Static mode example context shape (not sealed: LINQPad derives UserQuery from it):
// public class MyDb(string connectionString) : IDisposable
// {
//     public IDataContext Db { get; } =
//         NextormSqliteContextFactory.Create(connectionString);
//     public EntityBuilder<ICustomer> Customers => Db.From<ICustomer>();
//     public void Dispose() => Db.Dispose();
// }
```

## Requirements

- Windows LINQPad 9 on .NET 11 (the verified host/runtime for this increment).
- A real SQLite database file; choose the file in the connection dialog.

Generated SQL for executed Nextorm queries is written to LINQPad's SQL translation tab.
Nextorm Core does not depend on LINQPad; this package is optional and separate.

## License

[MIT](https://github.com/AlexeyShirshov/nextorm/blob/main/LICENSE)
