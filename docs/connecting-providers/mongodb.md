# MongoDB

Use `nextorm.mongodb` to query and change documents in a single mapped collection with NextORM's query and write builders. You can use the same MongoDB client for NextORM and for operations you run directly through the driver.

**Before you begin:** [Quickstart](../getting-started/02-quickstart.md) · A reachable MongoDB server and a test database where you can read and write documents.

## Register the provider

Install `nextorm.mongodb` and import `NextORM.MongoDB`. Pass an `IMongoDatabase` from the MongoDB driver to `UseMongoDB`. The database you pass determines where NextORM reads and writes documents. Your application owns the client; disposing a NextORM context doesn't dispose it.

If you use [dependency injection](../getting-started/04-dependency-injection.md), register the provider with `services.AddNextOrmContext(builder => builder.UseMongoDB(database))`, where `database` comes from your shared client. Resolve `IDataContext` from the scope.

## Databases, collections, and C# types

A **collection** is a named group of BSON documents in a MongoDB database. Think of it as a table in SQL: each document is like a row, with named fields.

NextORM uses the type name as the collection name by default, so `From<Product>()` and the write builders for `Product` use the `Product` collection. If you store products in a collection named `products`, apply `[Table("products")]` from `System.ComponentModel.DataAnnotations.Schema` to the class. Use `[Column("name")]` to map an ordinary property to an existing BSON field with a different name.

Map exactly one non-generated key with `[Key]` or fluent mapping. NextORM always maps that property to `_id` and uses the driver's serializer for the property type. Match the key's C# type to the BSON values in the existing collection; a string key is stored as a BSON string. For whole-entity reads, a class needs a public parameterless constructor and the mapped properties need public setters. A missing or BSON `null` field reads as the default value of the property type.

## Insert, read, update, and delete a document

Run this example against an empty test database named `nextorm_demo`:

```csharp
using System.ComponentModel.DataAnnotations;
using MongoDB.Driver;
using NextORM.Core;
using NextORM.MongoDB;

using var client = new MongoClient("MONGODB_URI");
using var context = new DataContextBuilder()
    .UseMongoDB(client.GetDatabase("nextorm_demo"))
    .CreateDataContext();

var inserted = context.CreateInsertBuilder<Product>()
    .Value(p => p.Code, "P1").Value(p => p.Name, "Pen").Insert();
var name = context.From<Product>().Where(p => p.Code == "P1")
    .Select(p => p.Name).Single();
var updated = context.CreateUpdateBuilder<Product>().Set(p => p.Name, "Pencil")
    .Where(p => p.Code == "P1").Update();
var deleted = context.CreateDeleteBuilder<Product>()
    .Where(p => p.Code == "P1").Delete();

public sealed class Product
{
    [Key] public string Code { get; set; } = "";
    public string Name { get; set; } = "";
}
```

Replace `MONGODB_URI` with your connection string. If the `Product` collection doesn't exist, MongoDB creates it on the first successful insert. The document looks like this immediately after `Insert()`:

```json
{ "_id": "P1", "Name": "Pen" }
```

Confirm that `inserted`, `updated`, and `deleted` are each `1`, and that `name` is `"Pen"`. The final call removes the document.

## Filter, sort, and page documents

Compare a direct mapped property with a literal or a captured local variable. You can use `==`, `!=`, `<`, `<=`, `>`, and `>=` where the property type allows them, and combine predicates with `&&`, `||`, and `!`. Use a consistent BSON type per field because MongoDB applies the comparison and sort rules.

With a populated `Product` collection and an open `context`, fetch the second page of products named `"Pen"`:

```csharp
var productName = "Pen";
var page = await context.From<Product>()
    .Where(p => p.Name == productName)
    .OrderBy(p => p.Code)
    .Offset(10).Limit(10)
    .Select(p => new { p.Code, p.Name })
    .ToListAsync(cancellationToken);
```

Pass your application's cancellation token as `cancellationToken`. MongoDB filters, sorts by the unique key, skips the first ten matches, and returns up to ten more. NextORM constructs the result from the selected fields. You can select the whole entity, a single property, or direct properties in a constructor or member initializer.

## Write behavior

The write builders report how many documents each operation affected:

| Operation | What to supply | Result |
|---|---|---|
| Insert | Explicit field values, including a non-null key | Number of inserted documents |
| Update | Constant `Set` assignments with a filter, or an entity with its key | Number of matched documents, including unchanged matches |
| Delete | A filter, an entity key, or explicit `All()` | Number of removed documents |

An update changes mapped fields without replacing the document. Unmapped fields are preserved, and you can't assign to `_id`. Use the synchronous or asynchronous terminals for each write. A delete without a predicate or explicit `All()` throws `InvalidOperationException` before sending a data command.

## Limits

The provider doesn't run raw SQL, joins, aggregates (including `Count`), or set operations. It doesn't support computed expressions in filters or projections, array or document comparisons, positional sorting, explicit null placement, returning or generated-key terminals, conflict handling, or ordered or bounded deletes. It doesn't expose `ITransactionManager`.

If an expression such as `p.Name.StartsWith("P")` throws `NotSupportedException`, use a supported property comparison or run that query through the MongoDB driver. NextORM doesn't fall back to evaluating unsupported expressions on the client.

Configured query filters are rejected. SQL-specific mappings (including schemas, value converters, generated columns, and mapping variants), routing, interceptors, and unacknowledged writes are also unsupported.

## Supported features

