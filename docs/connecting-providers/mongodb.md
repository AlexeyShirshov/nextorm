# MongoDB

Install `nextorm.mongodb` and register an `IMongoDatabase` from the official MongoDB driver. Reuse the client across contexts; disposing a NextORM context does not dispose the client.

## Databases, collections, and C# types

A **collection** is a named group of BSON documents in a MongoDB database. Think of it as a table in SQL: each document is like a row, with named fields.

In this example, `client.GetDatabase("app")` selects the `app` database, and `Product` is the C# type that describes one product. NextORM uses the type name as the collection name by default, so `From<Product>()` reads from the `Product` collection in `app`. The insert, update, and delete builders for `Product` use the same collection. If you already store products in a collection named `products`, apply `[Table("products")]` from `System.ComponentModel.DataAnnotations.Schema` to the class.

Run the following example to insert, read, update, and delete one product:

```csharp
using System.ComponentModel.DataAnnotations;
using MongoDB.Driver;
using NextORM.Core;
using NextORM.MongoDB;

using var client = new MongoClient(connectionString);
using var context = new DataContextBuilder()
    .UseMongoDB(client.GetDatabase("app"))
    .CreateDataContext();

context.CreateInsertBuilder<Product>()
    .Value(p => p.Code, "P1").Value(p => p.Name, "Pen").Insert();
var name = context.From<Product>().Where(p => p.Code == "P1").Select(p => p.Name).First();
context.CreateUpdateBuilder<Product>().Set(p => p.Name, "Pencil").Where(p => p.Code == "P1").Update();
context.CreateDeleteBuilder<Product>().Where(p => p.Code == "P1").Delete();

public sealed class Product
{
    [Key] public string Code { get; set; } = "";
    public string Name { get; set; } = "";
}
```

If the `Product` collection doesn't exist, MongoDB creates it on the first successful insert. The document looks like this immediately after `Insert()`:

```json
{ "_id": "P1", "Name": "Pen" }
```

NextORM maps `Code` to `_id` because `Code` has `[Key]`. The query reads `Name` and returns `"Pen"`; the final call deletes the document.

## Supported operations

- Queries from one mapped collection: direct-property comparisons with literals or captured fields, Boolean predicates, ascending or descending property order, offset and limit, and entity or direct-property projections (including constructor and member-initializer projections). MongoDB applies the filter, sort, page and field selection. NextORM constructs the CLR result from those fields.
- Insert explicit values using the existing insert builder. Update with constant `Set` assignments or by entity key; delete by key, predicate, or explicit `All()`. Use the same synchronous and asynchronous terminals. Update returns the number of matched documents, including unchanged matches. Delete returns the number of removed documents. Update changes only specified fields; it does not replace the document.
- The mapped table name is the collection name. The single non-generated `[Key]` or fluent key maps to `_id`, regardless of the CLR property name. The driver's serializer for the property type supplies the BSON representation. Supply a non-null key on insert. Whole-entity reads require a public parameterless constructor (for classes) and public setters for mapped properties.

## Limits

This is a basic CRUD provider, not a SQL dialect. It does not run raw SQL, joins, aggregates (including `Count`), set operations, computed expressions in filters or projections, returning or generated-key terminals, conflict handling, or ordered/bounded deletes. Array/document comparisons and positional or explicit null ordering are not supported. Filter and order semantics are MongoDB's; use a consistent BSON type per field.

Configured query filters are rejected rather than ignored. SQL-specific mappings (including schemas, value converters, generated columns and mapping variants), routing, interceptors, and unacknowledged writes are not supported. Unsupported shapes are not evaluated on the client. A delete without a predicate or explicit `All()` is rejected before any data command.
