# Migrate from the built-in extreme-row operators

The built-in `SelectWhereMinOld` and `SelectWhereMaxOld` methods have been removed. For SQL queries,
install `nextorm.extensions`, add `using NextORM.Extensions;`, and use `SelectWhereMin` and `SelectWhereMax`.
The extension methods do not support the in-memory provider. The native renderer hook `IExtremeRowRenderer` and its dialect capability were removed with the built-in operators.

See [Extensions package](extensions-package.md).