In the [provider feature registry](../features/provider-registry.md), `MONGO` identifies this provider.
These tables list its supported features from the [feature matrix](../features/feature-matrix.md).
For version and mode restrictions, see the [support requirements](../features/feature-matrix.md#support-requirements).

### Query composition

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="qcc-001-mongo"></a>[`QCC-001-MONGO`](#qcc-001-mongo) | [`Where` filter that compares a property to a value](../features/index.md#qcc-001) | [Find orders by status](../guide/03-filtering-where.md#find-orders-by-status) |
| <a id="qcc-003-mongo"></a>[`QCC-003-MONGO`](#qcc-003-mongo) | [`Select` projection of mapped properties](../features/index.md#qcc-003) | [Select the fields you need](../guide/02-projections.md#select-the-fields-you-need) |
| <a id="qcc-004-mongo"></a>[`QCC-004-MONGO`](#qcc-004-mongo) | [`OrderBy` on a mapped field](../features/index.md#qcc-004) | [Sorting and paging](../guide/06-sorting-and-paging.md) |
| <a id="qcc-005-mongo"></a>[`QCC-005-MONGO`](#qcc-005-mongo) | [Pagination with `Offset` and `Limit`](../features/index.md#qcc-005) | [Sorting and paging](../guide/06-sorting-and-paging.md) |

### Query execution

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="qex-001-mongo"></a>[`QEX-001-MONGO`](#qex-001-mongo) | [Prepared typed query command](../features/index.md#qex-001) | [Explicit preparation](../engine/03-plan-cache-and-reuse.md#explicit-preparation) |
| <a id="qex-002-mongo"></a>[`QEX-002-MONGO`](#qex-002-mongo) | [Buffered reads with `ToListAsync`](../features/index.md#qex-002) | [Terminals and their output shapes](../engine/02-execution-and-rows.md#terminals-and-their-output-shapes) |
| <a id="qex-003-mongo"></a>[`QEX-003-MONGO`](#qex-003-mongo) | [Asynchronous enumeration with `ToAsyncEnumerable`](../features/index.md#qex-003) | [Terminals and their output shapes](../engine/02-execution-and-rows.md#terminals-and-their-output-shapes) |

### LINQ and repositories

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="qln-001-mongo"></a>[`QLN-001-MONGO`](#qln-001-mongo) | [`AsQueryable().Where().Select()` with a simple projection](../features/index.md#qln-001) | [Start from a mapped source](../guide/41-linq-provider.md#start-from-a-mapped-source) |
| <a id="qln-002-mongo"></a>[`QLN-002-MONGO`](#qln-002-mongo) | [`IRepository<T>` as the source of a simple LINQ query](../features/index.md#qln-002) | [Start from a mapped source](../guide/41-linq-provider.md#start-from-a-mapped-source) |

### Data contexts

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="dcx-001-mongo"></a>[`DCX-001-MONGO`](#dcx-001-mongo) | [`IDataContext` and resource disposal](../features/index.md#dcx-001) | [Connections](../infrastructure/01-connections.md) |
| <a id="dcx-002-mongo"></a>[`DCX-002-MONGO`](#dcx-002-mongo) | [`IDataContext` registration with dependency injection](../features/index.md#dcx-002) | [Registering a context](../getting-started/04-dependency-injection.md#registering-a-context) |
| <a id="dcx-003-mongo"></a>[`DCX-003-MONGO`](#dcx-003-mongo) | [Data source configuration with `DataContextBuilder`](../features/index.md#dcx-003) | [Registering a provider](../connecting-providers/overview.md#registering-a-provider) |

### Data mapping

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="dmp-001-mongo"></a>[`DMP-001-MONGO`](#dmp-001-mongo) | [Bind mapped CLR properties to data](../features/index.md#dmp-001) | [Entities and metadata: overview](../getting-started/03-entities-and-metadata.md#overview) |
| <a id="dmp-002-mongo"></a>[`DMP-002-MONGO`](#dmp-002-mongo) | [Rename a source field in metadata](../features/index.md#dmp-002) | [Entities and metadata: attributes](../getting-started/03-entities-and-metadata.md#attributes) |

### Data writes

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="dwr-001-mongo"></a>[`DWR-001-MONGO`](#dwr-001-mongo) | [Insert a row with an explicit key](../features/index.md#dwr-001) | [Writing values](../guide/17-insert-statement.md#writing-values) |
| <a id="dwr-002-mongo"></a>[`DWR-002-MONGO`](#dwr-002-mongo) | [Update matching rows with a constant](../features/index.md#dwr-002) | [Assignments](../guide/19-update-statement.md#assignments) |
| <a id="dwr-003-mongo"></a>[`DWR-003-MONGO`](#dwr-003-mongo) | [Delete rows by predicate](../features/index.md#dwr-003) | [Deleting rows by predicate](../guide/18-delete-statement.md#deleting-rows-by-predicate) |

### Engine extension contracts

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="spe-001-mongo"></a>[`SPE-001-MONGO`](#spe-001-mongo) | [`IDataContext` planning and execution roles](../features/index.md#spe-001) | [Context and roles](../advanced/api-reference.md#context-and-roles) |

### Integrations and tools

| Provider feature code | Feature | Guide |
| --- | --- | --- |
| <a id="pin-005-mongo"></a>[`PIN-005-MONGO`](#pin-005-mongo) | [Export EDM from a CLR model without a connection](../features/index.md#pin-005) | [Generate an EDM document from entity types](../advanced/edm-metadata-package.md#generate-an-edm-document-from-entity-types) |

## See also

- [Provider support matrix](overview.md#support-matrix)
- [Dependency injection](../getting-started/04-dependency-injection.md)
