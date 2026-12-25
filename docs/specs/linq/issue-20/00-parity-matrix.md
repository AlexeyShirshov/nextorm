# NextORM #20 — матрица Phase 0

Не заморожено. Runtime: `not-run`. Это инвентарь и ожидания, не доказательство паритета.

Перегрузки: 1075; cases: 192; cells: 1152; baseline evidence: 16.
Scope: out-of-scope: 145, required: 189, unresolved: 741. Ожидания: not-applicable: 80, unresolved: 1072.

## Перегрузки

| ID | Surface | Scope | Signature |
|---|---|---|---|
| L20-O-0001 | ProviderEF | out-of-scope | `(System.Net.IPAddress Address, System.Int32 Subnet) Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.Add(Microsoft.EntityFrameworkCore.DbFunctions _, (System.Net.IPAddress Address, System.Int32 Subnet) cidr, System.Int32 value)` |
| L20-O-0002 | ProviderEF | unresolved | `(System.Net.IPAddress Address, System.Int32 Subnet) Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.BitwiseAnd(Microsoft.EntityFrameworkCore.DbFunctions _, (System.Net.IPAddress Address, System.Int32 Subnet) cidr, (System.Net.IPAddress Address, System.Int32 Subnet) other)` |
| L20-O-0003 | ProviderEF | unresolved | `(System.Net.IPAddress Address, System.Int32 Subnet) Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.BitwiseNot(Microsoft.EntityFrameworkCore.DbFunctions _, (System.Net.IPAddress Address, System.Int32 Subnet) cidr)` |
| L20-O-0004 | ProviderEF | unresolved | `(System.Net.IPAddress Address, System.Int32 Subnet) Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.BitwiseOr(Microsoft.EntityFrameworkCore.DbFunctions _, (System.Net.IPAddress Address, System.Int32 Subnet) cidr, (System.Net.IPAddress Address, System.Int32 Subnet) other)` |
| L20-O-0005 | ProviderEF | unresolved | `(System.Net.IPAddress Address, System.Int32 Subnet) Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.Merge(Microsoft.EntityFrameworkCore.DbFunctions _, (System.Net.IPAddress Address, System.Int32 Subnet) cidr, (System.Net.IPAddress Address, System.Int32 Subnet) other)` |
| L20-O-0006 | ProviderEF | unresolved | `(System.Net.IPAddress Address, System.Int32 Subnet) Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.Network(Microsoft.EntityFrameworkCore.DbFunctions _, (System.Net.IPAddress Address, System.Int32 Subnet) cidr)` |
| L20-O-0007 | ProviderEF | unresolved | `(System.Net.IPAddress Address, System.Int32 Subnet) Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.SetMaskLength(Microsoft.EntityFrameworkCore.DbFunctions _, (System.Net.IPAddress Address, System.Int32 Subnet) cidr, System.Int32 length)` |
| L20-O-0008 | ProviderEF | unresolved | `(System.Net.IPAddress Address, System.Int32 Subnet) Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.Subtract(Microsoft.EntityFrameworkCore.DbFunctions _, (System.Net.IPAddress Address, System.Int32 Subnet) cidr, System.Int32 value)` |
| L20-O-0009 | EFCore | out-of-scope | `Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry<TEntity> Microsoft.EntityFrameworkCore.DbSet<TEntity>.Add(TEntity entity)` |
| L20-O-0010 | EFCore | out-of-scope | `Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry<TEntity> Microsoft.EntityFrameworkCore.DbSet<TEntity>.Attach(TEntity entity)` |
| L20-O-0011 | EFCore | out-of-scope | `Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry<TEntity> Microsoft.EntityFrameworkCore.DbSet<TEntity>.Entry(TEntity entity)` |
| L20-O-0012 | EFCore | out-of-scope | `Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry<TEntity> Microsoft.EntityFrameworkCore.DbSet<TEntity>.Remove(TEntity entity)` |
| L20-O-0013 | EFCore | out-of-scope | `Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry<TEntity> Microsoft.EntityFrameworkCore.DbSet<TEntity>.Update(TEntity entity)` |
| L20-O-0014 | EFCore | required | `Microsoft.EntityFrameworkCore.Query.IIncludableQueryable<TEntity, TProperty> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.Include<TEntity, TProperty>(System.Linq.IQueryable<TEntity> source, System.Linq.Expressions.Expression<System.Func<TEntity, TProperty>> navigationPropertyPath) where TEntity : class` |
| L20-O-0015 | EFCore | required | `Microsoft.EntityFrameworkCore.Query.IIncludableQueryable<TEntity, TProperty> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ThenInclude<TEntity, TPreviousProperty, TProperty>(Microsoft.EntityFrameworkCore.Query.IIncludableQueryable<TEntity, System.Collections.Generic.IEnumerable<TPreviousProperty>> source, System.Linq.Expressions.Expression<System.Func<TPreviousProperty, TProperty>> navigationPropertyPath) where TEntity : class` |
| L20-O-0016 | EFCore | required | `Microsoft.EntityFrameworkCore.Query.IIncludableQueryable<TEntity, TProperty> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ThenInclude<TEntity, TPreviousProperty, TProperty>(Microsoft.EntityFrameworkCore.Query.IIncludableQueryable<TEntity, TPreviousProperty> source, System.Linq.Expressions.Expression<System.Func<TPreviousProperty, TProperty>> navigationPropertyPath) where TEntity : class` |
| L20-O-0017 | ProviderEF | unresolved | `NpgsqlTypes.NpgsqlCidr Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.SetMaskLength(Microsoft.EntityFrameworkCore.DbFunctions _, NpgsqlTypes.NpgsqlCidr cidr, System.Int32 length)` |
| L20-O-0018 | ProviderEF | unresolved | `NpgsqlTypes.NpgsqlCube Microsoft.EntityFrameworkCore.NpgsqlCubeDbFunctionsExtensions.Enlarge(NpgsqlTypes.NpgsqlCube cube, System.Double radius, System.Int32 dimensions)` |
| L20-O-0019 | ProviderEF | unresolved | `NpgsqlTypes.NpgsqlCube Microsoft.EntityFrameworkCore.NpgsqlCubeDbFunctionsExtensions.Intersect(NpgsqlTypes.NpgsqlCube cube, NpgsqlTypes.NpgsqlCube other)` |
| L20-O-0020 | ProviderEF | unresolved | `NpgsqlTypes.NpgsqlCube Microsoft.EntityFrameworkCore.NpgsqlCubeDbFunctionsExtensions.Union(NpgsqlTypes.NpgsqlCube cube, NpgsqlTypes.NpgsqlCube other)` |
| L20-O-0021 | ProviderEF | out-of-scope | `NpgsqlTypes.NpgsqlInet Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.Add(Microsoft.EntityFrameworkCore.DbFunctions _, NpgsqlTypes.NpgsqlInet inet, System.Int32 value)` |
| L20-O-0022 | ProviderEF | unresolved | `NpgsqlTypes.NpgsqlInet Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.BitwiseAnd(Microsoft.EntityFrameworkCore.DbFunctions _, NpgsqlTypes.NpgsqlInet inet, NpgsqlTypes.NpgsqlInet other)` |
| L20-O-0023 | ProviderEF | unresolved | `NpgsqlTypes.NpgsqlInet Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.BitwiseNot(Microsoft.EntityFrameworkCore.DbFunctions _, NpgsqlTypes.NpgsqlInet inet)` |
| L20-O-0024 | ProviderEF | unresolved | `NpgsqlTypes.NpgsqlInet Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.BitwiseOr(Microsoft.EntityFrameworkCore.DbFunctions _, NpgsqlTypes.NpgsqlInet inet, NpgsqlTypes.NpgsqlInet other)` |
| L20-O-0025 | ProviderEF | unresolved | `NpgsqlTypes.NpgsqlInet Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.Broadcast(Microsoft.EntityFrameworkCore.DbFunctions _, NpgsqlTypes.NpgsqlInet inet)` |
| L20-O-0026 | ProviderEF | unresolved | `NpgsqlTypes.NpgsqlInet Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.HostMask(Microsoft.EntityFrameworkCore.DbFunctions _, NpgsqlTypes.NpgsqlInet inet)` |
| L20-O-0027 | ProviderEF | unresolved | `NpgsqlTypes.NpgsqlInet Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.Netmask(Microsoft.EntityFrameworkCore.DbFunctions _, NpgsqlTypes.NpgsqlInet inet)` |
| L20-O-0028 | ProviderEF | unresolved | `NpgsqlTypes.NpgsqlInet Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.SetMaskLength(Microsoft.EntityFrameworkCore.DbFunctions _, NpgsqlTypes.NpgsqlInet inet, System.Int32 length)` |
| L20-O-0029 | ProviderEF | unresolved | `NpgsqlTypes.NpgsqlInet Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.Subtract(Microsoft.EntityFrameworkCore.DbFunctions _, NpgsqlTypes.NpgsqlInet inet, System.Int64 value)` |
| L20-O-0030 | ProviderEF | unresolved | `NpgsqlTypes.NpgsqlRange<T> Microsoft.EntityFrameworkCore.NpgsqlMultirangeDbFunctionsExtensions.Merge<T>(NpgsqlTypes.NpgsqlRange<T>[] multirange)` |
| L20-O-0031 | ProviderEF | unresolved | `NpgsqlTypes.NpgsqlRange<T> Microsoft.EntityFrameworkCore.NpgsqlMultirangeDbFunctionsExtensions.Merge<T>(System.Collections.Generic.List<NpgsqlTypes.NpgsqlRange<T>> multirange)` |
| L20-O-0032 | ProviderEF | unresolved | `NpgsqlTypes.NpgsqlRange<T> Microsoft.EntityFrameworkCore.NpgsqlRangeDbFunctionsExtensions.Except<T>(NpgsqlTypes.NpgsqlRange<T> a, NpgsqlTypes.NpgsqlRange<T> b)` |
| L20-O-0033 | ProviderEF | unresolved | `NpgsqlTypes.NpgsqlRange<T> Microsoft.EntityFrameworkCore.NpgsqlRangeDbFunctionsExtensions.Intersect<T>(NpgsqlTypes.NpgsqlRange<T> a, NpgsqlTypes.NpgsqlRange<T> b)` |
| L20-O-0034 | ProviderEF | unresolved | `NpgsqlTypes.NpgsqlRange<T> Microsoft.EntityFrameworkCore.NpgsqlRangeDbFunctionsExtensions.Merge<T>(NpgsqlTypes.NpgsqlRange<T> a, NpgsqlTypes.NpgsqlRange<T> b)` |
| L20-O-0035 | ProviderEF | unresolved | `NpgsqlTypes.NpgsqlRange<T> Microsoft.EntityFrameworkCore.NpgsqlRangeDbFunctionsExtensions.RangeIntersectAgg<T>(System.Collections.Generic.IEnumerable<NpgsqlTypes.NpgsqlRange<T>> input)` |
| L20-O-0036 | ProviderEF | unresolved | `NpgsqlTypes.NpgsqlRange<T> Microsoft.EntityFrameworkCore.NpgsqlRangeDbFunctionsExtensions.Union<T>(NpgsqlTypes.NpgsqlRange<T> a, NpgsqlTypes.NpgsqlRange<T> b)` |
| L20-O-0037 | ProviderEF | unresolved | `NpgsqlTypes.NpgsqlRange<T>[] Microsoft.EntityFrameworkCore.NpgsqlMultirangeDbFunctionsExtensions.Except<T>(NpgsqlTypes.NpgsqlRange<T>[] multirange1, NpgsqlTypes.NpgsqlRange<T>[] multirange2)` |
| L20-O-0038 | ProviderEF | unresolved | `NpgsqlTypes.NpgsqlRange<T>[] Microsoft.EntityFrameworkCore.NpgsqlMultirangeDbFunctionsExtensions.Intersect<T>(NpgsqlTypes.NpgsqlRange<T>[] multirange1, NpgsqlTypes.NpgsqlRange<T>[] multirange2)` |
| L20-O-0039 | ProviderEF | unresolved | `NpgsqlTypes.NpgsqlRange<T>[] Microsoft.EntityFrameworkCore.NpgsqlMultirangeDbFunctionsExtensions.Union<T>(NpgsqlTypes.NpgsqlRange<T>[] multirange1, NpgsqlTypes.NpgsqlRange<T>[] multirange2)` |
| L20-O-0040 | ProviderEF | unresolved | `NpgsqlTypes.NpgsqlRange<T>[] Microsoft.EntityFrameworkCore.NpgsqlRangeDbFunctionsExtensions.RangeAgg<T>(System.Collections.Generic.IEnumerable<NpgsqlTypes.NpgsqlRange<T>> input)` |
| L20-O-0041 | ProviderEF | unresolved | `NpgsqlTypes.NpgsqlRange<T>[] Microsoft.EntityFrameworkCore.NpgsqlRangeDbFunctionsExtensions.RangeIntersectAgg<T>(System.Collections.Generic.IEnumerable<NpgsqlTypes.NpgsqlRange<T>[]> input)` |
| L20-O-0042 | ProviderEF | unresolved | `NpgsqlTypes.NpgsqlTsQuery Microsoft.EntityFrameworkCore.NpgsqlFullTextSearchDbFunctionsExtensions.PhraseToTsQuery(Microsoft.EntityFrameworkCore.DbFunctions _, System.String config, System.String query)` |
| L20-O-0043 | ProviderEF | unresolved | `NpgsqlTypes.NpgsqlTsQuery Microsoft.EntityFrameworkCore.NpgsqlFullTextSearchDbFunctionsExtensions.PhraseToTsQuery(Microsoft.EntityFrameworkCore.DbFunctions _, System.String query)` |
| L20-O-0044 | ProviderEF | unresolved | `NpgsqlTypes.NpgsqlTsQuery Microsoft.EntityFrameworkCore.NpgsqlFullTextSearchDbFunctionsExtensions.PlainToTsQuery(Microsoft.EntityFrameworkCore.DbFunctions _, System.String config, System.String query)` |
| L20-O-0045 | ProviderEF | unresolved | `NpgsqlTypes.NpgsqlTsQuery Microsoft.EntityFrameworkCore.NpgsqlFullTextSearchDbFunctionsExtensions.PlainToTsQuery(Microsoft.EntityFrameworkCore.DbFunctions _, System.String query)` |
| L20-O-0046 | ProviderEF | unresolved | `NpgsqlTypes.NpgsqlTsQuery Microsoft.EntityFrameworkCore.NpgsqlFullTextSearchDbFunctionsExtensions.ToTsQuery(Microsoft.EntityFrameworkCore.DbFunctions _, System.String config, System.String query)` |
| L20-O-0047 | ProviderEF | unresolved | `NpgsqlTypes.NpgsqlTsQuery Microsoft.EntityFrameworkCore.NpgsqlFullTextSearchDbFunctionsExtensions.ToTsQuery(Microsoft.EntityFrameworkCore.DbFunctions _, System.String query)` |
| L20-O-0048 | ProviderEF | unresolved | `NpgsqlTypes.NpgsqlTsQuery Microsoft.EntityFrameworkCore.NpgsqlFullTextSearchDbFunctionsExtensions.WebSearchToTsQuery(Microsoft.EntityFrameworkCore.DbFunctions _, System.String config, System.String query)` |
| L20-O-0049 | ProviderEF | unresolved | `NpgsqlTypes.NpgsqlTsQuery Microsoft.EntityFrameworkCore.NpgsqlFullTextSearchDbFunctionsExtensions.WebSearchToTsQuery(Microsoft.EntityFrameworkCore.DbFunctions _, System.String query)` |
| L20-O-0050 | ProviderEF | unresolved | `NpgsqlTypes.NpgsqlTsVector Microsoft.EntityFrameworkCore.NpgsqlFullTextSearchDbFunctionsExtensions.ArrayToTsVector(Microsoft.EntityFrameworkCore.DbFunctions _, System.String[] lexemes)` |
| L20-O-0051 | ProviderEF | unresolved | `NpgsqlTypes.NpgsqlTsVector Microsoft.EntityFrameworkCore.NpgsqlFullTextSearchDbFunctionsExtensions.ToTsVector(Microsoft.EntityFrameworkCore.DbFunctions _, System.String config, System.String document)` |
| L20-O-0052 | ProviderEF | unresolved | `NpgsqlTypes.NpgsqlTsVector Microsoft.EntityFrameworkCore.NpgsqlFullTextSearchDbFunctionsExtensions.ToTsVector(Microsoft.EntityFrameworkCore.DbFunctions _, System.String document)` |
| L20-O-0053 | EFCore | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.DbSet<TEntity>.Equals(System.Object? obj)` |
| L20-O-0054 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlCubeDbFunctionsExtensions.ContainedBy(NpgsqlTypes.NpgsqlCube cube, NpgsqlTypes.NpgsqlCube other)` |
| L20-O-0055 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlCubeDbFunctionsExtensions.Contains(NpgsqlTypes.NpgsqlCube cube, NpgsqlTypes.NpgsqlCube other)` |
| L20-O-0056 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlCubeDbFunctionsExtensions.Overlaps(NpgsqlTypes.NpgsqlCube cube, NpgsqlTypes.NpgsqlCube other)` |
| L20-O-0057 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlDbFunctionsExtensions.GreaterThan(Microsoft.EntityFrameworkCore.DbFunctions _, System.Runtime.CompilerServices.ITuple a, System.Runtime.CompilerServices.ITuple b)` |
| L20-O-0058 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlDbFunctionsExtensions.GreaterThanOrEqual(Microsoft.EntityFrameworkCore.DbFunctions _, System.Runtime.CompilerServices.ITuple a, System.Runtime.CompilerServices.ITuple b)` |
| L20-O-0059 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlDbFunctionsExtensions.ILike(Microsoft.EntityFrameworkCore.DbFunctions _, System.String matchExpression, System.String pattern)` |
| L20-O-0060 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlDbFunctionsExtensions.ILike(Microsoft.EntityFrameworkCore.DbFunctions _, System.String matchExpression, System.String pattern, System.String escapeCharacter)` |
| L20-O-0061 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlDbFunctionsExtensions.LessThan(Microsoft.EntityFrameworkCore.DbFunctions _, System.Runtime.CompilerServices.ITuple a, System.Runtime.CompilerServices.ITuple b)` |
| L20-O-0062 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlDbFunctionsExtensions.LessThanOrEqual(Microsoft.EntityFrameworkCore.DbFunctions _, System.Runtime.CompilerServices.ITuple a, System.Runtime.CompilerServices.ITuple b)` |
| L20-O-0063 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlJsonDbFunctionsExtensions.JsonContained(Microsoft.EntityFrameworkCore.DbFunctions _, System.Object contained, System.Object json)` |
| L20-O-0064 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlJsonDbFunctionsExtensions.JsonContains(Microsoft.EntityFrameworkCore.DbFunctions _, System.Object json, System.Object contained)` |
| L20-O-0065 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlJsonDbFunctionsExtensions.JsonExistAll(Microsoft.EntityFrameworkCore.DbFunctions _, System.Object json, params System.String[] keys)` |
| L20-O-0066 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlJsonDbFunctionsExtensions.JsonExistAny(Microsoft.EntityFrameworkCore.DbFunctions _, System.Object json, params System.String[] keys)` |
| L20-O-0067 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlJsonDbFunctionsExtensions.JsonExists(Microsoft.EntityFrameworkCore.DbFunctions _, System.Object json, System.String key)` |
| L20-O-0068 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlMultirangeDbFunctionsExtensions.ContainedBy<T>(NpgsqlTypes.NpgsqlRange<T> range, NpgsqlTypes.NpgsqlRange<T>[] multirange)` |
| L20-O-0069 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlMultirangeDbFunctionsExtensions.ContainedBy<T>(NpgsqlTypes.NpgsqlRange<T> range, System.Collections.Generic.List<NpgsqlTypes.NpgsqlRange<T>> multirange)` |
| L20-O-0070 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlMultirangeDbFunctionsExtensions.ContainedBy<T>(NpgsqlTypes.NpgsqlRange<T>[] multirange1, NpgsqlTypes.NpgsqlRange<T>[] multirange2)` |
| L20-O-0071 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlMultirangeDbFunctionsExtensions.ContainedBy<T>(System.Collections.Generic.List<NpgsqlTypes.NpgsqlRange<T>> multirange1, System.Collections.Generic.List<NpgsqlTypes.NpgsqlRange<T>> multirange2)` |
| L20-O-0072 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlMultirangeDbFunctionsExtensions.Contains<T>(NpgsqlTypes.NpgsqlRange<T>[] multirange, T value)` |
| L20-O-0073 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlMultirangeDbFunctionsExtensions.Contains<T>(NpgsqlTypes.NpgsqlRange<T>[] multirange1, NpgsqlTypes.NpgsqlRange<T> multirange2)` |
| L20-O-0074 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlMultirangeDbFunctionsExtensions.Contains<T>(NpgsqlTypes.NpgsqlRange<T>[] multirange1, NpgsqlTypes.NpgsqlRange<T>[] multirange2)` |
| L20-O-0075 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlMultirangeDbFunctionsExtensions.Contains<T>(System.Collections.Generic.List<NpgsqlTypes.NpgsqlRange<T>> multirange, T value)` |
| L20-O-0076 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlMultirangeDbFunctionsExtensions.Contains<T>(System.Collections.Generic.List<NpgsqlTypes.NpgsqlRange<T>> multirange1, NpgsqlTypes.NpgsqlRange<T> multirange2)` |
| L20-O-0077 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlMultirangeDbFunctionsExtensions.Contains<T>(System.Collections.Generic.List<NpgsqlTypes.NpgsqlRange<T>> multirange1, System.Collections.Generic.List<NpgsqlTypes.NpgsqlRange<T>> multirange2)` |
| L20-O-0078 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlMultirangeDbFunctionsExtensions.DoesNotExtendLeftOf<T>(NpgsqlTypes.NpgsqlRange<T>[] multirange, NpgsqlTypes.NpgsqlRange<T> range)` |
| L20-O-0079 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlMultirangeDbFunctionsExtensions.DoesNotExtendLeftOf<T>(NpgsqlTypes.NpgsqlRange<T>[] multirange1, NpgsqlTypes.NpgsqlRange<T>[] multirange2)` |
| L20-O-0080 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlMultirangeDbFunctionsExtensions.DoesNotExtendLeftOf<T>(System.Collections.Generic.List<NpgsqlTypes.NpgsqlRange<T>> multirange, NpgsqlTypes.NpgsqlRange<T> range)` |
| L20-O-0081 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlMultirangeDbFunctionsExtensions.DoesNotExtendLeftOf<T>(System.Collections.Generic.List<NpgsqlTypes.NpgsqlRange<T>> multirange1, System.Collections.Generic.List<NpgsqlTypes.NpgsqlRange<T>> multirange2)` |
| L20-O-0082 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlMultirangeDbFunctionsExtensions.DoesNotExtendRightOf<T>(NpgsqlTypes.NpgsqlRange<T>[] multirange, NpgsqlTypes.NpgsqlRange<T> range)` |
| L20-O-0083 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlMultirangeDbFunctionsExtensions.DoesNotExtendRightOf<T>(NpgsqlTypes.NpgsqlRange<T>[] multirange1, NpgsqlTypes.NpgsqlRange<T>[] multirange2)` |
| L20-O-0084 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlMultirangeDbFunctionsExtensions.DoesNotExtendRightOf<T>(System.Collections.Generic.List<NpgsqlTypes.NpgsqlRange<T>> multirange, NpgsqlTypes.NpgsqlRange<T> range)` |
| L20-O-0085 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlMultirangeDbFunctionsExtensions.DoesNotExtendRightOf<T>(System.Collections.Generic.List<NpgsqlTypes.NpgsqlRange<T>> multirange1, System.Collections.Generic.List<NpgsqlTypes.NpgsqlRange<T>> multirange2)` |
| L20-O-0086 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlMultirangeDbFunctionsExtensions.IsAdjacentTo<T>(NpgsqlTypes.NpgsqlRange<T>[] multirange, NpgsqlTypes.NpgsqlRange<T> range)` |
| L20-O-0087 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlMultirangeDbFunctionsExtensions.IsAdjacentTo<T>(NpgsqlTypes.NpgsqlRange<T>[] multirange1, NpgsqlTypes.NpgsqlRange<T>[] multirange2)` |
| L20-O-0088 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlMultirangeDbFunctionsExtensions.IsAdjacentTo<T>(System.Collections.Generic.List<NpgsqlTypes.NpgsqlRange<T>> multirange, NpgsqlTypes.NpgsqlRange<T> range)` |
| L20-O-0089 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlMultirangeDbFunctionsExtensions.IsAdjacentTo<T>(System.Collections.Generic.List<NpgsqlTypes.NpgsqlRange<T>> multirange1, System.Collections.Generic.List<NpgsqlTypes.NpgsqlRange<T>> multirange2)` |
| L20-O-0090 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlMultirangeDbFunctionsExtensions.IsStrictlyLeftOf<T>(NpgsqlTypes.NpgsqlRange<T>[] multirange, NpgsqlTypes.NpgsqlRange<T> range)` |
| L20-O-0091 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlMultirangeDbFunctionsExtensions.IsStrictlyLeftOf<T>(NpgsqlTypes.NpgsqlRange<T>[] multirange1, NpgsqlTypes.NpgsqlRange<T>[] multirange2)` |
| L20-O-0092 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlMultirangeDbFunctionsExtensions.IsStrictlyLeftOf<T>(System.Collections.Generic.List<NpgsqlTypes.NpgsqlRange<T>> multirange, NpgsqlTypes.NpgsqlRange<T> range)` |
| L20-O-0093 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlMultirangeDbFunctionsExtensions.IsStrictlyLeftOf<T>(System.Collections.Generic.List<NpgsqlTypes.NpgsqlRange<T>> multirange1, System.Collections.Generic.List<NpgsqlTypes.NpgsqlRange<T>> multirange2)` |
| L20-O-0094 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlMultirangeDbFunctionsExtensions.IsStrictlyRightOf<T>(NpgsqlTypes.NpgsqlRange<T>[] multirange, NpgsqlTypes.NpgsqlRange<T> range)` |
| L20-O-0095 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlMultirangeDbFunctionsExtensions.IsStrictlyRightOf<T>(NpgsqlTypes.NpgsqlRange<T>[] multirange1, NpgsqlTypes.NpgsqlRange<T>[] multirange2)` |
| L20-O-0096 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlMultirangeDbFunctionsExtensions.IsStrictlyRightOf<T>(System.Collections.Generic.List<NpgsqlTypes.NpgsqlRange<T>> multirange, NpgsqlTypes.NpgsqlRange<T> range)` |
| L20-O-0097 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlMultirangeDbFunctionsExtensions.IsStrictlyRightOf<T>(System.Collections.Generic.List<NpgsqlTypes.NpgsqlRange<T>> multirange1, System.Collections.Generic.List<NpgsqlTypes.NpgsqlRange<T>> multirange2)` |
| L20-O-0098 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlMultirangeDbFunctionsExtensions.Overlaps<T>(NpgsqlTypes.NpgsqlRange<T>[] multirange, NpgsqlTypes.NpgsqlRange<T> range)` |
| L20-O-0099 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlMultirangeDbFunctionsExtensions.Overlaps<T>(NpgsqlTypes.NpgsqlRange<T>[] multirange1, NpgsqlTypes.NpgsqlRange<T>[] multirange2)` |
| L20-O-0100 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlMultirangeDbFunctionsExtensions.Overlaps<T>(System.Collections.Generic.List<NpgsqlTypes.NpgsqlRange<T>> multirange, NpgsqlTypes.NpgsqlRange<T> range)` |
| L20-O-0101 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlMultirangeDbFunctionsExtensions.Overlaps<T>(System.Collections.Generic.List<NpgsqlTypes.NpgsqlRange<T>> multirange1, System.Collections.Generic.List<NpgsqlTypes.NpgsqlRange<T>> multirange2)` |
| L20-O-0102 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.ContainedBy(Microsoft.EntityFrameworkCore.DbFunctions _, (System.Net.IPAddress Address, System.Int32 Subnet) cidr, (System.Net.IPAddress Address, System.Int32 Subnet) other)` |
| L20-O-0103 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.ContainedBy(Microsoft.EntityFrameworkCore.DbFunctions _, NpgsqlTypes.NpgsqlInet inet, NpgsqlTypes.NpgsqlInet other)` |
| L20-O-0104 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.ContainedBy(Microsoft.EntityFrameworkCore.DbFunctions _, System.Net.IPAddress inet, (System.Net.IPAddress Address, System.Int32 Subnet) other)` |
| L20-O-0105 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.ContainedByOrEqual(Microsoft.EntityFrameworkCore.DbFunctions _, (System.Net.IPAddress Address, System.Int32 Subnet) cidr, (System.Net.IPAddress Address, System.Int32 Subnet) other)` |
| L20-O-0106 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.ContainedByOrEqual(Microsoft.EntityFrameworkCore.DbFunctions _, NpgsqlTypes.NpgsqlInet inet, NpgsqlTypes.NpgsqlInet other)` |
| L20-O-0107 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.ContainedByOrEqual(Microsoft.EntityFrameworkCore.DbFunctions _, System.Net.IPAddress inet, (System.Net.IPAddress Address, System.Int32 Subnet) other)` |
| L20-O-0108 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.Contains(Microsoft.EntityFrameworkCore.DbFunctions _, (System.Net.IPAddress Address, System.Int32 Subnet) cidr, (System.Net.IPAddress Address, System.Int32 Subnet) other)` |
| L20-O-0109 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.Contains(Microsoft.EntityFrameworkCore.DbFunctions _, (System.Net.IPAddress Address, System.Int32 Subnet) cidr, System.Net.IPAddress other)` |
| L20-O-0110 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.Contains(Microsoft.EntityFrameworkCore.DbFunctions _, NpgsqlTypes.NpgsqlInet inet, NpgsqlTypes.NpgsqlInet other)` |
| L20-O-0111 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.ContainsOrContainedBy(Microsoft.EntityFrameworkCore.DbFunctions _, (System.Net.IPAddress Address, System.Int32 Subnet) cidr, (System.Net.IPAddress Address, System.Int32 Subnet) other)` |
| L20-O-0112 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.ContainsOrContainedBy(Microsoft.EntityFrameworkCore.DbFunctions _, (System.Net.IPAddress Address, System.Int32 Subnet) cidr, System.Net.IPAddress other)` |
| L20-O-0113 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.ContainsOrContainedBy(Microsoft.EntityFrameworkCore.DbFunctions _, NpgsqlTypes.NpgsqlInet inet, NpgsqlTypes.NpgsqlInet other)` |
| L20-O-0114 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.ContainsOrContainedBy(Microsoft.EntityFrameworkCore.DbFunctions _, System.Net.IPAddress inet, (System.Net.IPAddress Address, System.Int32 Subnet) other)` |
| L20-O-0115 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.ContainsOrEqual(Microsoft.EntityFrameworkCore.DbFunctions _, (System.Net.IPAddress Address, System.Int32 Subnet) cidr, (System.Net.IPAddress Address, System.Int32 Subnet) other)` |
| L20-O-0116 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.ContainsOrEqual(Microsoft.EntityFrameworkCore.DbFunctions _, (System.Net.IPAddress Address, System.Int32 Subnet) cidr, System.Net.IPAddress other)` |
| L20-O-0117 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.ContainsOrEqual(Microsoft.EntityFrameworkCore.DbFunctions _, NpgsqlTypes.NpgsqlInet inet, NpgsqlTypes.NpgsqlInet other)` |
| L20-O-0118 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.GreaterThan(Microsoft.EntityFrameworkCore.DbFunctions _, (System.Net.IPAddress Address, System.Int32 Subnet) cidr, (System.Net.IPAddress Address, System.Int32 Subnet) other)` |
| L20-O-0119 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.GreaterThan(Microsoft.EntityFrameworkCore.DbFunctions _, NpgsqlTypes.NpgsqlInet inet, NpgsqlTypes.NpgsqlInet other)` |
| L20-O-0120 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.GreaterThan(Microsoft.EntityFrameworkCore.DbFunctions _, System.Net.NetworkInformation.PhysicalAddress macaddr, System.Net.NetworkInformation.PhysicalAddress other)` |
| L20-O-0121 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.GreaterThanOrEqual(Microsoft.EntityFrameworkCore.DbFunctions _, (System.Net.IPAddress Address, System.Int32 Subnet) cidr, (System.Net.IPAddress Address, System.Int32 Subnet) other)` |
| L20-O-0122 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.GreaterThanOrEqual(Microsoft.EntityFrameworkCore.DbFunctions _, NpgsqlTypes.NpgsqlInet inet, NpgsqlTypes.NpgsqlInet other)` |
| L20-O-0123 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.GreaterThanOrEqual(Microsoft.EntityFrameworkCore.DbFunctions _, System.Net.NetworkInformation.PhysicalAddress macaddr, System.Net.NetworkInformation.PhysicalAddress other)` |
| L20-O-0124 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.LessThan(Microsoft.EntityFrameworkCore.DbFunctions _, (System.Net.IPAddress Address, System.Int32 Subnet) cidr, (System.Net.IPAddress Address, System.Int32 Subnet) other)` |
| L20-O-0125 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.LessThan(Microsoft.EntityFrameworkCore.DbFunctions _, NpgsqlTypes.NpgsqlInet inet, NpgsqlTypes.NpgsqlInet other)` |
| L20-O-0126 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.LessThan(Microsoft.EntityFrameworkCore.DbFunctions _, System.Net.NetworkInformation.PhysicalAddress macaddr, System.Net.NetworkInformation.PhysicalAddress other)` |
| L20-O-0127 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.LessThanOrEqual(Microsoft.EntityFrameworkCore.DbFunctions _, (System.Net.IPAddress Address, System.Int32 Subnet) cidr, (System.Net.IPAddress Address, System.Int32 Subnet) other)` |
| L20-O-0128 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.LessThanOrEqual(Microsoft.EntityFrameworkCore.DbFunctions _, NpgsqlTypes.NpgsqlInet inet, NpgsqlTypes.NpgsqlInet other)` |
| L20-O-0129 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.LessThanOrEqual(Microsoft.EntityFrameworkCore.DbFunctions _, System.Net.NetworkInformation.PhysicalAddress macaddr, System.Net.NetworkInformation.PhysicalAddress other)` |
| L20-O-0130 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.SameFamily(Microsoft.EntityFrameworkCore.DbFunctions _, (System.Net.IPAddress Address, System.Int32 Subnet) cidr, (System.Net.IPAddress Address, System.Int32 Subnet) other)` |
| L20-O-0131 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.SameFamily(Microsoft.EntityFrameworkCore.DbFunctions _, NpgsqlTypes.NpgsqlInet inet, NpgsqlTypes.NpgsqlInet other)` |
| L20-O-0132 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlRangeDbFunctionsExtensions.ContainedBy<T>(NpgsqlTypes.NpgsqlRange<T> a, NpgsqlTypes.NpgsqlRange<T> b)` |
| L20-O-0133 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlRangeDbFunctionsExtensions.Contains<T>(NpgsqlTypes.NpgsqlRange<T> a, NpgsqlTypes.NpgsqlRange<T> b)` |
| L20-O-0134 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlRangeDbFunctionsExtensions.Contains<T>(NpgsqlTypes.NpgsqlRange<T> range, T value)` |
| L20-O-0135 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlRangeDbFunctionsExtensions.DoesNotExtendLeftOf<T>(NpgsqlTypes.NpgsqlRange<T> a, NpgsqlTypes.NpgsqlRange<T> b)` |
| L20-O-0136 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlRangeDbFunctionsExtensions.DoesNotExtendRightOf<T>(NpgsqlTypes.NpgsqlRange<T> a, NpgsqlTypes.NpgsqlRange<T> b)` |
| L20-O-0137 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlRangeDbFunctionsExtensions.IsAdjacentTo<T>(NpgsqlTypes.NpgsqlRange<T> a, NpgsqlTypes.NpgsqlRange<T> b)` |
| L20-O-0138 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlRangeDbFunctionsExtensions.IsStrictlyLeftOf<T>(NpgsqlTypes.NpgsqlRange<T> a, NpgsqlTypes.NpgsqlRange<T> b)` |
| L20-O-0139 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlRangeDbFunctionsExtensions.IsStrictlyRightOf<T>(NpgsqlTypes.NpgsqlRange<T> a, NpgsqlTypes.NpgsqlRange<T> b)` |
| L20-O-0140 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlRangeDbFunctionsExtensions.Overlaps<T>(NpgsqlTypes.NpgsqlRange<T> a, NpgsqlTypes.NpgsqlRange<T> b)` |
| L20-O-0141 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlTrigramsDbFunctionsExtensions.TrigramsAreNotStrictWordSimilar(Microsoft.EntityFrameworkCore.DbFunctions _, System.String source, System.String target)` |
| L20-O-0142 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlTrigramsDbFunctionsExtensions.TrigramsAreNotWordSimilar(Microsoft.EntityFrameworkCore.DbFunctions _, System.String source, System.String target)` |
| L20-O-0143 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlTrigramsDbFunctionsExtensions.TrigramsAreSimilar(Microsoft.EntityFrameworkCore.DbFunctions _, System.String source, System.String target)` |
| L20-O-0144 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlTrigramsDbFunctionsExtensions.TrigramsAreStrictWordSimilar(Microsoft.EntityFrameworkCore.DbFunctions _, System.String source, System.String target)` |
| L20-O-0145 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.NpgsqlTrigramsDbFunctionsExtensions.TrigramsAreWordSimilar(Microsoft.EntityFrameworkCore.DbFunctions _, System.String source, System.String target)` |
| L20-O-0146 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.Contains(Microsoft.EntityFrameworkCore.DbFunctions _, System.Object propertyReference, System.String searchCondition)` |
| L20-O-0147 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.Contains(Microsoft.EntityFrameworkCore.DbFunctions _, System.Object propertyReference, System.String searchCondition, System.Int32 languageTerm)` |
| L20-O-0148 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.FreeText(Microsoft.EntityFrameworkCore.DbFunctions _, System.Object propertyReference, System.String freeText)` |
| L20-O-0149 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.FreeText(Microsoft.EntityFrameworkCore.DbFunctions _, System.Object propertyReference, System.String freeText, System.Int32 languageTerm)` |
| L20-O-0150 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.IsDate(Microsoft.EntityFrameworkCore.DbFunctions _, System.String expression)` |
| L20-O-0151 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.IsNumeric(Microsoft.EntityFrameworkCore.DbFunctions _, System.String expression)` |
| L20-O-0152 | ProviderEF | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.SqliteDbFunctionsExtensions.Glob(Microsoft.EntityFrameworkCore.DbFunctions _, System.String matchExpression, System.String pattern)` |
| L20-O-0153 | ProviderEF | unresolved | `System.Boolean MySql.EntityFrameworkCore.Extensions.MySQLDbFunctionsExtensions.Like<T>(Microsoft.EntityFrameworkCore.DbFunctions _, T matchExpression, System.String pattern)` |
| L20-O-0154 | ProviderEF | unresolved | `System.Boolean MySql.EntityFrameworkCore.Extensions.MySQLDbFunctionsExtensions.Like<T>(Microsoft.EntityFrameworkCore.DbFunctions _, T matchExpression, System.String pattern, System.String? escapeCharacter)` |
| L20-O-0155 | ProviderEF | unresolved | `System.Boolean MySql.EntityFrameworkCore.Extensions.MySQLDbFunctionsExtensions.Match(Microsoft.EntityFrameworkCore.DbFunctions _, System.String[] properties, System.String pattern, MySql.EntityFrameworkCore.Extensions.MySQLMatchSearchMode searchMode)` |
| L20-O-0156 | Enumerable | unresolved | `System.Boolean System.Linq.Enumerable.All<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Boolean> predicate)` |
| L20-O-0157 | Enumerable | unresolved | `System.Boolean System.Linq.Enumerable.Any<TSource>(System.Collections.Generic.IEnumerable<TSource> source)` |
| L20-O-0158 | Enumerable | unresolved | `System.Boolean System.Linq.Enumerable.Any<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Boolean> predicate)` |
| L20-O-0159 | Enumerable | unresolved | `System.Boolean System.Linq.Enumerable.Contains<TSource>(System.Collections.Generic.IEnumerable<TSource> source, TSource value)` |
| L20-O-0160 | Enumerable | unresolved | `System.Boolean System.Linq.Enumerable.Contains<TSource>(System.Collections.Generic.IEnumerable<TSource> source, TSource value, System.Collections.Generic.IEqualityComparer<TSource>? comparer)` |
| L20-O-0161 | Enumerable | unresolved | `System.Boolean System.Linq.Enumerable.SequenceEqual<TSource>(System.Collections.Generic.IEnumerable<TSource> first, System.Collections.Generic.IEnumerable<TSource> second)` |
| L20-O-0162 | Enumerable | unresolved | `System.Boolean System.Linq.Enumerable.SequenceEqual<TSource>(System.Collections.Generic.IEnumerable<TSource> first, System.Collections.Generic.IEnumerable<TSource> second, System.Collections.Generic.IEqualityComparer<TSource>? comparer)` |
| L20-O-0163 | Enumerable | unresolved | `System.Boolean System.Linq.Enumerable.TryGetNonEnumeratedCount<TSource>(System.Collections.Generic.IEnumerable<TSource> source, out System.Int32 count)` |
| L20-O-0164 | Queryable | required | `System.Boolean System.Linq.Queryable.All<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Boolean>> predicate)` |
| L20-O-0165 | Queryable | required | `System.Boolean System.Linq.Queryable.Any<TSource>(System.Linq.IQueryable<TSource> source)` |
| L20-O-0166 | Queryable | required | `System.Boolean System.Linq.Queryable.Any<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Boolean>> predicate)` |
| L20-O-0167 | Queryable | required | `System.Boolean System.Linq.Queryable.Contains<TSource>(System.Linq.IQueryable<TSource> source, TSource item)` |
| L20-O-0168 | Queryable | required | `System.Boolean System.Linq.Queryable.Contains<TSource>(System.Linq.IQueryable<TSource> source, TSource item, System.Collections.Generic.IEqualityComparer<TSource>? comparer)` |
| L20-O-0169 | Queryable | unresolved | `System.Boolean System.Linq.Queryable.SequenceEqual<TSource>(System.Linq.IQueryable<TSource> source1, System.Collections.Generic.IEnumerable<TSource> source2)` |
| L20-O-0170 | Queryable | unresolved | `System.Boolean System.Linq.Queryable.SequenceEqual<TSource>(System.Linq.IQueryable<TSource> source1, System.Collections.Generic.IEnumerable<TSource> source2, System.Collections.Generic.IEqualityComparer<TSource>? comparer)` |
| L20-O-0171 | ProviderEF | unresolved | `System.Byte[] Microsoft.EntityFrameworkCore.SqliteDbFunctionsExtensions.Substr(Microsoft.EntityFrameworkCore.DbFunctions _, System.Byte[] bytes, System.Int32 startIndex)` |
| L20-O-0172 | ProviderEF | unresolved | `System.Byte[] Microsoft.EntityFrameworkCore.SqliteDbFunctionsExtensions.Substr(Microsoft.EntityFrameworkCore.DbFunctions _, System.Byte[] bytes, System.Int32 startIndex, System.Int32 length)` |
| L20-O-0173 | ProviderEF | unresolved | `System.Byte[]? Microsoft.EntityFrameworkCore.SqliteDbFunctionsExtensions.Unhex(Microsoft.EntityFrameworkCore.DbFunctions _, System.String value)` |
| L20-O-0174 | ProviderEF | unresolved | `System.Byte[]? Microsoft.EntityFrameworkCore.SqliteDbFunctionsExtensions.Unhex(Microsoft.EntityFrameworkCore.DbFunctions _, System.String value, System.String ignoreChars)` |
| L20-O-0175 | Enumerable | unresolved | `System.Collections.Generic.Dictionary<TKey, TElement> System.Linq.Enumerable.ToDictionary<TSource, TKey, TElement>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, TKey> keySelector, System.Func<TSource, TElement> elementSelector) where TKey : notnull` |
| L20-O-0176 | Enumerable | unresolved | `System.Collections.Generic.Dictionary<TKey, TElement> System.Linq.Enumerable.ToDictionary<TSource, TKey, TElement>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, TKey> keySelector, System.Func<TSource, TElement> elementSelector, System.Collections.Generic.IEqualityComparer<TKey>? comparer) where TKey : notnull` |
| L20-O-0177 | Enumerable | unresolved | `System.Collections.Generic.Dictionary<TKey, TSource> System.Linq.Enumerable.ToDictionary<TSource, TKey>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, TKey> keySelector) where TKey : notnull` |
| L20-O-0178 | Enumerable | unresolved | `System.Collections.Generic.Dictionary<TKey, TSource> System.Linq.Enumerable.ToDictionary<TSource, TKey>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, TKey> keySelector, System.Collections.Generic.IEqualityComparer<TKey>? comparer) where TKey : notnull` |
| L20-O-0179 | Enumerable | unresolved | `System.Collections.Generic.Dictionary<TKey, TValue> System.Linq.Enumerable.ToDictionary<TKey, TValue>(System.Collections.Generic.IEnumerable<(TKey Key, TValue Value)> source) where TKey : notnull` |
| L20-O-0180 | Enumerable | unresolved | `System.Collections.Generic.Dictionary<TKey, TValue> System.Linq.Enumerable.ToDictionary<TKey, TValue>(System.Collections.Generic.IEnumerable<(TKey Key, TValue Value)> source, System.Collections.Generic.IEqualityComparer<TKey>? comparer) where TKey : notnull` |
| L20-O-0181 | Enumerable | unresolved | `System.Collections.Generic.Dictionary<TKey, TValue> System.Linq.Enumerable.ToDictionary<TKey, TValue>(System.Collections.Generic.IEnumerable<System.Collections.Generic.KeyValuePair<TKey, TValue>> source) where TKey : notnull` |
| L20-O-0182 | Enumerable | unresolved | `System.Collections.Generic.Dictionary<TKey, TValue> System.Linq.Enumerable.ToDictionary<TKey, TValue>(System.Collections.Generic.IEnumerable<System.Collections.Generic.KeyValuePair<TKey, TValue>> source, System.Collections.Generic.IEqualityComparer<TKey>? comparer) where TKey : notnull` |
| L20-O-0183 | Enumerable | unresolved | `System.Collections.Generic.HashSet<TSource> System.Linq.Enumerable.ToHashSet<TSource>(System.Collections.Generic.IEnumerable<TSource> source)` |
| L20-O-0184 | Enumerable | unresolved | `System.Collections.Generic.HashSet<TSource> System.Linq.Enumerable.ToHashSet<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Collections.Generic.IEqualityComparer<TSource>? comparer)` |
| L20-O-0185 | EFCore | unresolved | `System.Collections.Generic.IAsyncEnumerable<TEntity> Microsoft.EntityFrameworkCore.DbSet<TEntity>.AsAsyncEnumerable()` |
| L20-O-0186 | EFCore | unresolved | `System.Collections.Generic.IAsyncEnumerable<TSource> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.AsAsyncEnumerable<TSource>(System.Linq.IQueryable<TSource> source)` |
| L20-O-0187 | EFCore | unresolved | `System.Collections.Generic.IAsyncEnumerator<TEntity> Microsoft.EntityFrameworkCore.DbSet<TEntity>.GetAsyncEnumerator(System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0188 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<(System.Int32 Index, TSource Item)> System.Linq.Enumerable.Index<TSource>(System.Collections.Generic.IEnumerable<TSource> source)` |
| L20-O-0189 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<(TFirst First, TSecond Second)> System.Linq.Enumerable.Zip<TFirst, TSecond>(System.Collections.Generic.IEnumerable<TFirst> first, System.Collections.Generic.IEnumerable<TSecond> second)` |
| L20-O-0190 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<(TFirst First, TSecond Second, TThird Third)> System.Linq.Enumerable.Zip<TFirst, TSecond, TThird>(System.Collections.Generic.IEnumerable<TFirst> first, System.Collections.Generic.IEnumerable<TSecond> second, System.Collections.Generic.IEnumerable<TThird> third)` |
| L20-O-0191 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<System.Collections.Generic.KeyValuePair<TKey, System.Int32>> System.Linq.Enumerable.CountBy<TSource, TKey>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, TKey> keySelector, System.Collections.Generic.IEqualityComparer<TKey>? keyComparer = null) where TKey : notnull` |
| L20-O-0192 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<System.Collections.Generic.KeyValuePair<TKey, TAccumulate>> System.Linq.Enumerable.AggregateBy<TSource, TKey, TAccumulate>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, TKey> keySelector, System.Func<TKey, TAccumulate> seedSelector, System.Func<TAccumulate, TSource, TAccumulate> func, System.Collections.Generic.IEqualityComparer<TKey>? keyComparer = null) where TKey : notnull` |
| L20-O-0193 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<System.Collections.Generic.KeyValuePair<TKey, TAccumulate>> System.Linq.Enumerable.AggregateBy<TSource, TKey, TAccumulate>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, TKey> keySelector, TAccumulate seed, System.Func<TAccumulate, TSource, TAccumulate> func, System.Collections.Generic.IEqualityComparer<TKey>? keyComparer = null) where TKey : notnull` |
| L20-O-0194 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<System.Int32> System.Linq.Enumerable.Range(System.Int32 start, System.Int32 count)` |
| L20-O-0195 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<System.Linq.IGrouping<TKey, TElement>> System.Linq.Enumerable.GroupBy<TSource, TKey, TElement>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, TKey> keySelector, System.Func<TSource, TElement> elementSelector)` |
| L20-O-0196 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<System.Linq.IGrouping<TKey, TElement>> System.Linq.Enumerable.GroupBy<TSource, TKey, TElement>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, TKey> keySelector, System.Func<TSource, TElement> elementSelector, System.Collections.Generic.IEqualityComparer<TKey>? comparer)` |
| L20-O-0197 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<System.Linq.IGrouping<TKey, TSource>> System.Linq.Enumerable.GroupBy<TSource, TKey>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, TKey> keySelector)` |
| L20-O-0198 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<System.Linq.IGrouping<TKey, TSource>> System.Linq.Enumerable.GroupBy<TSource, TKey>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, TKey> keySelector, System.Collections.Generic.IEqualityComparer<TKey>? comparer)` |
| L20-O-0199 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<T> System.Linq.Enumerable.InfiniteSequence<T>(T start, T step) where T : System.Numerics.IAdditionOperators<T, T, T>` |
| L20-O-0200 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<T> System.Linq.Enumerable.Sequence<T>(T start, T endInclusive, T step) where T : System.Numerics.INumber<T>` |
| L20-O-0201 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<TResult> System.Linq.Enumerable.Cast<TResult>(System.Collections.IEnumerable source)` |
| L20-O-0202 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<TResult> System.Linq.Enumerable.Empty<TResult>()` |
| L20-O-0203 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<TResult> System.Linq.Enumerable.GroupBy<TSource, TKey, TElement, TResult>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, TKey> keySelector, System.Func<TSource, TElement> elementSelector, System.Func<TKey, System.Collections.Generic.IEnumerable<TElement>, TResult> resultSelector)` |
| L20-O-0204 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<TResult> System.Linq.Enumerable.GroupBy<TSource, TKey, TElement, TResult>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, TKey> keySelector, System.Func<TSource, TElement> elementSelector, System.Func<TKey, System.Collections.Generic.IEnumerable<TElement>, TResult> resultSelector, System.Collections.Generic.IEqualityComparer<TKey>? comparer)` |
| L20-O-0205 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<TResult> System.Linq.Enumerable.GroupBy<TSource, TKey, TResult>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, TKey> keySelector, System.Func<TKey, System.Collections.Generic.IEnumerable<TSource>, TResult> resultSelector)` |
| L20-O-0206 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<TResult> System.Linq.Enumerable.GroupBy<TSource, TKey, TResult>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, TKey> keySelector, System.Func<TKey, System.Collections.Generic.IEnumerable<TSource>, TResult> resultSelector, System.Collections.Generic.IEqualityComparer<TKey>? comparer)` |
| L20-O-0207 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<TResult> System.Linq.Enumerable.GroupJoin<TOuter, TInner, TKey, TResult>(System.Collections.Generic.IEnumerable<TOuter> outer, System.Collections.Generic.IEnumerable<TInner> inner, System.Func<TOuter, TKey> outerKeySelector, System.Func<TInner, TKey> innerKeySelector, System.Func<TOuter, System.Collections.Generic.IEnumerable<TInner>, TResult> resultSelector)` |
| L20-O-0208 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<TResult> System.Linq.Enumerable.GroupJoin<TOuter, TInner, TKey, TResult>(System.Collections.Generic.IEnumerable<TOuter> outer, System.Collections.Generic.IEnumerable<TInner> inner, System.Func<TOuter, TKey> outerKeySelector, System.Func<TInner, TKey> innerKeySelector, System.Func<TOuter, System.Collections.Generic.IEnumerable<TInner>, TResult> resultSelector, System.Collections.Generic.IEqualityComparer<TKey>? comparer)` |
| L20-O-0209 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<TResult> System.Linq.Enumerable.Join<TOuter, TInner, TKey, TResult>(System.Collections.Generic.IEnumerable<TOuter> outer, System.Collections.Generic.IEnumerable<TInner> inner, System.Func<TOuter, TKey> outerKeySelector, System.Func<TInner, TKey> innerKeySelector, System.Func<TOuter, TInner, TResult> resultSelector)` |
| L20-O-0210 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<TResult> System.Linq.Enumerable.Join<TOuter, TInner, TKey, TResult>(System.Collections.Generic.IEnumerable<TOuter> outer, System.Collections.Generic.IEnumerable<TInner> inner, System.Func<TOuter, TKey> outerKeySelector, System.Func<TInner, TKey> innerKeySelector, System.Func<TOuter, TInner, TResult> resultSelector, System.Collections.Generic.IEqualityComparer<TKey>? comparer)` |
| L20-O-0211 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<TResult> System.Linq.Enumerable.LeftJoin<TOuter, TInner, TKey, TResult>(System.Collections.Generic.IEnumerable<TOuter> outer, System.Collections.Generic.IEnumerable<TInner> inner, System.Func<TOuter, TKey> outerKeySelector, System.Func<TInner, TKey> innerKeySelector, System.Func<TOuter, TInner?, TResult> resultSelector)` |
| L20-O-0212 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<TResult> System.Linq.Enumerable.LeftJoin<TOuter, TInner, TKey, TResult>(System.Collections.Generic.IEnumerable<TOuter> outer, System.Collections.Generic.IEnumerable<TInner> inner, System.Func<TOuter, TKey> outerKeySelector, System.Func<TInner, TKey> innerKeySelector, System.Func<TOuter, TInner?, TResult> resultSelector, System.Collections.Generic.IEqualityComparer<TKey>? comparer)` |
| L20-O-0213 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<TResult> System.Linq.Enumerable.OfType<TResult>(System.Collections.IEnumerable source)` |
| L20-O-0214 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<TResult> System.Linq.Enumerable.Repeat<TResult>(TResult element, System.Int32 count)` |
| L20-O-0215 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<TResult> System.Linq.Enumerable.RightJoin<TOuter, TInner, TKey, TResult>(System.Collections.Generic.IEnumerable<TOuter> outer, System.Collections.Generic.IEnumerable<TInner> inner, System.Func<TOuter, TKey> outerKeySelector, System.Func<TInner, TKey> innerKeySelector, System.Func<TOuter?, TInner, TResult> resultSelector)` |
| L20-O-0216 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<TResult> System.Linq.Enumerable.RightJoin<TOuter, TInner, TKey, TResult>(System.Collections.Generic.IEnumerable<TOuter> outer, System.Collections.Generic.IEnumerable<TInner> inner, System.Func<TOuter, TKey> outerKeySelector, System.Func<TInner, TKey> innerKeySelector, System.Func<TOuter?, TInner, TResult> resultSelector, System.Collections.Generic.IEqualityComparer<TKey>? comparer)` |
| L20-O-0217 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<TResult> System.Linq.Enumerable.Select<TSource, TResult>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Int32, TResult> selector)` |
| L20-O-0218 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<TResult> System.Linq.Enumerable.Select<TSource, TResult>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, TResult> selector)` |
| L20-O-0219 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<TResult> System.Linq.Enumerable.SelectMany<TSource, TCollection, TResult>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Collections.Generic.IEnumerable<TCollection>> collectionSelector, System.Func<TSource, TCollection, TResult> resultSelector)` |
| L20-O-0220 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<TResult> System.Linq.Enumerable.SelectMany<TSource, TCollection, TResult>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Int32, System.Collections.Generic.IEnumerable<TCollection>> collectionSelector, System.Func<TSource, TCollection, TResult> resultSelector)` |
| L20-O-0221 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<TResult> System.Linq.Enumerable.SelectMany<TSource, TResult>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Collections.Generic.IEnumerable<TResult>> selector)` |
| L20-O-0222 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<TResult> System.Linq.Enumerable.SelectMany<TSource, TResult>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Int32, System.Collections.Generic.IEnumerable<TResult>> selector)` |
| L20-O-0223 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<TResult> System.Linq.Enumerable.Zip<TFirst, TSecond, TResult>(System.Collections.Generic.IEnumerable<TFirst> first, System.Collections.Generic.IEnumerable<TSecond> second, System.Func<TFirst, TSecond, TResult> resultSelector)` |
| L20-O-0224 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<TSource> System.Linq.Enumerable.Append<TSource>(System.Collections.Generic.IEnumerable<TSource> source, TSource element)` |
| L20-O-0225 | Enumerable | required | `System.Collections.Generic.IEnumerable<TSource> System.Linq.Enumerable.AsEnumerable<TSource>(System.Collections.Generic.IEnumerable<TSource> source)` |
| L20-O-0226 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<TSource> System.Linq.Enumerable.Concat<TSource>(System.Collections.Generic.IEnumerable<TSource> first, System.Collections.Generic.IEnumerable<TSource> second)` |
| L20-O-0227 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<TSource> System.Linq.Enumerable.DefaultIfEmpty<TSource>(System.Collections.Generic.IEnumerable<TSource> source, TSource defaultValue)` |
| L20-O-0228 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<TSource> System.Linq.Enumerable.Distinct<TSource>(System.Collections.Generic.IEnumerable<TSource> source)` |
| L20-O-0229 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<TSource> System.Linq.Enumerable.Distinct<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Collections.Generic.IEqualityComparer<TSource>? comparer)` |
| L20-O-0230 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<TSource> System.Linq.Enumerable.DistinctBy<TSource, TKey>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, TKey> keySelector)` |
| L20-O-0231 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<TSource> System.Linq.Enumerable.DistinctBy<TSource, TKey>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, TKey> keySelector, System.Collections.Generic.IEqualityComparer<TKey>? comparer)` |
| L20-O-0232 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<TSource> System.Linq.Enumerable.Except<TSource>(System.Collections.Generic.IEnumerable<TSource> first, System.Collections.Generic.IEnumerable<TSource> second)` |
| L20-O-0233 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<TSource> System.Linq.Enumerable.Except<TSource>(System.Collections.Generic.IEnumerable<TSource> first, System.Collections.Generic.IEnumerable<TSource> second, System.Collections.Generic.IEqualityComparer<TSource>? comparer)` |
| L20-O-0234 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<TSource> System.Linq.Enumerable.ExceptBy<TSource, TKey>(System.Collections.Generic.IEnumerable<TSource> first, System.Collections.Generic.IEnumerable<TKey> second, System.Func<TSource, TKey> keySelector)` |
| L20-O-0235 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<TSource> System.Linq.Enumerable.ExceptBy<TSource, TKey>(System.Collections.Generic.IEnumerable<TSource> first, System.Collections.Generic.IEnumerable<TKey> second, System.Func<TSource, TKey> keySelector, System.Collections.Generic.IEqualityComparer<TKey>? comparer)` |
| L20-O-0236 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<TSource> System.Linq.Enumerable.Intersect<TSource>(System.Collections.Generic.IEnumerable<TSource> first, System.Collections.Generic.IEnumerable<TSource> second)` |
| L20-O-0237 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<TSource> System.Linq.Enumerable.Intersect<TSource>(System.Collections.Generic.IEnumerable<TSource> first, System.Collections.Generic.IEnumerable<TSource> second, System.Collections.Generic.IEqualityComparer<TSource>? comparer)` |
| L20-O-0238 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<TSource> System.Linq.Enumerable.IntersectBy<TSource, TKey>(System.Collections.Generic.IEnumerable<TSource> first, System.Collections.Generic.IEnumerable<TKey> second, System.Func<TSource, TKey> keySelector)` |
| L20-O-0239 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<TSource> System.Linq.Enumerable.IntersectBy<TSource, TKey>(System.Collections.Generic.IEnumerable<TSource> first, System.Collections.Generic.IEnumerable<TKey> second, System.Func<TSource, TKey> keySelector, System.Collections.Generic.IEqualityComparer<TKey>? comparer)` |
| L20-O-0240 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<TSource> System.Linq.Enumerable.Prepend<TSource>(System.Collections.Generic.IEnumerable<TSource> source, TSource element)` |
| L20-O-0241 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<TSource> System.Linq.Enumerable.Reverse<TSource>(System.Collections.Generic.IEnumerable<TSource> source)` |
| L20-O-0242 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<TSource> System.Linq.Enumerable.Reverse<TSource>(TSource[] source)` |
| L20-O-0243 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<TSource> System.Linq.Enumerable.Shuffle<TSource>(System.Collections.Generic.IEnumerable<TSource> source)` |
| L20-O-0244 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<TSource> System.Linq.Enumerable.Skip<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Int32 count)` |
| L20-O-0245 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<TSource> System.Linq.Enumerable.SkipLast<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Int32 count)` |
| L20-O-0246 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<TSource> System.Linq.Enumerable.SkipWhile<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Boolean> predicate)` |
| L20-O-0247 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<TSource> System.Linq.Enumerable.SkipWhile<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Int32, System.Boolean> predicate)` |
| L20-O-0248 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<TSource> System.Linq.Enumerable.Take<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Int32 count)` |
| L20-O-0249 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<TSource> System.Linq.Enumerable.Take<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Range range)` |
| L20-O-0250 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<TSource> System.Linq.Enumerable.TakeLast<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Int32 count)` |
| L20-O-0251 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<TSource> System.Linq.Enumerable.TakeWhile<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Boolean> predicate)` |
| L20-O-0252 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<TSource> System.Linq.Enumerable.TakeWhile<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Int32, System.Boolean> predicate)` |
| L20-O-0253 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<TSource> System.Linq.Enumerable.Union<TSource>(System.Collections.Generic.IEnumerable<TSource> first, System.Collections.Generic.IEnumerable<TSource> second)` |
| L20-O-0254 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<TSource> System.Linq.Enumerable.Union<TSource>(System.Collections.Generic.IEnumerable<TSource> first, System.Collections.Generic.IEnumerable<TSource> second, System.Collections.Generic.IEqualityComparer<TSource>? comparer)` |
| L20-O-0255 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<TSource> System.Linq.Enumerable.UnionBy<TSource, TKey>(System.Collections.Generic.IEnumerable<TSource> first, System.Collections.Generic.IEnumerable<TSource> second, System.Func<TSource, TKey> keySelector)` |
| L20-O-0256 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<TSource> System.Linq.Enumerable.UnionBy<TSource, TKey>(System.Collections.Generic.IEnumerable<TSource> first, System.Collections.Generic.IEnumerable<TSource> second, System.Func<TSource, TKey> keySelector, System.Collections.Generic.IEqualityComparer<TKey>? comparer)` |
| L20-O-0257 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<TSource> System.Linq.Enumerable.Where<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Boolean> predicate)` |
| L20-O-0258 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<TSource> System.Linq.Enumerable.Where<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Int32, System.Boolean> predicate)` |
| L20-O-0259 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<TSource?> System.Linq.Enumerable.DefaultIfEmpty<TSource>(System.Collections.Generic.IEnumerable<TSource> source)` |
| L20-O-0260 | Enumerable | unresolved | `System.Collections.Generic.IEnumerable<TSource[]> System.Linq.Enumerable.Chunk<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Int32 size)` |
| L20-O-0261 | ProviderEF | unresolved | `System.Collections.Generic.List<NpgsqlTypes.NpgsqlRange<T>> Microsoft.EntityFrameworkCore.NpgsqlMultirangeDbFunctionsExtensions.Except<T>(System.Collections.Generic.List<NpgsqlTypes.NpgsqlRange<T>> multirange1, System.Collections.Generic.List<NpgsqlTypes.NpgsqlRange<T>> multirange2)` |
| L20-O-0262 | ProviderEF | unresolved | `System.Collections.Generic.List<NpgsqlTypes.NpgsqlRange<T>> Microsoft.EntityFrameworkCore.NpgsqlMultirangeDbFunctionsExtensions.Intersect<T>(System.Collections.Generic.List<NpgsqlTypes.NpgsqlRange<T>> multirange1, System.Collections.Generic.List<NpgsqlTypes.NpgsqlRange<T>> multirange2)` |
| L20-O-0263 | ProviderEF | unresolved | `System.Collections.Generic.List<NpgsqlTypes.NpgsqlRange<T>> Microsoft.EntityFrameworkCore.NpgsqlMultirangeDbFunctionsExtensions.Union<T>(System.Collections.Generic.List<NpgsqlTypes.NpgsqlRange<T>> multirange1, System.Collections.Generic.List<NpgsqlTypes.NpgsqlRange<T>> multirange2)` |
| L20-O-0264 | Enumerable | unresolved | `System.Collections.Generic.List<TSource> System.Linq.Enumerable.ToList<TSource>(System.Collections.Generic.IEnumerable<TSource> source)` |
| L20-O-0265 | EFCore | unresolved | `System.Data.Common.DbCommand Microsoft.EntityFrameworkCore.RelationalQueryableExtensions.CreateDbCommand(System.Linq.IQueryable source)` |
| L20-O-0266 | ProviderEF | unresolved | `System.DateOnly Microsoft.EntityFrameworkCore.NpgsqlDbFunctionsExtensions.ToDate(Microsoft.EntityFrameworkCore.DbFunctions _, System.String value, System.String format)` |
| L20-O-0267 | ProviderEF | unresolved | `System.DateTime Microsoft.EntityFrameworkCore.NpgsqlDbFunctionsExtensions.ToTimestamp(Microsoft.EntityFrameworkCore.DbFunctions _, System.String value, System.String format)` |
| L20-O-0268 | ProviderEF | unresolved | `System.DateTime Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateFromParts(Microsoft.EntityFrameworkCore.DbFunctions _, System.Int32 year, System.Int32 month, System.Int32 day)` |
| L20-O-0269 | ProviderEF | unresolved | `System.DateTime Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateTime2FromParts(Microsoft.EntityFrameworkCore.DbFunctions _, System.Int32 year, System.Int32 month, System.Int32 day, System.Int32 hour, System.Int32 minute, System.Int32 second, System.Int32 fractions, System.Int32 precision)` |
| L20-O-0270 | ProviderEF | unresolved | `System.DateTime Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateTimeFromParts(Microsoft.EntityFrameworkCore.DbFunctions _, System.Int32 year, System.Int32 month, System.Int32 day, System.Int32 hour, System.Int32 minute, System.Int32 second, System.Int32 millisecond)` |
| L20-O-0271 | ProviderEF | unresolved | `System.DateTime Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.SmallDateTimeFromParts(Microsoft.EntityFrameworkCore.DbFunctions _, System.Int32 year, System.Int32 month, System.Int32 day, System.Int32 hour, System.Int32 minute)` |
| L20-O-0272 | ProviderEF | unresolved | `System.DateTimeOffset Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.AtTimeZone(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTime dateTime, System.String timeZone)` |
| L20-O-0273 | ProviderEF | unresolved | `System.DateTimeOffset Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.AtTimeZone(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTimeOffset dateTimeOffset, System.String timeZone)` |
| L20-O-0274 | ProviderEF | unresolved | `System.DateTimeOffset Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateTimeOffsetFromParts(Microsoft.EntityFrameworkCore.DbFunctions _, System.Int32 year, System.Int32 month, System.Int32 day, System.Int32 hour, System.Int32 minute, System.Int32 second, System.Int32 fractions, System.Int32 hourOffset, System.Int32 minuteOffset, System.Int32 precision)` |
| L20-O-0275 | Enumerable | unresolved | `System.Decimal System.Linq.Enumerable.Average(System.Collections.Generic.IEnumerable<System.Decimal> source)` |
| L20-O-0276 | Enumerable | unresolved | `System.Decimal System.Linq.Enumerable.Average<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Decimal> selector)` |
| L20-O-0277 | Enumerable | unresolved | `System.Decimal System.Linq.Enumerable.Max(System.Collections.Generic.IEnumerable<System.Decimal> source)` |
| L20-O-0278 | Enumerable | unresolved | `System.Decimal System.Linq.Enumerable.Max<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Decimal> selector)` |
| L20-O-0279 | Enumerable | unresolved | `System.Decimal System.Linq.Enumerable.Min(System.Collections.Generic.IEnumerable<System.Decimal> source)` |
| L20-O-0280 | Enumerable | unresolved | `System.Decimal System.Linq.Enumerable.Min<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Decimal> selector)` |
| L20-O-0281 | Enumerable | unresolved | `System.Decimal System.Linq.Enumerable.Sum(System.Collections.Generic.IEnumerable<System.Decimal> source)` |
| L20-O-0282 | Enumerable | unresolved | `System.Decimal System.Linq.Enumerable.Sum<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Decimal> selector)` |
| L20-O-0283 | Queryable | required | `System.Decimal System.Linq.Queryable.Average(System.Linq.IQueryable<System.Decimal> source)` |
| L20-O-0284 | Queryable | required | `System.Decimal System.Linq.Queryable.Average<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Decimal>> selector)` |
| L20-O-0285 | Queryable | required | `System.Decimal System.Linq.Queryable.Sum(System.Linq.IQueryable<System.Decimal> source)` |
| L20-O-0286 | Queryable | required | `System.Decimal System.Linq.Queryable.Sum<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Decimal>> selector)` |
| L20-O-0287 | Enumerable | unresolved | `System.Decimal? System.Linq.Enumerable.Average(System.Collections.Generic.IEnumerable<System.Decimal?> source)` |
| L20-O-0288 | Enumerable | unresolved | `System.Decimal? System.Linq.Enumerable.Average<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Decimal?> selector)` |
| L20-O-0289 | Enumerable | unresolved | `System.Decimal? System.Linq.Enumerable.Max(System.Collections.Generic.IEnumerable<System.Decimal?> source)` |
| L20-O-0290 | Enumerable | unresolved | `System.Decimal? System.Linq.Enumerable.Max<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Decimal?> selector)` |
| L20-O-0291 | Enumerable | unresolved | `System.Decimal? System.Linq.Enumerable.Min(System.Collections.Generic.IEnumerable<System.Decimal?> source)` |
| L20-O-0292 | Enumerable | unresolved | `System.Decimal? System.Linq.Enumerable.Min<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Decimal?> selector)` |
| L20-O-0293 | Enumerable | unresolved | `System.Decimal? System.Linq.Enumerable.Sum(System.Collections.Generic.IEnumerable<System.Decimal?> source)` |
| L20-O-0294 | Enumerable | unresolved | `System.Decimal? System.Linq.Enumerable.Sum<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Decimal?> selector)` |
| L20-O-0295 | Queryable | required | `System.Decimal? System.Linq.Queryable.Average(System.Linq.IQueryable<System.Decimal?> source)` |
| L20-O-0296 | Queryable | required | `System.Decimal? System.Linq.Queryable.Average<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Decimal?>> selector)` |
| L20-O-0297 | Queryable | required | `System.Decimal? System.Linq.Queryable.Sum(System.Linq.IQueryable<System.Decimal?> source)` |
| L20-O-0298 | Queryable | required | `System.Decimal? System.Linq.Queryable.Sum<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Decimal?>> selector)` |
| L20-O-0299 | ProviderEF | unresolved | `System.Double Microsoft.EntityFrameworkCore.NpgsqlCubeDbFunctionsExtensions.Distance(NpgsqlTypes.NpgsqlCube cube, NpgsqlTypes.NpgsqlCube other)` |
| L20-O-0300 | ProviderEF | unresolved | `System.Double Microsoft.EntityFrameworkCore.NpgsqlCubeDbFunctionsExtensions.DistanceChebyshev(NpgsqlTypes.NpgsqlCube cube, NpgsqlTypes.NpgsqlCube other)` |
| L20-O-0301 | ProviderEF | unresolved | `System.Double Microsoft.EntityFrameworkCore.NpgsqlCubeDbFunctionsExtensions.DistanceTaxicab(NpgsqlTypes.NpgsqlCube cube, NpgsqlTypes.NpgsqlCube other)` |
| L20-O-0302 | ProviderEF | unresolved | `System.Double Microsoft.EntityFrameworkCore.NpgsqlCubeDbFunctionsExtensions.NthCoordinate(NpgsqlTypes.NpgsqlCube cube, System.Int32 index)` |
| L20-O-0303 | ProviderEF | unresolved | `System.Double Microsoft.EntityFrameworkCore.NpgsqlCubeDbFunctionsExtensions.NthCoordinateKnn(NpgsqlTypes.NpgsqlCube cube, System.Int32 index)` |
| L20-O-0304 | ProviderEF | unresolved | `System.Double Microsoft.EntityFrameworkCore.NpgsqlTrigramsDbFunctionsExtensions.TrigramsSimilarity(Microsoft.EntityFrameworkCore.DbFunctions _, System.String source, System.String target)` |
| L20-O-0305 | ProviderEF | unresolved | `System.Double Microsoft.EntityFrameworkCore.NpgsqlTrigramsDbFunctionsExtensions.TrigramsSimilarityDistance(Microsoft.EntityFrameworkCore.DbFunctions _, System.String source, System.String target)` |
| L20-O-0306 | ProviderEF | unresolved | `System.Double Microsoft.EntityFrameworkCore.NpgsqlTrigramsDbFunctionsExtensions.TrigramsStrictWordSimilarity(Microsoft.EntityFrameworkCore.DbFunctions _, System.String source, System.String target)` |
| L20-O-0307 | ProviderEF | unresolved | `System.Double Microsoft.EntityFrameworkCore.NpgsqlTrigramsDbFunctionsExtensions.TrigramsStrictWordSimilarityDistance(Microsoft.EntityFrameworkCore.DbFunctions _, System.String source, System.String target)` |
| L20-O-0308 | ProviderEF | unresolved | `System.Double Microsoft.EntityFrameworkCore.NpgsqlTrigramsDbFunctionsExtensions.TrigramsStrictWordSimilarityDistanceInverted(Microsoft.EntityFrameworkCore.DbFunctions _, System.String source, System.String target)` |
| L20-O-0309 | ProviderEF | unresolved | `System.Double Microsoft.EntityFrameworkCore.NpgsqlTrigramsDbFunctionsExtensions.TrigramsWordSimilarity(Microsoft.EntityFrameworkCore.DbFunctions _, System.String source, System.String target)` |
| L20-O-0310 | ProviderEF | unresolved | `System.Double Microsoft.EntityFrameworkCore.NpgsqlTrigramsDbFunctionsExtensions.TrigramsWordSimilarityDistance(Microsoft.EntityFrameworkCore.DbFunctions _, System.String source, System.String target)` |
| L20-O-0311 | ProviderEF | unresolved | `System.Double Microsoft.EntityFrameworkCore.NpgsqlTrigramsDbFunctionsExtensions.TrigramsWordSimilarityDistanceInverted(Microsoft.EntityFrameworkCore.DbFunctions _, System.String source, System.String target)` |
| L20-O-0312 | ProviderEF | unresolved | `System.Double Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.VectorDistance<T>(Microsoft.EntityFrameworkCore.DbFunctions _, System.String distanceMetric, Microsoft.Data.SqlTypes.SqlVector<T> vector1, Microsoft.Data.SqlTypes.SqlVector<T> vector2) where T : unmanaged` |
| L20-O-0313 | Enumerable | unresolved | `System.Double System.Linq.Enumerable.Average(System.Collections.Generic.IEnumerable<System.Double> source)` |
| L20-O-0314 | Enumerable | unresolved | `System.Double System.Linq.Enumerable.Average(System.Collections.Generic.IEnumerable<System.Int32> source)` |
| L20-O-0315 | Enumerable | unresolved | `System.Double System.Linq.Enumerable.Average(System.Collections.Generic.IEnumerable<System.Int64> source)` |
| L20-O-0316 | Enumerable | unresolved | `System.Double System.Linq.Enumerable.Average<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Double> selector)` |
| L20-O-0317 | Enumerable | unresolved | `System.Double System.Linq.Enumerable.Average<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Int32> selector)` |
| L20-O-0318 | Enumerable | unresolved | `System.Double System.Linq.Enumerable.Average<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Int64> selector)` |
| L20-O-0319 | Enumerable | unresolved | `System.Double System.Linq.Enumerable.Max(System.Collections.Generic.IEnumerable<System.Double> source)` |
| L20-O-0320 | Enumerable | unresolved | `System.Double System.Linq.Enumerable.Max<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Double> selector)` |
| L20-O-0321 | Enumerable | unresolved | `System.Double System.Linq.Enumerable.Min(System.Collections.Generic.IEnumerable<System.Double> source)` |
| L20-O-0322 | Enumerable | unresolved | `System.Double System.Linq.Enumerable.Min<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Double> selector)` |
| L20-O-0323 | Enumerable | unresolved | `System.Double System.Linq.Enumerable.Sum(System.Collections.Generic.IEnumerable<System.Double> source)` |
| L20-O-0324 | Enumerable | unresolved | `System.Double System.Linq.Enumerable.Sum<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Double> selector)` |
| L20-O-0325 | Queryable | required | `System.Double System.Linq.Queryable.Average(System.Linq.IQueryable<System.Double> source)` |
| L20-O-0326 | Queryable | required | `System.Double System.Linq.Queryable.Average(System.Linq.IQueryable<System.Int32> source)` |
| L20-O-0327 | Queryable | required | `System.Double System.Linq.Queryable.Average(System.Linq.IQueryable<System.Int64> source)` |
| L20-O-0328 | Queryable | required | `System.Double System.Linq.Queryable.Average<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Double>> selector)` |
| L20-O-0329 | Queryable | required | `System.Double System.Linq.Queryable.Average<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Int32>> selector)` |
| L20-O-0330 | Queryable | required | `System.Double System.Linq.Queryable.Average<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Int64>> selector)` |
| L20-O-0331 | Queryable | required | `System.Double System.Linq.Queryable.Sum(System.Linq.IQueryable<System.Double> source)` |
| L20-O-0332 | Queryable | required | `System.Double System.Linq.Queryable.Sum<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Double>> selector)` |
| L20-O-0333 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.NpgsqlAggregateDbFunctionsExtensions.Correlation(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<(System.Double, System.Double)> values)` |
| L20-O-0334 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.NpgsqlAggregateDbFunctionsExtensions.CovariancePopulation(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<(System.Double, System.Double)> values)` |
| L20-O-0335 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.NpgsqlAggregateDbFunctionsExtensions.CovarianceSample(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<(System.Double, System.Double)> values)` |
| L20-O-0336 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.NpgsqlAggregateDbFunctionsExtensions.RegrAverageX(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<(System.Double, System.Double)> values)` |
| L20-O-0337 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.NpgsqlAggregateDbFunctionsExtensions.RegrAverageY(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<(System.Double, System.Double)> values)` |
| L20-O-0338 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.NpgsqlAggregateDbFunctionsExtensions.RegrIntercept(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<(System.Double, System.Double)> values)` |
| L20-O-0339 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.NpgsqlAggregateDbFunctionsExtensions.RegrR2(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<(System.Double, System.Double)> values)` |
| L20-O-0340 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.NpgsqlAggregateDbFunctionsExtensions.RegrSXX(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<(System.Double, System.Double)> values)` |
| L20-O-0341 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.NpgsqlAggregateDbFunctionsExtensions.RegrSXY(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<(System.Double, System.Double)> values)` |
| L20-O-0342 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.NpgsqlAggregateDbFunctionsExtensions.RegrSlope(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<(System.Double, System.Double)> values)` |
| L20-O-0343 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.NpgsqlAggregateDbFunctionsExtensions.StandardDeviationPopulation(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<System.Byte> values)` |
| L20-O-0344 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.NpgsqlAggregateDbFunctionsExtensions.StandardDeviationPopulation(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<System.Decimal> values)` |
| L20-O-0345 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.NpgsqlAggregateDbFunctionsExtensions.StandardDeviationPopulation(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<System.Double> values)` |
| L20-O-0346 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.NpgsqlAggregateDbFunctionsExtensions.StandardDeviationPopulation(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<System.Int16> values)` |
| L20-O-0347 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.NpgsqlAggregateDbFunctionsExtensions.StandardDeviationPopulation(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<System.Int32> values)` |
| L20-O-0348 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.NpgsqlAggregateDbFunctionsExtensions.StandardDeviationPopulation(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<System.Int64> values)` |
| L20-O-0349 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.NpgsqlAggregateDbFunctionsExtensions.StandardDeviationPopulation(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<System.Single> values)` |
| L20-O-0350 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.NpgsqlAggregateDbFunctionsExtensions.StandardDeviationSample(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<System.Byte> values)` |
| L20-O-0351 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.NpgsqlAggregateDbFunctionsExtensions.StandardDeviationSample(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<System.Decimal> values)` |
| L20-O-0352 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.NpgsqlAggregateDbFunctionsExtensions.StandardDeviationSample(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<System.Double> values)` |
| L20-O-0353 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.NpgsqlAggregateDbFunctionsExtensions.StandardDeviationSample(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<System.Int16> values)` |
| L20-O-0354 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.NpgsqlAggregateDbFunctionsExtensions.StandardDeviationSample(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<System.Int32> values)` |
| L20-O-0355 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.NpgsqlAggregateDbFunctionsExtensions.StandardDeviationSample(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<System.Int64> values)` |
| L20-O-0356 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.NpgsqlAggregateDbFunctionsExtensions.StandardDeviationSample(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<System.Single> values)` |
| L20-O-0357 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.NpgsqlAggregateDbFunctionsExtensions.VariancePopulation(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<System.Byte> values)` |
| L20-O-0358 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.NpgsqlAggregateDbFunctionsExtensions.VariancePopulation(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<System.Decimal> values)` |
| L20-O-0359 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.NpgsqlAggregateDbFunctionsExtensions.VariancePopulation(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<System.Double> values)` |
| L20-O-0360 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.NpgsqlAggregateDbFunctionsExtensions.VariancePopulation(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<System.Int16> values)` |
| L20-O-0361 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.NpgsqlAggregateDbFunctionsExtensions.VariancePopulation(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<System.Int32> values)` |
| L20-O-0362 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.NpgsqlAggregateDbFunctionsExtensions.VariancePopulation(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<System.Int64> values)` |
| L20-O-0363 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.NpgsqlAggregateDbFunctionsExtensions.VariancePopulation(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<System.Single> values)` |
| L20-O-0364 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.NpgsqlAggregateDbFunctionsExtensions.VarianceSample(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<System.Byte> values)` |
| L20-O-0365 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.NpgsqlAggregateDbFunctionsExtensions.VarianceSample(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<System.Decimal> values)` |
| L20-O-0366 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.NpgsqlAggregateDbFunctionsExtensions.VarianceSample(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<System.Double> values)` |
| L20-O-0367 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.NpgsqlAggregateDbFunctionsExtensions.VarianceSample(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<System.Int16> values)` |
| L20-O-0368 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.NpgsqlAggregateDbFunctionsExtensions.VarianceSample(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<System.Int32> values)` |
| L20-O-0369 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.NpgsqlAggregateDbFunctionsExtensions.VarianceSample(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<System.Int64> values)` |
| L20-O-0370 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.NpgsqlAggregateDbFunctionsExtensions.VarianceSample(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<System.Single> values)` |
| L20-O-0371 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.StandardDeviationPopulation(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<System.Byte> values)` |
| L20-O-0372 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.StandardDeviationPopulation(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<System.Decimal> values)` |
| L20-O-0373 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.StandardDeviationPopulation(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<System.Double> values)` |
| L20-O-0374 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.StandardDeviationPopulation(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<System.Int16> values)` |
| L20-O-0375 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.StandardDeviationPopulation(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<System.Int32> values)` |
| L20-O-0376 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.StandardDeviationPopulation(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<System.Int64> values)` |
| L20-O-0377 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.StandardDeviationPopulation(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<System.Single> values)` |
| L20-O-0378 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.StandardDeviationSample(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<System.Byte> values)` |
| L20-O-0379 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.StandardDeviationSample(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<System.Decimal> values)` |
| L20-O-0380 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.StandardDeviationSample(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<System.Double> values)` |
| L20-O-0381 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.StandardDeviationSample(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<System.Int16> values)` |
| L20-O-0382 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.StandardDeviationSample(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<System.Int32> values)` |
| L20-O-0383 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.StandardDeviationSample(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<System.Int64> values)` |
| L20-O-0384 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.StandardDeviationSample(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<System.Single> values)` |
| L20-O-0385 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.VariancePopulation(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<System.Byte> values)` |
| L20-O-0386 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.VariancePopulation(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<System.Decimal> values)` |
| L20-O-0387 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.VariancePopulation(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<System.Double> values)` |
| L20-O-0388 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.VariancePopulation(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<System.Int16> values)` |
| L20-O-0389 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.VariancePopulation(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<System.Int32> values)` |
| L20-O-0390 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.VariancePopulation(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<System.Int64> values)` |
| L20-O-0391 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.VariancePopulation(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<System.Single> values)` |
| L20-O-0392 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.VarianceSample(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<System.Byte> values)` |
| L20-O-0393 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.VarianceSample(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<System.Decimal> values)` |
| L20-O-0394 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.VarianceSample(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<System.Double> values)` |
| L20-O-0395 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.VarianceSample(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<System.Int16> values)` |
| L20-O-0396 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.VarianceSample(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<System.Int32> values)` |
| L20-O-0397 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.VarianceSample(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<System.Int64> values)` |
| L20-O-0398 | ProviderEF | unresolved | `System.Double? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.VarianceSample(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<System.Single> values)` |
| L20-O-0399 | Enumerable | unresolved | `System.Double? System.Linq.Enumerable.Average(System.Collections.Generic.IEnumerable<System.Double?> source)` |
| L20-O-0400 | Enumerable | unresolved | `System.Double? System.Linq.Enumerable.Average(System.Collections.Generic.IEnumerable<System.Int32?> source)` |
| L20-O-0401 | Enumerable | unresolved | `System.Double? System.Linq.Enumerable.Average(System.Collections.Generic.IEnumerable<System.Int64?> source)` |
| L20-O-0402 | Enumerable | unresolved | `System.Double? System.Linq.Enumerable.Average<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Double?> selector)` |
| L20-O-0403 | Enumerable | unresolved | `System.Double? System.Linq.Enumerable.Average<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Int32?> selector)` |
| L20-O-0404 | Enumerable | unresolved | `System.Double? System.Linq.Enumerable.Average<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Int64?> selector)` |
| L20-O-0405 | Enumerable | unresolved | `System.Double? System.Linq.Enumerable.Max(System.Collections.Generic.IEnumerable<System.Double?> source)` |
| L20-O-0406 | Enumerable | unresolved | `System.Double? System.Linq.Enumerable.Max<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Double?> selector)` |
| L20-O-0407 | Enumerable | unresolved | `System.Double? System.Linq.Enumerable.Min(System.Collections.Generic.IEnumerable<System.Double?> source)` |
| L20-O-0408 | Enumerable | unresolved | `System.Double? System.Linq.Enumerable.Min<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Double?> selector)` |
| L20-O-0409 | Enumerable | unresolved | `System.Double? System.Linq.Enumerable.Sum(System.Collections.Generic.IEnumerable<System.Double?> source)` |
| L20-O-0410 | Enumerable | unresolved | `System.Double? System.Linq.Enumerable.Sum<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Double?> selector)` |
| L20-O-0411 | Queryable | required | `System.Double? System.Linq.Queryable.Average(System.Linq.IQueryable<System.Double?> source)` |
| L20-O-0412 | Queryable | required | `System.Double? System.Linq.Queryable.Average(System.Linq.IQueryable<System.Int32?> source)` |
| L20-O-0413 | Queryable | required | `System.Double? System.Linq.Queryable.Average(System.Linq.IQueryable<System.Int64?> source)` |
| L20-O-0414 | Queryable | required | `System.Double? System.Linq.Queryable.Average<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Double?>> selector)` |
| L20-O-0415 | Queryable | required | `System.Double? System.Linq.Queryable.Average<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Int32?>> selector)` |
| L20-O-0416 | Queryable | required | `System.Double? System.Linq.Queryable.Average<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Int64?>> selector)` |
| L20-O-0417 | Queryable | required | `System.Double? System.Linq.Queryable.Sum(System.Linq.IQueryable<System.Double?> source)` |
| L20-O-0418 | Queryable | required | `System.Double? System.Linq.Queryable.Sum<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Double?>> selector)` |
| L20-O-0419 | EFCore | out-of-scope | `System.Func<TContext, System.Collections.Generic.IAsyncEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TResult, TProperty>(System.Linq.Expressions.Expression<System.Func<TContext, Microsoft.EntityFrameworkCore.Query.IIncludableQueryable<TResult, TProperty>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0420 | EFCore | out-of-scope | `System.Func<TContext, System.Collections.Generic.IAsyncEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, Microsoft.EntityFrameworkCore.DbSet<TResult>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext where TResult : class` |
| L20-O-0421 | EFCore | out-of-scope | `System.Func<TContext, System.Collections.Generic.IAsyncEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, System.Linq.IQueryable<TResult>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0422 | EFCore | out-of-scope | `System.Func<TContext, System.Collections.Generic.IEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileQuery<TContext, TResult, TProperty>(System.Linq.Expressions.Expression<System.Func<TContext, Microsoft.EntityFrameworkCore.Query.IIncludableQueryable<TResult, TProperty>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0423 | EFCore | out-of-scope | `System.Func<TContext, System.Collections.Generic.IEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileQuery<TContext, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, Microsoft.EntityFrameworkCore.DbSet<TResult>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext where TResult : class` |
| L20-O-0424 | EFCore | out-of-scope | `System.Func<TContext, System.Collections.Generic.IEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileQuery<TContext, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, System.Linq.IQueryable<TResult>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0425 | EFCore | out-of-scope | `System.Func<TContext, System.Threading.CancellationToken, System.Threading.Tasks.Task<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, System.Threading.CancellationToken, TResult>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0426 | EFCore | out-of-scope | `System.Func<TContext, System.Threading.Tasks.Task<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TResult>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0427 | EFCore | out-of-scope | `System.Func<TContext, TParam1, System.Collections.Generic.IAsyncEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TParam1, TResult, TProperty>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, Microsoft.EntityFrameworkCore.Query.IIncludableQueryable<TResult, TProperty>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0428 | EFCore | out-of-scope | `System.Func<TContext, TParam1, System.Collections.Generic.IAsyncEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TParam1, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, System.Linq.IQueryable<TResult>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0429 | EFCore | out-of-scope | `System.Func<TContext, TParam1, System.Collections.Generic.IEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileQuery<TContext, TParam1, TResult, TProperty>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, Microsoft.EntityFrameworkCore.Query.IIncludableQueryable<TResult, TProperty>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0430 | EFCore | out-of-scope | `System.Func<TContext, TParam1, System.Collections.Generic.IEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileQuery<TContext, TParam1, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, System.Linq.IQueryable<TResult>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0431 | EFCore | out-of-scope | `System.Func<TContext, TParam1, System.Threading.CancellationToken, System.Threading.Tasks.Task<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TParam1, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, System.Threading.CancellationToken, TResult>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0432 | EFCore | out-of-scope | `System.Func<TContext, TParam1, System.Threading.Tasks.Task<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TParam1, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TResult>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0433 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, System.Collections.Generic.IAsyncEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TParam1, TParam2, TResult, TProperty>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, Microsoft.EntityFrameworkCore.Query.IIncludableQueryable<TResult, TProperty>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0434 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, System.Collections.Generic.IAsyncEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TParam1, TParam2, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, System.Linq.IQueryable<TResult>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0435 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, System.Collections.Generic.IEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileQuery<TContext, TParam1, TParam2, TResult, TProperty>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, Microsoft.EntityFrameworkCore.Query.IIncludableQueryable<TResult, TProperty>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0436 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, System.Collections.Generic.IEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileQuery<TContext, TParam1, TParam2, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, System.Linq.IQueryable<TResult>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0437 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, System.Threading.CancellationToken, System.Threading.Tasks.Task<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TParam1, TParam2, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, System.Threading.CancellationToken, TResult>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0438 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, System.Threading.Tasks.Task<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TParam1, TParam2, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TResult>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0439 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, System.Collections.Generic.IAsyncEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TParam1, TParam2, TParam3, TResult, TProperty>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, Microsoft.EntityFrameworkCore.Query.IIncludableQueryable<TResult, TProperty>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0440 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, System.Collections.Generic.IAsyncEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TParam1, TParam2, TParam3, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, System.Linq.IQueryable<TResult>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0441 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, System.Collections.Generic.IEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileQuery<TContext, TParam1, TParam2, TParam3, TResult, TProperty>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, Microsoft.EntityFrameworkCore.Query.IIncludableQueryable<TResult, TProperty>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0442 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, System.Collections.Generic.IEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileQuery<TContext, TParam1, TParam2, TParam3, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, System.Linq.IQueryable<TResult>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0443 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, System.Threading.CancellationToken, System.Threading.Tasks.Task<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TParam1, TParam2, TParam3, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, System.Threading.CancellationToken, TResult>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0444 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, System.Threading.Tasks.Task<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TParam1, TParam2, TParam3, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TResult>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0445 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, System.Collections.Generic.IAsyncEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TParam1, TParam2, TParam3, TParam4, TResult, TProperty>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, Microsoft.EntityFrameworkCore.Query.IIncludableQueryable<TResult, TProperty>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0446 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, System.Collections.Generic.IAsyncEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TParam1, TParam2, TParam3, TParam4, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, System.Linq.IQueryable<TResult>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0447 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, System.Collections.Generic.IEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileQuery<TContext, TParam1, TParam2, TParam3, TParam4, TResult, TProperty>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, Microsoft.EntityFrameworkCore.Query.IIncludableQueryable<TResult, TProperty>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0448 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, System.Collections.Generic.IEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileQuery<TContext, TParam1, TParam2, TParam3, TParam4, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, System.Linq.IQueryable<TResult>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0449 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, System.Threading.CancellationToken, System.Threading.Tasks.Task<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TParam1, TParam2, TParam3, TParam4, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, System.Threading.CancellationToken, TResult>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0450 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, System.Threading.Tasks.Task<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TParam1, TParam2, TParam3, TParam4, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TResult>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0451 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, System.Collections.Generic.IAsyncEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TResult, TProperty>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, Microsoft.EntityFrameworkCore.Query.IIncludableQueryable<TResult, TProperty>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0452 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, System.Collections.Generic.IAsyncEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, System.Linq.IQueryable<TResult>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0453 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, System.Collections.Generic.IEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TResult, TProperty>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, Microsoft.EntityFrameworkCore.Query.IIncludableQueryable<TResult, TProperty>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0454 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, System.Collections.Generic.IEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, System.Linq.IQueryable<TResult>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0455 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, System.Threading.CancellationToken, System.Threading.Tasks.Task<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, System.Threading.CancellationToken, TResult>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0456 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, System.Threading.Tasks.Task<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TResult>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0457 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, System.Collections.Generic.IAsyncEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TResult, TProperty>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, Microsoft.EntityFrameworkCore.Query.IIncludableQueryable<TResult, TProperty>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0458 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, System.Collections.Generic.IAsyncEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, System.Linq.IQueryable<TResult>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0459 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, System.Collections.Generic.IEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TResult, TProperty>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, Microsoft.EntityFrameworkCore.Query.IIncludableQueryable<TResult, TProperty>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0460 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, System.Collections.Generic.IEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, System.Linq.IQueryable<TResult>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0461 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, System.Threading.CancellationToken, System.Threading.Tasks.Task<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, System.Threading.CancellationToken, TResult>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0462 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, System.Threading.Tasks.Task<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TResult>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0463 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, System.Collections.Generic.IAsyncEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TResult, TProperty>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, Microsoft.EntityFrameworkCore.Query.IIncludableQueryable<TResult, TProperty>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0464 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, System.Collections.Generic.IAsyncEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, System.Linq.IQueryable<TResult>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0465 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, System.Collections.Generic.IEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TResult, TProperty>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, Microsoft.EntityFrameworkCore.Query.IIncludableQueryable<TResult, TProperty>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0466 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, System.Collections.Generic.IEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, System.Linq.IQueryable<TResult>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0467 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, System.Threading.CancellationToken, System.Threading.Tasks.Task<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, System.Threading.CancellationToken, TResult>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0468 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, System.Threading.Tasks.Task<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TResult>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0469 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, System.Collections.Generic.IAsyncEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TResult, TProperty>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, Microsoft.EntityFrameworkCore.Query.IIncludableQueryable<TResult, TProperty>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0470 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, System.Collections.Generic.IAsyncEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, System.Linq.IQueryable<TResult>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0471 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, System.Collections.Generic.IEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TResult, TProperty>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, Microsoft.EntityFrameworkCore.Query.IIncludableQueryable<TResult, TProperty>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0472 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, System.Collections.Generic.IEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, System.Linq.IQueryable<TResult>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0473 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, System.Threading.CancellationToken, System.Threading.Tasks.Task<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, System.Threading.CancellationToken, TResult>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0474 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, System.Threading.Tasks.Task<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TResult>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0475 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, System.Collections.Generic.IAsyncEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TResult, TProperty>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, Microsoft.EntityFrameworkCore.Query.IIncludableQueryable<TResult, TProperty>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0476 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, System.Collections.Generic.IAsyncEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, System.Linq.IQueryable<TResult>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0477 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, System.Collections.Generic.IEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TResult, TProperty>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, Microsoft.EntityFrameworkCore.Query.IIncludableQueryable<TResult, TProperty>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0478 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, System.Collections.Generic.IEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, System.Linq.IQueryable<TResult>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0479 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, System.Threading.CancellationToken, System.Threading.Tasks.Task<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, System.Threading.CancellationToken, TResult>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0480 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, System.Threading.Tasks.Task<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TResult>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0481 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, System.Collections.Generic.IAsyncEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TResult, TProperty>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, Microsoft.EntityFrameworkCore.Query.IIncludableQueryable<TResult, TProperty>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0482 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, System.Collections.Generic.IAsyncEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, System.Linq.IQueryable<TResult>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0483 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, System.Collections.Generic.IEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TResult, TProperty>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, Microsoft.EntityFrameworkCore.Query.IIncludableQueryable<TResult, TProperty>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0484 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, System.Collections.Generic.IEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, System.Linq.IQueryable<TResult>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0485 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, System.Threading.CancellationToken, System.Threading.Tasks.Task<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, System.Threading.CancellationToken, TResult>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0486 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, System.Threading.Tasks.Task<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TResult>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0487 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, System.Collections.Generic.IAsyncEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TResult, TProperty>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, Microsoft.EntityFrameworkCore.Query.IIncludableQueryable<TResult, TProperty>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0488 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, System.Collections.Generic.IAsyncEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, System.Linq.IQueryable<TResult>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0489 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, System.Collections.Generic.IEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TResult, TProperty>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, Microsoft.EntityFrameworkCore.Query.IIncludableQueryable<TResult, TProperty>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0490 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, System.Collections.Generic.IEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, System.Linq.IQueryable<TResult>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0491 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, System.Threading.CancellationToken, System.Threading.Tasks.Task<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, System.Threading.CancellationToken, TResult>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0492 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, System.Threading.Tasks.Task<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TResult>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0493 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, System.Collections.Generic.IAsyncEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TResult, TProperty>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, Microsoft.EntityFrameworkCore.Query.IIncludableQueryable<TResult, TProperty>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0494 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, System.Collections.Generic.IAsyncEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, System.Linq.IQueryable<TResult>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0495 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, System.Collections.Generic.IEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TResult, TProperty>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, Microsoft.EntityFrameworkCore.Query.IIncludableQueryable<TResult, TProperty>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0496 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, System.Collections.Generic.IEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, System.Linq.IQueryable<TResult>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0497 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, System.Threading.CancellationToken, System.Threading.Tasks.Task<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, System.Threading.CancellationToken, TResult>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0498 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, System.Threading.Tasks.Task<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TResult>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0499 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TParam13, System.Collections.Generic.IAsyncEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TParam13, TResult, TProperty>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TParam13, Microsoft.EntityFrameworkCore.Query.IIncludableQueryable<TResult, TProperty>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0500 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TParam13, System.Collections.Generic.IAsyncEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TParam13, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TParam13, System.Linq.IQueryable<TResult>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0501 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TParam13, System.Collections.Generic.IEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TParam13, TResult, TProperty>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TParam13, Microsoft.EntityFrameworkCore.Query.IIncludableQueryable<TResult, TProperty>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0502 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TParam13, System.Collections.Generic.IEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TParam13, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TParam13, System.Linq.IQueryable<TResult>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0503 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TParam13, System.Threading.CancellationToken, System.Threading.Tasks.Task<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TParam13, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TParam13, System.Threading.CancellationToken, TResult>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0504 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TParam13, System.Threading.Tasks.Task<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TParam13, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TParam13, TResult>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0505 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TParam13, TParam14, System.Collections.Generic.IAsyncEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TParam13, TParam14, TResult, TProperty>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TParam13, TParam14, Microsoft.EntityFrameworkCore.Query.IIncludableQueryable<TResult, TProperty>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0506 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TParam13, TParam14, System.Collections.Generic.IAsyncEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TParam13, TParam14, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TParam13, TParam14, System.Linq.IQueryable<TResult>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0507 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TParam13, TParam14, System.Collections.Generic.IEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TParam13, TParam14, TResult, TProperty>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TParam13, TParam14, Microsoft.EntityFrameworkCore.Query.IIncludableQueryable<TResult, TProperty>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0508 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TParam13, TParam14, System.Collections.Generic.IEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TParam13, TParam14, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TParam13, TParam14, System.Linq.IQueryable<TResult>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0509 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TParam13, TParam14, System.Threading.CancellationToken, System.Threading.Tasks.Task<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TParam13, TParam14, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TParam13, TParam14, System.Threading.CancellationToken, TResult>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0510 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TParam13, TParam14, System.Threading.Tasks.Task<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TParam13, TParam14, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TParam13, TParam14, TResult>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0511 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TParam13, TParam14, TParam15, System.Collections.Generic.IAsyncEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TParam13, TParam14, TParam15, TResult, TProperty>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TParam13, TParam14, TParam15, Microsoft.EntityFrameworkCore.Query.IIncludableQueryable<TResult, TProperty>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0512 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TParam13, TParam14, TParam15, System.Collections.Generic.IAsyncEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TParam13, TParam14, TParam15, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TParam13, TParam14, TParam15, System.Linq.IQueryable<TResult>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0513 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TParam13, TParam14, TParam15, System.Collections.Generic.IEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TParam13, TParam14, TParam15, TResult, TProperty>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TParam13, TParam14, TParam15, Microsoft.EntityFrameworkCore.Query.IIncludableQueryable<TResult, TProperty>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0514 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TParam13, TParam14, TParam15, System.Collections.Generic.IEnumerable<TResult>> Microsoft.EntityFrameworkCore.EF.CompileQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TParam13, TParam14, TParam15, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TParam13, TParam14, TParam15, System.Linq.IQueryable<TResult>>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0515 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TParam13, TParam14, TParam15, System.Threading.Tasks.Task<TResult>> Microsoft.EntityFrameworkCore.EF.CompileAsyncQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TParam13, TParam14, TParam15, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TParam13, TParam14, TParam15, TResult>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0516 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TParam13, TParam14, TParam15, TResult> Microsoft.EntityFrameworkCore.EF.CompileQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TParam13, TParam14, TParam15, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TParam13, TParam14, TParam15, TResult>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0517 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TParam13, TParam14, TResult> Microsoft.EntityFrameworkCore.EF.CompileQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TParam13, TParam14, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TParam13, TParam14, TResult>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0518 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TParam13, TResult> Microsoft.EntityFrameworkCore.EF.CompileQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TParam13, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TParam13, TResult>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0519 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TResult> Microsoft.EntityFrameworkCore.EF.CompileQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TParam12, TResult>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0520 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TResult> Microsoft.EntityFrameworkCore.EF.CompileQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TParam11, TResult>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0521 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TResult> Microsoft.EntityFrameworkCore.EF.CompileQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TParam10, TResult>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0522 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TResult> Microsoft.EntityFrameworkCore.EF.CompileQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TParam9, TResult>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0523 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TResult> Microsoft.EntityFrameworkCore.EF.CompileQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TParam8, TResult>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0524 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TResult> Microsoft.EntityFrameworkCore.EF.CompileQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TParam7, TResult>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0525 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TResult> Microsoft.EntityFrameworkCore.EF.CompileQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TParam6, TResult>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0526 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TResult> Microsoft.EntityFrameworkCore.EF.CompileQuery<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TParam5, TResult>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0527 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TResult> Microsoft.EntityFrameworkCore.EF.CompileQuery<TContext, TParam1, TParam2, TParam3, TParam4, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TParam4, TResult>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0528 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TParam3, TResult> Microsoft.EntityFrameworkCore.EF.CompileQuery<TContext, TParam1, TParam2, TParam3, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TParam3, TResult>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0529 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TParam2, TResult> Microsoft.EntityFrameworkCore.EF.CompileQuery<TContext, TParam1, TParam2, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TParam2, TResult>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0530 | EFCore | out-of-scope | `System.Func<TContext, TParam1, TResult> Microsoft.EntityFrameworkCore.EF.CompileQuery<TContext, TParam1, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TParam1, TResult>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0531 | EFCore | out-of-scope | `System.Func<TContext, TResult> Microsoft.EntityFrameworkCore.EF.CompileQuery<TContext, TResult>(System.Linq.Expressions.Expression<System.Func<TContext, TResult>> queryExpression) where TContext : Microsoft.EntityFrameworkCore.DbContext` |
| L20-O-0532 | EFCore | out-of-scope | `System.Int32 Microsoft.EntityFrameworkCore.DbSet<TEntity>.GetHashCode()` |
| L20-O-0533 | EFCore | out-of-scope | `System.Int32 Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ExecuteDelete<TSource>(System.Linq.IQueryable<TSource> source)` |
| L20-O-0534 | EFCore | out-of-scope | `System.Int32 Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ExecuteUpdate<TSource>(System.Linq.IQueryable<TSource> source, System.Action<Microsoft.EntityFrameworkCore.Query.UpdateSettersBuilder<TSource>> setPropertyCalls)` |
| L20-O-0535 | ProviderEF | unresolved | `System.Int32 Microsoft.EntityFrameworkCore.NpgsqlDbFunctionsExtensions.Distance(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateOnly a, System.DateOnly b)` |
| L20-O-0536 | ProviderEF | unresolved | `System.Int32 Microsoft.EntityFrameworkCore.NpgsqlFuzzyStringMatchDbFunctionsExtensions.FuzzyStringMatchDifference(Microsoft.EntityFrameworkCore.DbFunctions _, System.String source, System.String target)` |
| L20-O-0537 | ProviderEF | unresolved | `System.Int32 Microsoft.EntityFrameworkCore.NpgsqlFuzzyStringMatchDbFunctionsExtensions.FuzzyStringMatchLevenshtein(Microsoft.EntityFrameworkCore.DbFunctions _, System.String source, System.String target)` |
| L20-O-0538 | ProviderEF | unresolved | `System.Int32 Microsoft.EntityFrameworkCore.NpgsqlFuzzyStringMatchDbFunctionsExtensions.FuzzyStringMatchLevenshtein(Microsoft.EntityFrameworkCore.DbFunctions _, System.String source, System.String target, System.Int32 insertionCost, System.Int32 deletionCost, System.Int32 substitutionCost)` |
| L20-O-0539 | ProviderEF | unresolved | `System.Int32 Microsoft.EntityFrameworkCore.NpgsqlFuzzyStringMatchDbFunctionsExtensions.FuzzyStringMatchLevenshteinLessEqual(Microsoft.EntityFrameworkCore.DbFunctions _, System.String source, System.String target, System.Int32 insertionCost, System.Int32 deletionCost, System.Int32 substitutionCost, System.Int32 maximumDistance)` |
| L20-O-0540 | ProviderEF | unresolved | `System.Int32 Microsoft.EntityFrameworkCore.NpgsqlFuzzyStringMatchDbFunctionsExtensions.FuzzyStringMatchLevenshteinLessEqual(Microsoft.EntityFrameworkCore.DbFunctions _, System.String source, System.String target, System.Int32 maximumDistance)` |
| L20-O-0541 | ProviderEF | unresolved | `System.Int32 Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.Family(Microsoft.EntityFrameworkCore.DbFunctions _, (System.Net.IPAddress Address, System.Int32 Subnet) cidr)` |
| L20-O-0542 | ProviderEF | unresolved | `System.Int32 Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.Family(Microsoft.EntityFrameworkCore.DbFunctions _, NpgsqlTypes.NpgsqlInet inet)` |
| L20-O-0543 | ProviderEF | unresolved | `System.Int32 Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.MaskLength(Microsoft.EntityFrameworkCore.DbFunctions _, (System.Net.IPAddress Address, System.Int32 Subnet) cidr)` |
| L20-O-0544 | ProviderEF | unresolved | `System.Int32 Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.MaskLength(Microsoft.EntityFrameworkCore.DbFunctions _, NpgsqlTypes.NpgsqlInet inet)` |
| L20-O-0545 | ProviderEF | unresolved | `System.Int32 Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.Subtract(Microsoft.EntityFrameworkCore.DbFunctions _, (System.Net.IPAddress Address, System.Int32 Subnet) cidr, (System.Net.IPAddress Address, System.Int32 Subnet) other)` |
| L20-O-0546 | ProviderEF | unresolved | `System.Int32 Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.Subtract(Microsoft.EntityFrameworkCore.DbFunctions _, NpgsqlTypes.NpgsqlInet inet, NpgsqlTypes.NpgsqlInet other)` |
| L20-O-0547 | ProviderEF | unresolved | `System.Int32 Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffDay(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateOnly startDate, System.DateOnly endDate)` |
| L20-O-0548 | ProviderEF | required | `System.Int32 Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffDay(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTime startDate, System.DateTime endDate)` |
| L20-O-0549 | ProviderEF | unresolved | `System.Int32 Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffDay(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTimeOffset startDate, System.DateTimeOffset endDate)` |
| L20-O-0550 | ProviderEF | unresolved | `System.Int32 Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffHour(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateOnly startDate, System.DateOnly endDate)` |
| L20-O-0551 | ProviderEF | unresolved | `System.Int32 Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffHour(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTime startDate, System.DateTime endDate)` |
| L20-O-0552 | ProviderEF | unresolved | `System.Int32 Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffHour(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTimeOffset startDate, System.DateTimeOffset endDate)` |
| L20-O-0553 | ProviderEF | unresolved | `System.Int32 Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffHour(Microsoft.EntityFrameworkCore.DbFunctions _, System.TimeOnly startTime, System.TimeOnly endTime)` |
| L20-O-0554 | ProviderEF | unresolved | `System.Int32 Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffHour(Microsoft.EntityFrameworkCore.DbFunctions _, System.TimeSpan startTimeSpan, System.TimeSpan endTimeSpan)` |
| L20-O-0555 | ProviderEF | unresolved | `System.Int32 Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffMicrosecond(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateOnly startDate, System.DateOnly endDate)` |
| L20-O-0556 | ProviderEF | unresolved | `System.Int32 Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffMicrosecond(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTime startDate, System.DateTime endDate)` |
| L20-O-0557 | ProviderEF | unresolved | `System.Int32 Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffMicrosecond(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTimeOffset startDate, System.DateTimeOffset endDate)` |
| L20-O-0558 | ProviderEF | unresolved | `System.Int32 Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffMicrosecond(Microsoft.EntityFrameworkCore.DbFunctions _, System.TimeOnly startTime, System.TimeOnly endTime)` |
| L20-O-0559 | ProviderEF | unresolved | `System.Int32 Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffMicrosecond(Microsoft.EntityFrameworkCore.DbFunctions _, System.TimeSpan startTimeSpan, System.TimeSpan endTimeSpan)` |
| L20-O-0560 | ProviderEF | unresolved | `System.Int32 Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffMillisecond(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateOnly startDate, System.DateOnly endDate)` |
| L20-O-0561 | ProviderEF | unresolved | `System.Int32 Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffMillisecond(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTime startDate, System.DateTime endDate)` |
| L20-O-0562 | ProviderEF | unresolved | `System.Int32 Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffMillisecond(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTimeOffset startDate, System.DateTimeOffset endDate)` |
| L20-O-0563 | ProviderEF | unresolved | `System.Int32 Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffMillisecond(Microsoft.EntityFrameworkCore.DbFunctions _, System.TimeOnly startTime, System.TimeOnly endTime)` |
| L20-O-0564 | ProviderEF | unresolved | `System.Int32 Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffMillisecond(Microsoft.EntityFrameworkCore.DbFunctions _, System.TimeSpan startTimeSpan, System.TimeSpan endTimeSpan)` |
| L20-O-0565 | ProviderEF | unresolved | `System.Int32 Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffMinute(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateOnly startDate, System.DateOnly endDate)` |
| L20-O-0566 | ProviderEF | unresolved | `System.Int32 Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffMinute(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTime startDate, System.DateTime endDate)` |
| L20-O-0567 | ProviderEF | unresolved | `System.Int32 Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffMinute(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTimeOffset startDate, System.DateTimeOffset endDate)` |
| L20-O-0568 | ProviderEF | unresolved | `System.Int32 Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffMinute(Microsoft.EntityFrameworkCore.DbFunctions _, System.TimeOnly startTime, System.TimeOnly endTime)` |
| L20-O-0569 | ProviderEF | unresolved | `System.Int32 Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffMinute(Microsoft.EntityFrameworkCore.DbFunctions _, System.TimeSpan startTimeSpan, System.TimeSpan endTimeSpan)` |
| L20-O-0570 | ProviderEF | unresolved | `System.Int32 Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffMonth(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateOnly startDate, System.DateOnly endDate)` |
| L20-O-0571 | ProviderEF | unresolved | `System.Int32 Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffMonth(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTime startDate, System.DateTime endDate)` |
| L20-O-0572 | ProviderEF | unresolved | `System.Int32 Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffMonth(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTimeOffset startDate, System.DateTimeOffset endDate)` |
| L20-O-0573 | ProviderEF | unresolved | `System.Int32 Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffNanosecond(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateOnly startDate, System.DateOnly endDate)` |
| L20-O-0574 | ProviderEF | unresolved | `System.Int32 Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffNanosecond(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTime startDate, System.DateTime endDate)` |
| L20-O-0575 | ProviderEF | unresolved | `System.Int32 Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffNanosecond(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTimeOffset startDate, System.DateTimeOffset endDate)` |
| L20-O-0576 | ProviderEF | unresolved | `System.Int32 Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffNanosecond(Microsoft.EntityFrameworkCore.DbFunctions _, System.TimeOnly startTime, System.TimeOnly endTime)` |
| L20-O-0577 | ProviderEF | unresolved | `System.Int32 Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffNanosecond(Microsoft.EntityFrameworkCore.DbFunctions _, System.TimeSpan startTimeSpan, System.TimeSpan endTimeSpan)` |
| L20-O-0578 | ProviderEF | unresolved | `System.Int32 Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffSecond(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateOnly startDate, System.DateOnly endDate)` |
| L20-O-0579 | ProviderEF | unresolved | `System.Int32 Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffSecond(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTime startDate, System.DateTime endDate)` |
| L20-O-0580 | ProviderEF | unresolved | `System.Int32 Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffSecond(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTimeOffset startDate, System.DateTimeOffset endDate)` |
| L20-O-0581 | ProviderEF | unresolved | `System.Int32 Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffSecond(Microsoft.EntityFrameworkCore.DbFunctions _, System.TimeOnly startTime, System.TimeOnly endTime)` |
| L20-O-0582 | ProviderEF | unresolved | `System.Int32 Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffSecond(Microsoft.EntityFrameworkCore.DbFunctions _, System.TimeSpan startTimeSpan, System.TimeSpan endTimeSpan)` |
| L20-O-0583 | ProviderEF | unresolved | `System.Int32 Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffWeek(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateOnly startDate, System.DateOnly endDate)` |
| L20-O-0584 | ProviderEF | unresolved | `System.Int32 Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffWeek(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTime startDate, System.DateTime endDate)` |
| L20-O-0585 | ProviderEF | unresolved | `System.Int32 Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffWeek(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTimeOffset startDate, System.DateTimeOffset endDate)` |
| L20-O-0586 | ProviderEF | unresolved | `System.Int32 Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffYear(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateOnly startDate, System.DateOnly endDate)` |
| L20-O-0587 | ProviderEF | unresolved | `System.Int32 Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffYear(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTime startDate, System.DateTime endDate)` |
| L20-O-0588 | ProviderEF | unresolved | `System.Int32 Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffYear(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTimeOffset startDate, System.DateTimeOffset endDate)` |
| L20-O-0589 | ProviderEF | unresolved | `System.Int32 MySql.EntityFrameworkCore.Extensions.MySQLDbFunctionsExtensions.DateDiffDay(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateOnly startDate, System.DateOnly endDate)` |
| L20-O-0590 | ProviderEF | unresolved | `System.Int32 MySql.EntityFrameworkCore.Extensions.MySQLDbFunctionsExtensions.DateDiffDay(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTime startDate, System.DateTime endDate)` |
| L20-O-0591 | ProviderEF | unresolved | `System.Int32 MySql.EntityFrameworkCore.Extensions.MySQLDbFunctionsExtensions.DateDiffDay(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTimeOffset startDate, System.DateTimeOffset endDate)` |
| L20-O-0592 | ProviderEF | unresolved | `System.Int32 MySql.EntityFrameworkCore.Extensions.MySQLDbFunctionsExtensions.DateDiffHour(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTime startDate, System.DateTime endDate)` |
| L20-O-0593 | ProviderEF | unresolved | `System.Int32 MySql.EntityFrameworkCore.Extensions.MySQLDbFunctionsExtensions.DateDiffHour(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTimeOffset startDate, System.DateTimeOffset endDate)` |
| L20-O-0594 | ProviderEF | unresolved | `System.Int32 MySql.EntityFrameworkCore.Extensions.MySQLDbFunctionsExtensions.DateDiffMicrosecond(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTime startDate, System.DateTime endDate)` |
| L20-O-0595 | ProviderEF | unresolved | `System.Int32 MySql.EntityFrameworkCore.Extensions.MySQLDbFunctionsExtensions.DateDiffMicrosecond(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTimeOffset startDate, System.DateTimeOffset endDate)` |
| L20-O-0596 | ProviderEF | unresolved | `System.Int32 MySql.EntityFrameworkCore.Extensions.MySQLDbFunctionsExtensions.DateDiffMinute(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTime startDate, System.DateTime endDate)` |
| L20-O-0597 | ProviderEF | unresolved | `System.Int32 MySql.EntityFrameworkCore.Extensions.MySQLDbFunctionsExtensions.DateDiffMinute(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTimeOffset startDate, System.DateTimeOffset endDate)` |
| L20-O-0598 | ProviderEF | unresolved | `System.Int32 MySql.EntityFrameworkCore.Extensions.MySQLDbFunctionsExtensions.DateDiffMonth(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateOnly startDate, System.DateOnly endDate)` |
| L20-O-0599 | ProviderEF | unresolved | `System.Int32 MySql.EntityFrameworkCore.Extensions.MySQLDbFunctionsExtensions.DateDiffMonth(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTime startDate, System.DateTime endDate)` |
| L20-O-0600 | ProviderEF | unresolved | `System.Int32 MySql.EntityFrameworkCore.Extensions.MySQLDbFunctionsExtensions.DateDiffMonth(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTimeOffset startDate, System.DateTimeOffset endDate)` |
| L20-O-0601 | ProviderEF | unresolved | `System.Int32 MySql.EntityFrameworkCore.Extensions.MySQLDbFunctionsExtensions.DateDiffSecond(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTime startDate, System.DateTime endDate)` |
| L20-O-0602 | ProviderEF | unresolved | `System.Int32 MySql.EntityFrameworkCore.Extensions.MySQLDbFunctionsExtensions.DateDiffSecond(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTimeOffset startDate, System.DateTimeOffset endDate)` |
| L20-O-0603 | ProviderEF | unresolved | `System.Int32 MySql.EntityFrameworkCore.Extensions.MySQLDbFunctionsExtensions.DateDiffYear(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateOnly startDate, System.DateOnly endDate)` |
| L20-O-0604 | ProviderEF | unresolved | `System.Int32 MySql.EntityFrameworkCore.Extensions.MySQLDbFunctionsExtensions.DateDiffYear(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTime startDate, System.DateTime endDate)` |
| L20-O-0605 | ProviderEF | unresolved | `System.Int32 MySql.EntityFrameworkCore.Extensions.MySQLDbFunctionsExtensions.DateDiffYear(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTimeOffset startDate, System.DateTimeOffset endDate)` |
| L20-O-0606 | Enumerable | unresolved | `System.Int32 System.Linq.Enumerable.Count<TSource>(System.Collections.Generic.IEnumerable<TSource> source)` |
| L20-O-0607 | Enumerable | unresolved | `System.Int32 System.Linq.Enumerable.Count<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Boolean> predicate)` |
| L20-O-0608 | Enumerable | unresolved | `System.Int32 System.Linq.Enumerable.Max(System.Collections.Generic.IEnumerable<System.Int32> source)` |
| L20-O-0609 | Enumerable | unresolved | `System.Int32 System.Linq.Enumerable.Max<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Int32> selector)` |
| L20-O-0610 | Enumerable | unresolved | `System.Int32 System.Linq.Enumerable.Min(System.Collections.Generic.IEnumerable<System.Int32> source)` |
| L20-O-0611 | Enumerable | unresolved | `System.Int32 System.Linq.Enumerable.Min<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Int32> selector)` |
| L20-O-0612 | Enumerable | unresolved | `System.Int32 System.Linq.Enumerable.Sum(System.Collections.Generic.IEnumerable<System.Int32> source)` |
| L20-O-0613 | Enumerable | unresolved | `System.Int32 System.Linq.Enumerable.Sum<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Int32> selector)` |
| L20-O-0614 | Queryable | required | `System.Int32 System.Linq.Queryable.Count<TSource>(System.Linq.IQueryable<TSource> source)` |
| L20-O-0615 | Queryable | required | `System.Int32 System.Linq.Queryable.Count<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Boolean>> predicate)` |
| L20-O-0616 | Queryable | required | `System.Int32 System.Linq.Queryable.Sum(System.Linq.IQueryable<System.Int32> source)` |
| L20-O-0617 | Queryable | required | `System.Int32 System.Linq.Queryable.Sum<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Int32>> selector)` |
| L20-O-0618 | ProviderEF | unresolved | `System.Int32? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DataLength(Microsoft.EntityFrameworkCore.DbFunctions _, System.Boolean? arg)` |
| L20-O-0619 | ProviderEF | unresolved | `System.Int32? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DataLength(Microsoft.EntityFrameworkCore.DbFunctions _, System.Byte[]? arg)` |
| L20-O-0620 | ProviderEF | unresolved | `System.Int32? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DataLength(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTime? arg)` |
| L20-O-0621 | ProviderEF | unresolved | `System.Int32? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DataLength(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTimeOffset? arg)` |
| L20-O-0622 | ProviderEF | unresolved | `System.Int32? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DataLength(Microsoft.EntityFrameworkCore.DbFunctions _, System.Decimal? arg)` |
| L20-O-0623 | ProviderEF | unresolved | `System.Int32? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DataLength(Microsoft.EntityFrameworkCore.DbFunctions _, System.Double? arg)` |
| L20-O-0624 | ProviderEF | unresolved | `System.Int32? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DataLength(Microsoft.EntityFrameworkCore.DbFunctions _, System.Guid? arg)` |
| L20-O-0625 | ProviderEF | unresolved | `System.Int32? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DataLength(Microsoft.EntityFrameworkCore.DbFunctions _, System.String? arg)` |
| L20-O-0626 | ProviderEF | unresolved | `System.Int32? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DataLength(Microsoft.EntityFrameworkCore.DbFunctions _, System.TimeSpan? arg)` |
| L20-O-0627 | ProviderEF | unresolved | `System.Int32? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffDay(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateOnly? startDate, System.DateOnly? endDate)` |
| L20-O-0628 | ProviderEF | unresolved | `System.Int32? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffDay(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTime? startDate, System.DateTime? endDate)` |
| L20-O-0629 | ProviderEF | unresolved | `System.Int32? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffDay(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTimeOffset? startDate, System.DateTimeOffset? endDate)` |
| L20-O-0630 | ProviderEF | unresolved | `System.Int32? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffHour(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateOnly? startDate, System.DateOnly? endDate)` |
| L20-O-0631 | ProviderEF | unresolved | `System.Int32? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffHour(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTime? startDate, System.DateTime? endDate)` |
| L20-O-0632 | ProviderEF | unresolved | `System.Int32? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffHour(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTimeOffset? startDate, System.DateTimeOffset? endDate)` |
| L20-O-0633 | ProviderEF | unresolved | `System.Int32? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffHour(Microsoft.EntityFrameworkCore.DbFunctions _, System.TimeOnly? startTime, System.TimeOnly? endTime)` |
| L20-O-0634 | ProviderEF | unresolved | `System.Int32? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffHour(Microsoft.EntityFrameworkCore.DbFunctions _, System.TimeSpan? startTimeSpan, System.TimeSpan? endTimeSpan)` |
| L20-O-0635 | ProviderEF | unresolved | `System.Int32? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffMicrosecond(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateOnly? startDate, System.DateOnly? endDate)` |
| L20-O-0636 | ProviderEF | unresolved | `System.Int32? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffMicrosecond(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTime? startDate, System.DateTime? endDate)` |
| L20-O-0637 | ProviderEF | unresolved | `System.Int32? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffMicrosecond(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTimeOffset? startDate, System.DateTimeOffset? endDate)` |
| L20-O-0638 | ProviderEF | unresolved | `System.Int32? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffMicrosecond(Microsoft.EntityFrameworkCore.DbFunctions _, System.TimeOnly? startTime, System.TimeOnly? endTime)` |
| L20-O-0639 | ProviderEF | unresolved | `System.Int32? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffMicrosecond(Microsoft.EntityFrameworkCore.DbFunctions _, System.TimeSpan? startTimeSpan, System.TimeSpan? endTimeSpan)` |
| L20-O-0640 | ProviderEF | unresolved | `System.Int32? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffMillisecond(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateOnly? startDate, System.DateOnly? endDate)` |
| L20-O-0641 | ProviderEF | unresolved | `System.Int32? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffMillisecond(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTime? startDate, System.DateTime? endDate)` |
| L20-O-0642 | ProviderEF | unresolved | `System.Int32? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffMillisecond(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTimeOffset? startDate, System.DateTimeOffset? endDate)` |
| L20-O-0643 | ProviderEF | unresolved | `System.Int32? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffMillisecond(Microsoft.EntityFrameworkCore.DbFunctions _, System.TimeOnly? startTime, System.TimeOnly? endTime)` |
| L20-O-0644 | ProviderEF | unresolved | `System.Int32? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffMillisecond(Microsoft.EntityFrameworkCore.DbFunctions _, System.TimeSpan? startTimeSpan, System.TimeSpan? endTimeSpan)` |
| L20-O-0645 | ProviderEF | unresolved | `System.Int32? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffMinute(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateOnly? startDate, System.DateOnly? endDate)` |
| L20-O-0646 | ProviderEF | unresolved | `System.Int32? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffMinute(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTime? startDate, System.DateTime? endDate)` |
| L20-O-0647 | ProviderEF | unresolved | `System.Int32? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffMinute(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTimeOffset? startDate, System.DateTimeOffset? endDate)` |
| L20-O-0648 | ProviderEF | unresolved | `System.Int32? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffMinute(Microsoft.EntityFrameworkCore.DbFunctions _, System.TimeOnly? startTime, System.TimeOnly? endTime)` |
| L20-O-0649 | ProviderEF | unresolved | `System.Int32? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffMinute(Microsoft.EntityFrameworkCore.DbFunctions _, System.TimeSpan? startTimeSpan, System.TimeSpan? endTimeSpan)` |
| L20-O-0650 | ProviderEF | unresolved | `System.Int32? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffMonth(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateOnly? startDate, System.DateOnly? endDate)` |
| L20-O-0651 | ProviderEF | unresolved | `System.Int32? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffMonth(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTime? startDate, System.DateTime? endDate)` |
| L20-O-0652 | ProviderEF | unresolved | `System.Int32? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffMonth(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTimeOffset? startDate, System.DateTimeOffset? endDate)` |
| L20-O-0653 | ProviderEF | unresolved | `System.Int32? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffNanosecond(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateOnly? startDate, System.DateOnly? endDate)` |
| L20-O-0654 | ProviderEF | unresolved | `System.Int32? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffNanosecond(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTime? startDate, System.DateTime? endDate)` |
| L20-O-0655 | ProviderEF | unresolved | `System.Int32? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffNanosecond(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTimeOffset? startDate, System.DateTimeOffset? endDate)` |
| L20-O-0656 | ProviderEF | unresolved | `System.Int32? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffNanosecond(Microsoft.EntityFrameworkCore.DbFunctions _, System.TimeOnly? startTime, System.TimeOnly? endTime)` |
| L20-O-0657 | ProviderEF | unresolved | `System.Int32? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffNanosecond(Microsoft.EntityFrameworkCore.DbFunctions _, System.TimeSpan? startTimeSpan, System.TimeSpan? endTimeSpan)` |
| L20-O-0658 | ProviderEF | unresolved | `System.Int32? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffSecond(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateOnly? startDate, System.DateOnly? endDate)` |
| L20-O-0659 | ProviderEF | unresolved | `System.Int32? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffSecond(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTime? startDate, System.DateTime? endDate)` |
| L20-O-0660 | ProviderEF | unresolved | `System.Int32? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffSecond(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTimeOffset? startDate, System.DateTimeOffset? endDate)` |
| L20-O-0661 | ProviderEF | unresolved | `System.Int32? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffSecond(Microsoft.EntityFrameworkCore.DbFunctions _, System.TimeOnly? startTime, System.TimeOnly? endTime)` |
| L20-O-0662 | ProviderEF | unresolved | `System.Int32? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffSecond(Microsoft.EntityFrameworkCore.DbFunctions _, System.TimeSpan? startTimeSpan, System.TimeSpan? endTimeSpan)` |
| L20-O-0663 | ProviderEF | unresolved | `System.Int32? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffWeek(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateOnly? startDate, System.DateOnly? endDate)` |
| L20-O-0664 | ProviderEF | unresolved | `System.Int32? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffWeek(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTime? startDate, System.DateTime? endDate)` |
| L20-O-0665 | ProviderEF | unresolved | `System.Int32? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffWeek(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTimeOffset? startDate, System.DateTimeOffset? endDate)` |
| L20-O-0666 | ProviderEF | unresolved | `System.Int32? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffYear(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateOnly? startDate, System.DateOnly? endDate)` |
| L20-O-0667 | ProviderEF | unresolved | `System.Int32? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffYear(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTime? startDate, System.DateTime? endDate)` |
| L20-O-0668 | ProviderEF | unresolved | `System.Int32? Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.DateDiffYear(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTimeOffset? startDate, System.DateTimeOffset? endDate)` |
| L20-O-0669 | ProviderEF | unresolved | `System.Int32? MySql.EntityFrameworkCore.Extensions.MySQLDbFunctionsExtensions.DateDiffDay(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateOnly? startDate, System.DateOnly? endDate)` |
| L20-O-0670 | ProviderEF | unresolved | `System.Int32? MySql.EntityFrameworkCore.Extensions.MySQLDbFunctionsExtensions.DateDiffDay(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTime? startDate, System.DateTime? endDate)` |
| L20-O-0671 | ProviderEF | unresolved | `System.Int32? MySql.EntityFrameworkCore.Extensions.MySQLDbFunctionsExtensions.DateDiffDay(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTimeOffset? startDate, System.DateTimeOffset? endDate)` |
| L20-O-0672 | ProviderEF | unresolved | `System.Int32? MySql.EntityFrameworkCore.Extensions.MySQLDbFunctionsExtensions.DateDiffHour(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTime? startDate, System.DateTime? endDate)` |
| L20-O-0673 | ProviderEF | unresolved | `System.Int32? MySql.EntityFrameworkCore.Extensions.MySQLDbFunctionsExtensions.DateDiffHour(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTimeOffset? startDate, System.DateTimeOffset? endDate)` |
| L20-O-0674 | ProviderEF | unresolved | `System.Int32? MySql.EntityFrameworkCore.Extensions.MySQLDbFunctionsExtensions.DateDiffMicrosecond(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTime? startDate, System.DateTime? endDate)` |
| L20-O-0675 | ProviderEF | unresolved | `System.Int32? MySql.EntityFrameworkCore.Extensions.MySQLDbFunctionsExtensions.DateDiffMicrosecond(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTimeOffset? startDate, System.DateTimeOffset? endDate)` |
| L20-O-0676 | ProviderEF | unresolved | `System.Int32? MySql.EntityFrameworkCore.Extensions.MySQLDbFunctionsExtensions.DateDiffMinute(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTime? startDate, System.DateTime? endDate)` |
| L20-O-0677 | ProviderEF | unresolved | `System.Int32? MySql.EntityFrameworkCore.Extensions.MySQLDbFunctionsExtensions.DateDiffMinute(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTimeOffset? startDate, System.DateTimeOffset? endDate)` |
| L20-O-0678 | ProviderEF | unresolved | `System.Int32? MySql.EntityFrameworkCore.Extensions.MySQLDbFunctionsExtensions.DateDiffMonth(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateOnly? startDate, System.DateOnly? endDate)` |
| L20-O-0679 | ProviderEF | unresolved | `System.Int32? MySql.EntityFrameworkCore.Extensions.MySQLDbFunctionsExtensions.DateDiffMonth(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTime? startDate, System.DateTime? endDate)` |
| L20-O-0680 | ProviderEF | unresolved | `System.Int32? MySql.EntityFrameworkCore.Extensions.MySQLDbFunctionsExtensions.DateDiffMonth(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTimeOffset? startDate, System.DateTimeOffset? endDate)` |
| L20-O-0681 | ProviderEF | unresolved | `System.Int32? MySql.EntityFrameworkCore.Extensions.MySQLDbFunctionsExtensions.DateDiffSecond(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTime? startDate, System.DateTime? endDate)` |
| L20-O-0682 | ProviderEF | unresolved | `System.Int32? MySql.EntityFrameworkCore.Extensions.MySQLDbFunctionsExtensions.DateDiffSecond(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTimeOffset? startDate, System.DateTimeOffset? endDate)` |
| L20-O-0683 | ProviderEF | unresolved | `System.Int32? MySql.EntityFrameworkCore.Extensions.MySQLDbFunctionsExtensions.DateDiffYear(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateOnly? startDate, System.DateOnly? endDate)` |
| L20-O-0684 | ProviderEF | unresolved | `System.Int32? MySql.EntityFrameworkCore.Extensions.MySQLDbFunctionsExtensions.DateDiffYear(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTime? startDate, System.DateTime? endDate)` |
| L20-O-0685 | ProviderEF | unresolved | `System.Int32? MySql.EntityFrameworkCore.Extensions.MySQLDbFunctionsExtensions.DateDiffYear(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTimeOffset? startDate, System.DateTimeOffset? endDate)` |
| L20-O-0686 | Enumerable | unresolved | `System.Int32? System.Linq.Enumerable.Max(System.Collections.Generic.IEnumerable<System.Int32?> source)` |
| L20-O-0687 | Enumerable | unresolved | `System.Int32? System.Linq.Enumerable.Max<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Int32?> selector)` |
| L20-O-0688 | Enumerable | unresolved | `System.Int32? System.Linq.Enumerable.Min(System.Collections.Generic.IEnumerable<System.Int32?> source)` |
| L20-O-0689 | Enumerable | unresolved | `System.Int32? System.Linq.Enumerable.Min<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Int32?> selector)` |
| L20-O-0690 | Enumerable | unresolved | `System.Int32? System.Linq.Enumerable.Sum(System.Collections.Generic.IEnumerable<System.Int32?> source)` |
| L20-O-0691 | Enumerable | unresolved | `System.Int32? System.Linq.Enumerable.Sum<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Int32?> selector)` |
| L20-O-0692 | Queryable | required | `System.Int32? System.Linq.Queryable.Sum(System.Linq.IQueryable<System.Int32?> source)` |
| L20-O-0693 | Queryable | required | `System.Int32? System.Linq.Queryable.Sum<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Int32?>> selector)` |
| L20-O-0694 | ProviderEF | unresolved | `System.Int64 Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.PatIndex(Microsoft.EntityFrameworkCore.DbFunctions _, System.String pattern, System.String expression)` |
| L20-O-0695 | Enumerable | unresolved | `System.Int64 System.Linq.Enumerable.LongCount<TSource>(System.Collections.Generic.IEnumerable<TSource> source)` |
| L20-O-0696 | Enumerable | unresolved | `System.Int64 System.Linq.Enumerable.LongCount<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Boolean> predicate)` |
| L20-O-0697 | Enumerable | unresolved | `System.Int64 System.Linq.Enumerable.Max(System.Collections.Generic.IEnumerable<System.Int64> source)` |
| L20-O-0698 | Enumerable | unresolved | `System.Int64 System.Linq.Enumerable.Max<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Int64> selector)` |
| L20-O-0699 | Enumerable | unresolved | `System.Int64 System.Linq.Enumerable.Min(System.Collections.Generic.IEnumerable<System.Int64> source)` |
| L20-O-0700 | Enumerable | unresolved | `System.Int64 System.Linq.Enumerable.Min<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Int64> selector)` |
| L20-O-0701 | Enumerable | unresolved | `System.Int64 System.Linq.Enumerable.Sum(System.Collections.Generic.IEnumerable<System.Int64> source)` |
| L20-O-0702 | Enumerable | unresolved | `System.Int64 System.Linq.Enumerable.Sum<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Int64> selector)` |
| L20-O-0703 | Queryable | required | `System.Int64 System.Linq.Queryable.LongCount<TSource>(System.Linq.IQueryable<TSource> source)` |
| L20-O-0704 | Queryable | required | `System.Int64 System.Linq.Queryable.LongCount<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Boolean>> predicate)` |
| L20-O-0705 | Queryable | required | `System.Int64 System.Linq.Queryable.Sum(System.Linq.IQueryable<System.Int64> source)` |
| L20-O-0706 | Queryable | required | `System.Int64 System.Linq.Queryable.Sum<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Int64>> selector)` |
| L20-O-0707 | ProviderEF | unresolved | `System.Int64? Microsoft.EntityFrameworkCore.NpgsqlAggregateDbFunctionsExtensions.RegrCount(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<(System.Double, System.Double)> values)` |
| L20-O-0708 | Enumerable | unresolved | `System.Int64? System.Linq.Enumerable.Max(System.Collections.Generic.IEnumerable<System.Int64?> source)` |
| L20-O-0709 | Enumerable | unresolved | `System.Int64? System.Linq.Enumerable.Max<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Int64?> selector)` |
| L20-O-0710 | Enumerable | unresolved | `System.Int64? System.Linq.Enumerable.Min(System.Collections.Generic.IEnumerable<System.Int64?> source)` |
| L20-O-0711 | Enumerable | unresolved | `System.Int64? System.Linq.Enumerable.Min<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Int64?> selector)` |
| L20-O-0712 | Enumerable | unresolved | `System.Int64? System.Linq.Enumerable.Sum(System.Collections.Generic.IEnumerable<System.Int64?> source)` |
| L20-O-0713 | Enumerable | unresolved | `System.Int64? System.Linq.Enumerable.Sum<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Int64?> selector)` |
| L20-O-0714 | Queryable | required | `System.Int64? System.Linq.Queryable.Sum(System.Linq.IQueryable<System.Int64?> source)` |
| L20-O-0715 | Queryable | required | `System.Int64? System.Linq.Queryable.Sum<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Int64?>> selector)` |
| L20-O-0716 | Enumerable | unresolved | `System.Linq.ILookup<TKey, TElement> System.Linq.Enumerable.ToLookup<TSource, TKey, TElement>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, TKey> keySelector, System.Func<TSource, TElement> elementSelector)` |
| L20-O-0717 | Enumerable | unresolved | `System.Linq.ILookup<TKey, TElement> System.Linq.Enumerable.ToLookup<TSource, TKey, TElement>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, TKey> keySelector, System.Func<TSource, TElement> elementSelector, System.Collections.Generic.IEqualityComparer<TKey>? comparer)` |
| L20-O-0718 | Enumerable | unresolved | `System.Linq.ILookup<TKey, TSource> System.Linq.Enumerable.ToLookup<TSource, TKey>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, TKey> keySelector)` |
| L20-O-0719 | Enumerable | unresolved | `System.Linq.ILookup<TKey, TSource> System.Linq.Enumerable.ToLookup<TSource, TKey>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, TKey> keySelector, System.Collections.Generic.IEqualityComparer<TKey>? comparer)` |
| L20-O-0720 | Enumerable | unresolved | `System.Linq.IOrderedEnumerable<T> System.Linq.Enumerable.Order<T>(System.Collections.Generic.IEnumerable<T> source)` |
| L20-O-0721 | Enumerable | unresolved | `System.Linq.IOrderedEnumerable<T> System.Linq.Enumerable.Order<T>(System.Collections.Generic.IEnumerable<T> source, System.Collections.Generic.IComparer<T>? comparer)` |
| L20-O-0722 | Enumerable | unresolved | `System.Linq.IOrderedEnumerable<T> System.Linq.Enumerable.OrderDescending<T>(System.Collections.Generic.IEnumerable<T> source)` |
| L20-O-0723 | Enumerable | unresolved | `System.Linq.IOrderedEnumerable<T> System.Linq.Enumerable.OrderDescending<T>(System.Collections.Generic.IEnumerable<T> source, System.Collections.Generic.IComparer<T>? comparer)` |
| L20-O-0724 | Enumerable | unresolved | `System.Linq.IOrderedEnumerable<TSource> System.Linq.Enumerable.OrderBy<TSource, TKey>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, TKey> keySelector)` |
| L20-O-0725 | Enumerable | unresolved | `System.Linq.IOrderedEnumerable<TSource> System.Linq.Enumerable.OrderBy<TSource, TKey>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, TKey> keySelector, System.Collections.Generic.IComparer<TKey>? comparer)` |
| L20-O-0726 | Enumerable | unresolved | `System.Linq.IOrderedEnumerable<TSource> System.Linq.Enumerable.OrderByDescending<TSource, TKey>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, TKey> keySelector)` |
| L20-O-0727 | Enumerable | unresolved | `System.Linq.IOrderedEnumerable<TSource> System.Linq.Enumerable.OrderByDescending<TSource, TKey>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, TKey> keySelector, System.Collections.Generic.IComparer<TKey>? comparer)` |
| L20-O-0728 | Enumerable | unresolved | `System.Linq.IOrderedEnumerable<TSource> System.Linq.Enumerable.ThenBy<TSource, TKey>(System.Linq.IOrderedEnumerable<TSource> source, System.Func<TSource, TKey> keySelector)` |
| L20-O-0729 | Enumerable | unresolved | `System.Linq.IOrderedEnumerable<TSource> System.Linq.Enumerable.ThenBy<TSource, TKey>(System.Linq.IOrderedEnumerable<TSource> source, System.Func<TSource, TKey> keySelector, System.Collections.Generic.IComparer<TKey>? comparer)` |
| L20-O-0730 | Enumerable | unresolved | `System.Linq.IOrderedEnumerable<TSource> System.Linq.Enumerable.ThenByDescending<TSource, TKey>(System.Linq.IOrderedEnumerable<TSource> source, System.Func<TSource, TKey> keySelector)` |
| L20-O-0731 | Enumerable | unresolved | `System.Linq.IOrderedEnumerable<TSource> System.Linq.Enumerable.ThenByDescending<TSource, TKey>(System.Linq.IOrderedEnumerable<TSource> source, System.Func<TSource, TKey> keySelector, System.Collections.Generic.IComparer<TKey>? comparer)` |
| L20-O-0732 | Queryable | unresolved | `System.Linq.IOrderedQueryable<T> System.Linq.Queryable.Order<T>(System.Linq.IQueryable<T> source)` |
| L20-O-0733 | Queryable | unresolved | `System.Linq.IOrderedQueryable<T> System.Linq.Queryable.Order<T>(System.Linq.IQueryable<T> source, System.Collections.Generic.IComparer<T> comparer)` |
| L20-O-0734 | Queryable | unresolved | `System.Linq.IOrderedQueryable<T> System.Linq.Queryable.OrderDescending<T>(System.Linq.IQueryable<T> source)` |
| L20-O-0735 | Queryable | unresolved | `System.Linq.IOrderedQueryable<T> System.Linq.Queryable.OrderDescending<T>(System.Linq.IQueryable<T> source, System.Collections.Generic.IComparer<T> comparer)` |
| L20-O-0736 | Queryable | required | `System.Linq.IOrderedQueryable<TSource> System.Linq.Queryable.OrderBy<TSource, TKey>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, TKey>> keySelector)` |
| L20-O-0737 | Queryable | required | `System.Linq.IOrderedQueryable<TSource> System.Linq.Queryable.OrderBy<TSource, TKey>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, TKey>> keySelector, System.Collections.Generic.IComparer<TKey>? comparer)` |
| L20-O-0738 | Queryable | required | `System.Linq.IOrderedQueryable<TSource> System.Linq.Queryable.OrderByDescending<TSource, TKey>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, TKey>> keySelector)` |
| L20-O-0739 | Queryable | required | `System.Linq.IOrderedQueryable<TSource> System.Linq.Queryable.OrderByDescending<TSource, TKey>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, TKey>> keySelector, System.Collections.Generic.IComparer<TKey>? comparer)` |
| L20-O-0740 | Queryable | required | `System.Linq.IOrderedQueryable<TSource> System.Linq.Queryable.ThenBy<TSource, TKey>(System.Linq.IOrderedQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, TKey>> keySelector)` |
| L20-O-0741 | Queryable | required | `System.Linq.IOrderedQueryable<TSource> System.Linq.Queryable.ThenBy<TSource, TKey>(System.Linq.IOrderedQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, TKey>> keySelector, System.Collections.Generic.IComparer<TKey>? comparer)` |
| L20-O-0742 | Queryable | required | `System.Linq.IOrderedQueryable<TSource> System.Linq.Queryable.ThenByDescending<TSource, TKey>(System.Linq.IOrderedQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, TKey>> keySelector)` |
| L20-O-0743 | Queryable | required | `System.Linq.IOrderedQueryable<TSource> System.Linq.Queryable.ThenByDescending<TSource, TKey>(System.Linq.IOrderedQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, TKey>> keySelector, System.Collections.Generic.IComparer<TKey>? comparer)` |
| L20-O-0744 | Queryable | out-of-scope | `System.Linq.IQueryable System.Linq.Queryable.AsQueryable(System.Collections.IEnumerable source)` |
| L20-O-0745 | Queryable | unresolved | `System.Linq.IQueryable<(System.Int32 Index, TSource Item)> System.Linq.Queryable.Index<TSource>(System.Linq.IQueryable<TSource> source)` |
| L20-O-0746 | Queryable | unresolved | `System.Linq.IQueryable<(TFirst First, TSecond Second)> System.Linq.Queryable.Zip<TFirst, TSecond>(System.Linq.IQueryable<TFirst> source1, System.Collections.Generic.IEnumerable<TSecond> source2)` |
| L20-O-0747 | Queryable | unresolved | `System.Linq.IQueryable<(TFirst First, TSecond Second, TThird Third)> System.Linq.Queryable.Zip<TFirst, TSecond, TThird>(System.Linq.IQueryable<TFirst> source1, System.Collections.Generic.IEnumerable<TSecond> source2, System.Collections.Generic.IEnumerable<TThird> source3)` |
| L20-O-0748 | Queryable | unresolved | `System.Linq.IQueryable<System.Collections.Generic.KeyValuePair<TKey, System.Int32>> System.Linq.Queryable.CountBy<TSource, TKey>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, TKey>> keySelector, System.Collections.Generic.IEqualityComparer<TKey>? comparer = null) where TKey : notnull` |
| L20-O-0749 | Queryable | unresolved | `System.Linq.IQueryable<System.Collections.Generic.KeyValuePair<TKey, TAccumulate>> System.Linq.Queryable.AggregateBy<TSource, TKey, TAccumulate>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, TKey>> keySelector, System.Linq.Expressions.Expression<System.Func<TKey, TAccumulate>> seedSelector, System.Linq.Expressions.Expression<System.Func<TAccumulate, TSource, TAccumulate>> func, System.Collections.Generic.IEqualityComparer<TKey>? keyComparer = null) where TKey : notnull` |
| L20-O-0750 | Queryable | unresolved | `System.Linq.IQueryable<System.Collections.Generic.KeyValuePair<TKey, TAccumulate>> System.Linq.Queryable.AggregateBy<TSource, TKey, TAccumulate>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, TKey>> keySelector, TAccumulate seed, System.Linq.Expressions.Expression<System.Func<TAccumulate, TSource, TAccumulate>> func, System.Collections.Generic.IEqualityComparer<TKey>? keyComparer = null) where TKey : notnull` |
| L20-O-0751 | Queryable | required | `System.Linq.IQueryable<System.Linq.IGrouping<TKey, TElement>> System.Linq.Queryable.GroupBy<TSource, TKey, TElement>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, TKey>> keySelector, System.Linq.Expressions.Expression<System.Func<TSource, TElement>> elementSelector)` |
| L20-O-0752 | Queryable | required | `System.Linq.IQueryable<System.Linq.IGrouping<TKey, TElement>> System.Linq.Queryable.GroupBy<TSource, TKey, TElement>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, TKey>> keySelector, System.Linq.Expressions.Expression<System.Func<TSource, TElement>> elementSelector, System.Collections.Generic.IEqualityComparer<TKey>? comparer)` |
| L20-O-0753 | Queryable | required | `System.Linq.IQueryable<System.Linq.IGrouping<TKey, TSource>> System.Linq.Queryable.GroupBy<TSource, TKey>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, TKey>> keySelector)` |
| L20-O-0754 | Queryable | required | `System.Linq.IQueryable<System.Linq.IGrouping<TKey, TSource>> System.Linq.Queryable.GroupBy<TSource, TKey>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, TKey>> keySelector, System.Collections.Generic.IEqualityComparer<TKey>? comparer)` |
| L20-O-0755 | EFCore | unresolved | `System.Linq.IQueryable<T> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.TagWith<T>(System.Linq.IQueryable<T> source, System.String tag)` |
| L20-O-0756 | EFCore | unresolved | `System.Linq.IQueryable<T> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.TagWithCallSite<T>(System.Linq.IQueryable<T> source, System.String? filePath = null, System.Int32 lineNumber = 0)` |
| L20-O-0757 | Queryable | out-of-scope | `System.Linq.IQueryable<TElement> System.Linq.Queryable.AsQueryable<TElement>(System.Collections.Generic.IEnumerable<TElement> source)` |
| L20-O-0758 | EFCore | unresolved | `System.Linq.IQueryable<TEntity> Microsoft.EntityFrameworkCore.DbSet<TEntity>.AsQueryable()` |
| L20-O-0759 | EFCore | unresolved | `System.Linq.IQueryable<TEntity> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.AsNoTracking<TEntity>(System.Linq.IQueryable<TEntity> source) where TEntity : class` |
| L20-O-0760 | EFCore | unresolved | `System.Linq.IQueryable<TEntity> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.AsNoTrackingWithIdentityResolution<TEntity>(System.Linq.IQueryable<TEntity> source) where TEntity : class` |
| L20-O-0761 | EFCore | out-of-scope | `System.Linq.IQueryable<TEntity> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.AsTracking<TEntity>(System.Linq.IQueryable<TEntity> source) where TEntity : class` |
| L20-O-0762 | EFCore | out-of-scope | `System.Linq.IQueryable<TEntity> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.AsTracking<TEntity>(System.Linq.IQueryable<TEntity> source, Microsoft.EntityFrameworkCore.QueryTrackingBehavior track) where TEntity : class` |
| L20-O-0763 | EFCore | unresolved | `System.Linq.IQueryable<TEntity> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.IgnoreAutoIncludes<TEntity>(System.Linq.IQueryable<TEntity> source) where TEntity : class` |
| L20-O-0764 | EFCore | required | `System.Linq.IQueryable<TEntity> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.IgnoreQueryFilters<TEntity>(System.Linq.IQueryable<TEntity> source) where TEntity : class` |
| L20-O-0765 | EFCore | required | `System.Linq.IQueryable<TEntity> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.IgnoreQueryFilters<TEntity>(System.Linq.IQueryable<TEntity> source, System.Collections.Generic.IReadOnlyCollection<System.String> filterKeys) where TEntity : class` |
| L20-O-0766 | EFCore | required | `System.Linq.IQueryable<TEntity> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.Include<TEntity>(System.Linq.IQueryable<TEntity> source, System.String navigationPropertyPath) where TEntity : class` |
| L20-O-0767 | EFCore | required | `System.Linq.IQueryable<TEntity> Microsoft.EntityFrameworkCore.RelationalQueryableExtensions.AsSingleQuery<TEntity>(System.Linq.IQueryable<TEntity> source) where TEntity : class` |
| L20-O-0768 | EFCore | required | `System.Linq.IQueryable<TEntity> Microsoft.EntityFrameworkCore.RelationalQueryableExtensions.AsSplitQuery<TEntity>(System.Linq.IQueryable<TEntity> source) where TEntity : class` |
| L20-O-0769 | EFCore | required | `System.Linq.IQueryable<TEntity> Microsoft.EntityFrameworkCore.RelationalQueryableExtensions.FromSql<TEntity>(Microsoft.EntityFrameworkCore.DbSet<TEntity> source, System.FormattableString sql) where TEntity : class` |
| L20-O-0770 | EFCore | required | `System.Linq.IQueryable<TEntity> Microsoft.EntityFrameworkCore.RelationalQueryableExtensions.FromSqlInterpolated<TEntity>(Microsoft.EntityFrameworkCore.DbSet<TEntity> source, System.FormattableString sql) where TEntity : class` |
| L20-O-0771 | EFCore | required | `System.Linq.IQueryable<TEntity> Microsoft.EntityFrameworkCore.RelationalQueryableExtensions.FromSqlRaw<TEntity>(Microsoft.EntityFrameworkCore.DbSet<TEntity> source, System.String sql, params System.Object?[] parameters) where TEntity : class` |
| L20-O-0772 | Queryable | unresolved | `System.Linq.IQueryable<TResult> System.Linq.Queryable.Cast<TResult>(System.Linq.IQueryable source)` |
| L20-O-0773 | Queryable | required | `System.Linq.IQueryable<TResult> System.Linq.Queryable.GroupBy<TSource, TKey, TElement, TResult>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, TKey>> keySelector, System.Linq.Expressions.Expression<System.Func<TSource, TElement>> elementSelector, System.Linq.Expressions.Expression<System.Func<TKey, System.Collections.Generic.IEnumerable<TElement>, TResult>> resultSelector)` |
| L20-O-0774 | Queryable | required | `System.Linq.IQueryable<TResult> System.Linq.Queryable.GroupBy<TSource, TKey, TElement, TResult>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, TKey>> keySelector, System.Linq.Expressions.Expression<System.Func<TSource, TElement>> elementSelector, System.Linq.Expressions.Expression<System.Func<TKey, System.Collections.Generic.IEnumerable<TElement>, TResult>> resultSelector, System.Collections.Generic.IEqualityComparer<TKey>? comparer)` |
| L20-O-0775 | Queryable | required | `System.Linq.IQueryable<TResult> System.Linq.Queryable.GroupBy<TSource, TKey, TResult>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, TKey>> keySelector, System.Linq.Expressions.Expression<System.Func<TKey, System.Collections.Generic.IEnumerable<TSource>, TResult>> resultSelector)` |
| L20-O-0776 | Queryable | required | `System.Linq.IQueryable<TResult> System.Linq.Queryable.GroupBy<TSource, TKey, TResult>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, TKey>> keySelector, System.Linq.Expressions.Expression<System.Func<TKey, System.Collections.Generic.IEnumerable<TSource>, TResult>> resultSelector, System.Collections.Generic.IEqualityComparer<TKey>? comparer)` |
| L20-O-0777 | Queryable | required | `System.Linq.IQueryable<TResult> System.Linq.Queryable.GroupJoin<TOuter, TInner, TKey, TResult>(System.Linq.IQueryable<TOuter> outer, System.Collections.Generic.IEnumerable<TInner> inner, System.Linq.Expressions.Expression<System.Func<TOuter, TKey>> outerKeySelector, System.Linq.Expressions.Expression<System.Func<TInner, TKey>> innerKeySelector, System.Linq.Expressions.Expression<System.Func<TOuter, System.Collections.Generic.IEnumerable<TInner>, TResult>> resultSelector)` |
| L20-O-0778 | Queryable | required | `System.Linq.IQueryable<TResult> System.Linq.Queryable.GroupJoin<TOuter, TInner, TKey, TResult>(System.Linq.IQueryable<TOuter> outer, System.Collections.Generic.IEnumerable<TInner> inner, System.Linq.Expressions.Expression<System.Func<TOuter, TKey>> outerKeySelector, System.Linq.Expressions.Expression<System.Func<TInner, TKey>> innerKeySelector, System.Linq.Expressions.Expression<System.Func<TOuter, System.Collections.Generic.IEnumerable<TInner>, TResult>> resultSelector, System.Collections.Generic.IEqualityComparer<TKey>? comparer)` |
| L20-O-0779 | Queryable | required | `System.Linq.IQueryable<TResult> System.Linq.Queryable.Join<TOuter, TInner, TKey, TResult>(System.Linq.IQueryable<TOuter> outer, System.Collections.Generic.IEnumerable<TInner> inner, System.Linq.Expressions.Expression<System.Func<TOuter, TKey>> outerKeySelector, System.Linq.Expressions.Expression<System.Func<TInner, TKey>> innerKeySelector, System.Linq.Expressions.Expression<System.Func<TOuter, TInner, TResult>> resultSelector)` |
| L20-O-0780 | Queryable | required | `System.Linq.IQueryable<TResult> System.Linq.Queryable.Join<TOuter, TInner, TKey, TResult>(System.Linq.IQueryable<TOuter> outer, System.Collections.Generic.IEnumerable<TInner> inner, System.Linq.Expressions.Expression<System.Func<TOuter, TKey>> outerKeySelector, System.Linq.Expressions.Expression<System.Func<TInner, TKey>> innerKeySelector, System.Linq.Expressions.Expression<System.Func<TOuter, TInner, TResult>> resultSelector, System.Collections.Generic.IEqualityComparer<TKey>? comparer)` |
| L20-O-0781 | Queryable | unresolved | `System.Linq.IQueryable<TResult> System.Linq.Queryable.LeftJoin<TOuter, TInner, TKey, TResult>(System.Linq.IQueryable<TOuter> outer, System.Collections.Generic.IEnumerable<TInner> inner, System.Linq.Expressions.Expression<System.Func<TOuter, TKey>> outerKeySelector, System.Linq.Expressions.Expression<System.Func<TInner, TKey>> innerKeySelector, System.Linq.Expressions.Expression<System.Func<TOuter, TInner?, TResult>> resultSelector)` |
| L20-O-0782 | Queryable | unresolved | `System.Linq.IQueryable<TResult> System.Linq.Queryable.LeftJoin<TOuter, TInner, TKey, TResult>(System.Linq.IQueryable<TOuter> outer, System.Collections.Generic.IEnumerable<TInner> inner, System.Linq.Expressions.Expression<System.Func<TOuter, TKey>> outerKeySelector, System.Linq.Expressions.Expression<System.Func<TInner, TKey>> innerKeySelector, System.Linq.Expressions.Expression<System.Func<TOuter, TInner?, TResult>> resultSelector, System.Collections.Generic.IEqualityComparer<TKey>? comparer)` |
| L20-O-0783 | Queryable | unresolved | `System.Linq.IQueryable<TResult> System.Linq.Queryable.OfType<TResult>(System.Linq.IQueryable source)` |
| L20-O-0784 | Queryable | unresolved | `System.Linq.IQueryable<TResult> System.Linq.Queryable.RightJoin<TOuter, TInner, TKey, TResult>(System.Linq.IQueryable<TOuter> outer, System.Collections.Generic.IEnumerable<TInner> inner, System.Linq.Expressions.Expression<System.Func<TOuter, TKey>> outerKeySelector, System.Linq.Expressions.Expression<System.Func<TInner, TKey>> innerKeySelector, System.Linq.Expressions.Expression<System.Func<TOuter?, TInner, TResult>> resultSelector)` |
| L20-O-0785 | Queryable | unresolved | `System.Linq.IQueryable<TResult> System.Linq.Queryable.RightJoin<TOuter, TInner, TKey, TResult>(System.Linq.IQueryable<TOuter> outer, System.Collections.Generic.IEnumerable<TInner> inner, System.Linq.Expressions.Expression<System.Func<TOuter, TKey>> outerKeySelector, System.Linq.Expressions.Expression<System.Func<TInner, TKey>> innerKeySelector, System.Linq.Expressions.Expression<System.Func<TOuter?, TInner, TResult>> resultSelector, System.Collections.Generic.IEqualityComparer<TKey>? comparer)` |
| L20-O-0786 | Queryable | required | `System.Linq.IQueryable<TResult> System.Linq.Queryable.Select<TSource, TResult>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Int32, TResult>> selector)` |
| L20-O-0787 | Queryable | required | `System.Linq.IQueryable<TResult> System.Linq.Queryable.Select<TSource, TResult>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, TResult>> selector)` |
| L20-O-0788 | Queryable | required | `System.Linq.IQueryable<TResult> System.Linq.Queryable.SelectMany<TSource, TCollection, TResult>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Collections.Generic.IEnumerable<TCollection>>> collectionSelector, System.Linq.Expressions.Expression<System.Func<TSource, TCollection, TResult>> resultSelector)` |
| L20-O-0789 | Queryable | required | `System.Linq.IQueryable<TResult> System.Linq.Queryable.SelectMany<TSource, TCollection, TResult>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Int32, System.Collections.Generic.IEnumerable<TCollection>>> collectionSelector, System.Linq.Expressions.Expression<System.Func<TSource, TCollection, TResult>> resultSelector)` |
| L20-O-0790 | Queryable | required | `System.Linq.IQueryable<TResult> System.Linq.Queryable.SelectMany<TSource, TResult>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Collections.Generic.IEnumerable<TResult>>> selector)` |
| L20-O-0791 | Queryable | required | `System.Linq.IQueryable<TResult> System.Linq.Queryable.SelectMany<TSource, TResult>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Int32, System.Collections.Generic.IEnumerable<TResult>>> selector)` |
| L20-O-0792 | Queryable | unresolved | `System.Linq.IQueryable<TResult> System.Linq.Queryable.Zip<TFirst, TSecond, TResult>(System.Linq.IQueryable<TFirst> source1, System.Collections.Generic.IEnumerable<TSecond> source2, System.Linq.Expressions.Expression<System.Func<TFirst, TSecond, TResult>> resultSelector)` |
| L20-O-0793 | Queryable | unresolved | `System.Linq.IQueryable<TSource> System.Linq.Queryable.Append<TSource>(System.Linq.IQueryable<TSource> source, TSource element)` |
| L20-O-0794 | Queryable | required | `System.Linq.IQueryable<TSource> System.Linq.Queryable.Concat<TSource>(System.Linq.IQueryable<TSource> source1, System.Collections.Generic.IEnumerable<TSource> source2)` |
| L20-O-0795 | Queryable | required | `System.Linq.IQueryable<TSource> System.Linq.Queryable.DefaultIfEmpty<TSource>(System.Linq.IQueryable<TSource> source, TSource defaultValue)` |
| L20-O-0796 | Queryable | required | `System.Linq.IQueryable<TSource> System.Linq.Queryable.Distinct<TSource>(System.Linq.IQueryable<TSource> source)` |
| L20-O-0797 | Queryable | required | `System.Linq.IQueryable<TSource> System.Linq.Queryable.Distinct<TSource>(System.Linq.IQueryable<TSource> source, System.Collections.Generic.IEqualityComparer<TSource>? comparer)` |
| L20-O-0798 | Queryable | unresolved | `System.Linq.IQueryable<TSource> System.Linq.Queryable.DistinctBy<TSource, TKey>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, TKey>> keySelector)` |
| L20-O-0799 | Queryable | unresolved | `System.Linq.IQueryable<TSource> System.Linq.Queryable.DistinctBy<TSource, TKey>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, TKey>> keySelector, System.Collections.Generic.IEqualityComparer<TKey>? comparer)` |
| L20-O-0800 | Queryable | required | `System.Linq.IQueryable<TSource> System.Linq.Queryable.Except<TSource>(System.Linq.IQueryable<TSource> source1, System.Collections.Generic.IEnumerable<TSource> source2)` |
| L20-O-0801 | Queryable | required | `System.Linq.IQueryable<TSource> System.Linq.Queryable.Except<TSource>(System.Linq.IQueryable<TSource> source1, System.Collections.Generic.IEnumerable<TSource> source2, System.Collections.Generic.IEqualityComparer<TSource>? comparer)` |
| L20-O-0802 | Queryable | unresolved | `System.Linq.IQueryable<TSource> System.Linq.Queryable.ExceptBy<TSource, TKey>(System.Linq.IQueryable<TSource> source1, System.Collections.Generic.IEnumerable<TKey> source2, System.Linq.Expressions.Expression<System.Func<TSource, TKey>> keySelector)` |
| L20-O-0803 | Queryable | unresolved | `System.Linq.IQueryable<TSource> System.Linq.Queryable.ExceptBy<TSource, TKey>(System.Linq.IQueryable<TSource> source1, System.Collections.Generic.IEnumerable<TKey> source2, System.Linq.Expressions.Expression<System.Func<TSource, TKey>> keySelector, System.Collections.Generic.IEqualityComparer<TKey>? comparer)` |
| L20-O-0804 | Queryable | required | `System.Linq.IQueryable<TSource> System.Linq.Queryable.Intersect<TSource>(System.Linq.IQueryable<TSource> source1, System.Collections.Generic.IEnumerable<TSource> source2)` |
| L20-O-0805 | Queryable | required | `System.Linq.IQueryable<TSource> System.Linq.Queryable.Intersect<TSource>(System.Linq.IQueryable<TSource> source1, System.Collections.Generic.IEnumerable<TSource> source2, System.Collections.Generic.IEqualityComparer<TSource>? comparer)` |
| L20-O-0806 | Queryable | unresolved | `System.Linq.IQueryable<TSource> System.Linq.Queryable.IntersectBy<TSource, TKey>(System.Linq.IQueryable<TSource> source1, System.Collections.Generic.IEnumerable<TKey> source2, System.Linq.Expressions.Expression<System.Func<TSource, TKey>> keySelector)` |
| L20-O-0807 | Queryable | unresolved | `System.Linq.IQueryable<TSource> System.Linq.Queryable.IntersectBy<TSource, TKey>(System.Linq.IQueryable<TSource> source1, System.Collections.Generic.IEnumerable<TKey> source2, System.Linq.Expressions.Expression<System.Func<TSource, TKey>> keySelector, System.Collections.Generic.IEqualityComparer<TKey>? comparer)` |
| L20-O-0808 | Queryable | unresolved | `System.Linq.IQueryable<TSource> System.Linq.Queryable.Prepend<TSource>(System.Linq.IQueryable<TSource> source, TSource element)` |
| L20-O-0809 | Queryable | unresolved | `System.Linq.IQueryable<TSource> System.Linq.Queryable.Reverse<TSource>(System.Linq.IQueryable<TSource> source)` |
| L20-O-0810 | Queryable | unresolved | `System.Linq.IQueryable<TSource> System.Linq.Queryable.Shuffle<TSource>(System.Linq.IQueryable<TSource> source)` |
| L20-O-0811 | Queryable | required | `System.Linq.IQueryable<TSource> System.Linq.Queryable.Skip<TSource>(System.Linq.IQueryable<TSource> source, System.Int32 count)` |
| L20-O-0812 | Queryable | unresolved | `System.Linq.IQueryable<TSource> System.Linq.Queryable.SkipLast<TSource>(System.Linq.IQueryable<TSource> source, System.Int32 count)` |
| L20-O-0813 | Queryable | unresolved | `System.Linq.IQueryable<TSource> System.Linq.Queryable.SkipWhile<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Boolean>> predicate)` |
| L20-O-0814 | Queryable | unresolved | `System.Linq.IQueryable<TSource> System.Linq.Queryable.SkipWhile<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Int32, System.Boolean>> predicate)` |
| L20-O-0815 | Queryable | required | `System.Linq.IQueryable<TSource> System.Linq.Queryable.Take<TSource>(System.Linq.IQueryable<TSource> source, System.Int32 count)` |
| L20-O-0816 | Queryable | required | `System.Linq.IQueryable<TSource> System.Linq.Queryable.Take<TSource>(System.Linq.IQueryable<TSource> source, System.Range range)` |
| L20-O-0817 | Queryable | unresolved | `System.Linq.IQueryable<TSource> System.Linq.Queryable.TakeLast<TSource>(System.Linq.IQueryable<TSource> source, System.Int32 count)` |
| L20-O-0818 | Queryable | unresolved | `System.Linq.IQueryable<TSource> System.Linq.Queryable.TakeWhile<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Boolean>> predicate)` |
| L20-O-0819 | Queryable | unresolved | `System.Linq.IQueryable<TSource> System.Linq.Queryable.TakeWhile<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Int32, System.Boolean>> predicate)` |
| L20-O-0820 | Queryable | required | `System.Linq.IQueryable<TSource> System.Linq.Queryable.Union<TSource>(System.Linq.IQueryable<TSource> source1, System.Collections.Generic.IEnumerable<TSource> source2)` |
| L20-O-0821 | Queryable | required | `System.Linq.IQueryable<TSource> System.Linq.Queryable.Union<TSource>(System.Linq.IQueryable<TSource> source1, System.Collections.Generic.IEnumerable<TSource> source2, System.Collections.Generic.IEqualityComparer<TSource>? comparer)` |
| L20-O-0822 | Queryable | unresolved | `System.Linq.IQueryable<TSource> System.Linq.Queryable.UnionBy<TSource, TKey>(System.Linq.IQueryable<TSource> source1, System.Collections.Generic.IEnumerable<TSource> source2, System.Linq.Expressions.Expression<System.Func<TSource, TKey>> keySelector)` |
| L20-O-0823 | Queryable | unresolved | `System.Linq.IQueryable<TSource> System.Linq.Queryable.UnionBy<TSource, TKey>(System.Linq.IQueryable<TSource> source1, System.Collections.Generic.IEnumerable<TSource> source2, System.Linq.Expressions.Expression<System.Func<TSource, TKey>> keySelector, System.Collections.Generic.IEqualityComparer<TKey>? comparer)` |
| L20-O-0824 | Queryable | required | `System.Linq.IQueryable<TSource> System.Linq.Queryable.Where<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Boolean>> predicate)` |
| L20-O-0825 | Queryable | required | `System.Linq.IQueryable<TSource> System.Linq.Queryable.Where<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Int32, System.Boolean>> predicate)` |
| L20-O-0826 | Queryable | required | `System.Linq.IQueryable<TSource?> System.Linq.Queryable.DefaultIfEmpty<TSource>(System.Linq.IQueryable<TSource> source)` |
| L20-O-0827 | Queryable | unresolved | `System.Linq.IQueryable<TSource[]> System.Linq.Queryable.Chunk<TSource>(System.Linq.IQueryable<TSource> source, System.Int32 size)` |
| L20-O-0828 | ProviderEF | unresolved | `System.Net.IPAddress Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.Broadcast(Microsoft.EntityFrameworkCore.DbFunctions _, (System.Net.IPAddress Address, System.Int32 Subnet) cidr)` |
| L20-O-0829 | ProviderEF | unresolved | `System.Net.IPAddress Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.HostMask(Microsoft.EntityFrameworkCore.DbFunctions _, (System.Net.IPAddress Address, System.Int32 Subnet) cidr)` |
| L20-O-0830 | ProviderEF | unresolved | `System.Net.IPAddress Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.Netmask(Microsoft.EntityFrameworkCore.DbFunctions _, (System.Net.IPAddress Address, System.Int32 Subnet) cidr)` |
| L20-O-0831 | ProviderEF | unresolved | `System.Net.IPNetwork Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.Merge(Microsoft.EntityFrameworkCore.DbFunctions _, NpgsqlTypes.NpgsqlInet inet, NpgsqlTypes.NpgsqlInet other)` |
| L20-O-0832 | ProviderEF | unresolved | `System.Net.IPNetwork Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.Network(Microsoft.EntityFrameworkCore.DbFunctions _, NpgsqlTypes.NpgsqlInet inet)` |
| L20-O-0833 | ProviderEF | unresolved | `System.Net.IPNetwork Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.SetMaskLength(Microsoft.EntityFrameworkCore.DbFunctions _, System.Net.IPNetwork cidr, System.Int32 length)` |
| L20-O-0834 | ProviderEF | unresolved | `System.Net.NetworkInformation.PhysicalAddress Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.BitwiseAnd(Microsoft.EntityFrameworkCore.DbFunctions _, System.Net.NetworkInformation.PhysicalAddress macaddr, System.Net.NetworkInformation.PhysicalAddress other)` |
| L20-O-0835 | ProviderEF | unresolved | `System.Net.NetworkInformation.PhysicalAddress Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.BitwiseNot(Microsoft.EntityFrameworkCore.DbFunctions _, System.Net.NetworkInformation.PhysicalAddress macaddr)` |
| L20-O-0836 | ProviderEF | unresolved | `System.Net.NetworkInformation.PhysicalAddress Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.BitwiseOr(Microsoft.EntityFrameworkCore.DbFunctions _, System.Net.NetworkInformation.PhysicalAddress macaddr, System.Net.NetworkInformation.PhysicalAddress other)` |
| L20-O-0837 | ProviderEF | unresolved | `System.Net.NetworkInformation.PhysicalAddress Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.Set7BitMac8(Microsoft.EntityFrameworkCore.DbFunctions _, System.Net.NetworkInformation.PhysicalAddress macAddress)` |
| L20-O-0838 | ProviderEF | unresolved | `System.Net.NetworkInformation.PhysicalAddress Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.Truncate(Microsoft.EntityFrameworkCore.DbFunctions _, System.Net.NetworkInformation.PhysicalAddress macAddress)` |
| L20-O-0839 | Enumerable | unresolved | `System.Single System.Linq.Enumerable.Average(System.Collections.Generic.IEnumerable<System.Single> source)` |
| L20-O-0840 | Enumerable | unresolved | `System.Single System.Linq.Enumerable.Average<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Single> selector)` |
| L20-O-0841 | Enumerable | unresolved | `System.Single System.Linq.Enumerable.Max(System.Collections.Generic.IEnumerable<System.Single> source)` |
| L20-O-0842 | Enumerable | unresolved | `System.Single System.Linq.Enumerable.Max<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Single> selector)` |
| L20-O-0843 | Enumerable | unresolved | `System.Single System.Linq.Enumerable.Min(System.Collections.Generic.IEnumerable<System.Single> source)` |
| L20-O-0844 | Enumerable | unresolved | `System.Single System.Linq.Enumerable.Min<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Single> selector)` |
| L20-O-0845 | Enumerable | unresolved | `System.Single System.Linq.Enumerable.Sum(System.Collections.Generic.IEnumerable<System.Single> source)` |
| L20-O-0846 | Enumerable | unresolved | `System.Single System.Linq.Enumerable.Sum<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Single> selector)` |
| L20-O-0847 | Queryable | required | `System.Single System.Linq.Queryable.Average(System.Linq.IQueryable<System.Single> source)` |
| L20-O-0848 | Queryable | required | `System.Single System.Linq.Queryable.Average<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Single>> selector)` |
| L20-O-0849 | Queryable | required | `System.Single System.Linq.Queryable.Sum(System.Linq.IQueryable<System.Single> source)` |
| L20-O-0850 | Queryable | required | `System.Single System.Linq.Queryable.Sum<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Single>> selector)` |
| L20-O-0851 | Enumerable | unresolved | `System.Single? System.Linq.Enumerable.Average(System.Collections.Generic.IEnumerable<System.Single?> source)` |
| L20-O-0852 | Enumerable | unresolved | `System.Single? System.Linq.Enumerable.Average<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Single?> selector)` |
| L20-O-0853 | Enumerable | unresolved | `System.Single? System.Linq.Enumerable.Max(System.Collections.Generic.IEnumerable<System.Single?> source)` |
| L20-O-0854 | Enumerable | unresolved | `System.Single? System.Linq.Enumerable.Max<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Single?> selector)` |
| L20-O-0855 | Enumerable | unresolved | `System.Single? System.Linq.Enumerable.Min(System.Collections.Generic.IEnumerable<System.Single?> source)` |
| L20-O-0856 | Enumerable | unresolved | `System.Single? System.Linq.Enumerable.Min<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Single?> selector)` |
| L20-O-0857 | Enumerable | unresolved | `System.Single? System.Linq.Enumerable.Sum(System.Collections.Generic.IEnumerable<System.Single?> source)` |
| L20-O-0858 | Enumerable | unresolved | `System.Single? System.Linq.Enumerable.Sum<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Single?> selector)` |
| L20-O-0859 | Queryable | required | `System.Single? System.Linq.Queryable.Average(System.Linq.IQueryable<System.Single?> source)` |
| L20-O-0860 | Queryable | required | `System.Single? System.Linq.Queryable.Average<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Single?>> selector)` |
| L20-O-0861 | Queryable | required | `System.Single? System.Linq.Queryable.Sum(System.Linq.IQueryable<System.Single?> source)` |
| L20-O-0862 | Queryable | required | `System.Single? System.Linq.Queryable.Sum<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Single?>> selector)` |
| L20-O-0863 | EFCore | unresolved | `System.String Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ToQueryString(System.Linq.IQueryable source)` |
| L20-O-0864 | ProviderEF | unresolved | `System.String Microsoft.EntityFrameworkCore.NpgsqlAggregateDbFunctionsExtensions.JsonObjectAgg<T1, T2>(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<(T1, T2)> keyValuePairs)` |
| L20-O-0865 | ProviderEF | unresolved | `System.String Microsoft.EntityFrameworkCore.NpgsqlAggregateDbFunctionsExtensions.JsonbObjectAgg<T1, T2>(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<(T1, T2)> keyValuePairs)` |
| L20-O-0866 | ProviderEF | unresolved | `System.String Microsoft.EntityFrameworkCore.NpgsqlDbFunctionsExtensions.Reverse(Microsoft.EntityFrameworkCore.DbFunctions _, System.String value)` |
| L20-O-0867 | ProviderEF | unresolved | `System.String Microsoft.EntityFrameworkCore.NpgsqlFullTextSearchDbFunctionsExtensions.Unaccent(Microsoft.EntityFrameworkCore.DbFunctions _, System.String regDictionary, System.String text)` |
| L20-O-0868 | ProviderEF | unresolved | `System.String Microsoft.EntityFrameworkCore.NpgsqlFullTextSearchDbFunctionsExtensions.Unaccent(Microsoft.EntityFrameworkCore.DbFunctions _, System.String text)` |
| L20-O-0869 | ProviderEF | unresolved | `System.String Microsoft.EntityFrameworkCore.NpgsqlFuzzyStringMatchDbFunctionsExtensions.FuzzyStringMatchDoubleMetaphone(Microsoft.EntityFrameworkCore.DbFunctions _, System.String text)` |
| L20-O-0870 | ProviderEF | unresolved | `System.String Microsoft.EntityFrameworkCore.NpgsqlFuzzyStringMatchDbFunctionsExtensions.FuzzyStringMatchDoubleMetaphoneAlt(Microsoft.EntityFrameworkCore.DbFunctions _, System.String text)` |
| L20-O-0871 | ProviderEF | unresolved | `System.String Microsoft.EntityFrameworkCore.NpgsqlFuzzyStringMatchDbFunctionsExtensions.FuzzyStringMatchMetaphone(Microsoft.EntityFrameworkCore.DbFunctions _, System.String text, System.Int32 maximumOutputLength)` |
| L20-O-0872 | ProviderEF | unresolved | `System.String Microsoft.EntityFrameworkCore.NpgsqlFuzzyStringMatchDbFunctionsExtensions.FuzzyStringMatchSoundex(Microsoft.EntityFrameworkCore.DbFunctions _, System.String text)` |
| L20-O-0873 | ProviderEF | unresolved | `System.String Microsoft.EntityFrameworkCore.NpgsqlJsonDbFunctionsExtensions.JsonTypeof(Microsoft.EntityFrameworkCore.DbFunctions _, System.Object json)` |
| L20-O-0874 | ProviderEF | unresolved | `System.String Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.Abbreviate(Microsoft.EntityFrameworkCore.DbFunctions _, (System.Net.IPAddress Address, System.Int32 Subnet) cidr)` |
| L20-O-0875 | ProviderEF | unresolved | `System.String Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.Abbreviate(Microsoft.EntityFrameworkCore.DbFunctions _, NpgsqlTypes.NpgsqlCidr cidr)` |
| L20-O-0876 | ProviderEF | unresolved | `System.String Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.Abbreviate(Microsoft.EntityFrameworkCore.DbFunctions _, NpgsqlTypes.NpgsqlInet inet)` |
| L20-O-0877 | ProviderEF | unresolved | `System.String Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.Abbreviate(Microsoft.EntityFrameworkCore.DbFunctions _, System.Net.IPNetwork cidr)` |
| L20-O-0878 | ProviderEF | unresolved | `System.String Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.Host(Microsoft.EntityFrameworkCore.DbFunctions _, (System.Net.IPAddress Address, System.Int32 Subnet) cidr)` |
| L20-O-0879 | ProviderEF | unresolved | `System.String Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.Host(Microsoft.EntityFrameworkCore.DbFunctions _, NpgsqlTypes.NpgsqlInet inet)` |
| L20-O-0880 | ProviderEF | unresolved | `System.String Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.Text(Microsoft.EntityFrameworkCore.DbFunctions _, (System.Net.IPAddress Address, System.Int32 Subnet) cidr)` |
| L20-O-0881 | ProviderEF | unresolved | `System.String Microsoft.EntityFrameworkCore.NpgsqlNetworkDbFunctionsExtensions.Text(Microsoft.EntityFrameworkCore.DbFunctions _, NpgsqlTypes.NpgsqlInet inet)` |
| L20-O-0882 | ProviderEF | unresolved | `System.String Microsoft.EntityFrameworkCore.SqliteDbFunctionsExtensions.Hex(Microsoft.EntityFrameworkCore.DbFunctions _, System.Byte[] bytes)` |
| L20-O-0883 | EFCore | unresolved | `System.String? Microsoft.EntityFrameworkCore.DbSet<TEntity>.ToString()` |
| L20-O-0884 | ProviderEF | unresolved | `System.String[] Microsoft.EntityFrameworkCore.NpgsqlDbFunctionsExtensions.StringToArray(Microsoft.EntityFrameworkCore.DbFunctions _, System.String value, System.String delimiter)` |
| L20-O-0885 | ProviderEF | unresolved | `System.String[] Microsoft.EntityFrameworkCore.NpgsqlDbFunctionsExtensions.StringToArray(Microsoft.EntityFrameworkCore.DbFunctions _, System.String value, System.String delimiter, System.String nullString)` |
| L20-O-0886 | ProviderEF | unresolved | `System.String[] Microsoft.EntityFrameworkCore.NpgsqlTrigramsDbFunctionsExtensions.TrigramsShow(Microsoft.EntityFrameworkCore.DbFunctions _, System.String text)` |
| L20-O-0887 | EFCore | out-of-scope | `System.Threading.Tasks.Task Microsoft.EntityFrameworkCore.DbSet<TEntity>.AddRangeAsync(System.Collections.Generic.IEnumerable<TEntity> entities, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0888 | EFCore | out-of-scope | `System.Threading.Tasks.Task Microsoft.EntityFrameworkCore.DbSet<TEntity>.AddRangeAsync(params TEntity[] entities)` |
| L20-O-0889 | EFCore | unresolved | `System.Threading.Tasks.Task Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ForEachAsync<T>(System.Linq.IQueryable<T> source, System.Action<T> action, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0890 | EFCore | out-of-scope | `System.Threading.Tasks.Task Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.LoadAsync<TSource>(System.Linq.IQueryable<TSource> source, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0891 | EFCore | required | `System.Threading.Tasks.Task<System.Boolean> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.AllAsync<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Boolean>> predicate, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0892 | EFCore | required | `System.Threading.Tasks.Task<System.Boolean> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.AnyAsync<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Boolean>> predicate, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0893 | EFCore | required | `System.Threading.Tasks.Task<System.Boolean> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.AnyAsync<TSource>(System.Linq.IQueryable<TSource> source, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0894 | EFCore | required | `System.Threading.Tasks.Task<System.Boolean> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ContainsAsync<TSource>(System.Linq.IQueryable<TSource> source, TSource item, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0895 | EFCore | unresolved | `System.Threading.Tasks.Task<System.Collections.Generic.Dictionary<TKey, TElement>> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ToDictionaryAsync<TSource, TKey, TElement>(System.Linq.IQueryable<TSource> source, System.Func<TSource, TKey> keySelector, System.Func<TSource, TElement> elementSelector, System.Collections.Generic.IEqualityComparer<TKey>? comparer, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) where TKey : notnull` |
| L20-O-0896 | EFCore | unresolved | `System.Threading.Tasks.Task<System.Collections.Generic.Dictionary<TKey, TElement>> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ToDictionaryAsync<TSource, TKey, TElement>(System.Linq.IQueryable<TSource> source, System.Func<TSource, TKey> keySelector, System.Func<TSource, TElement> elementSelector, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) where TKey : notnull` |
| L20-O-0897 | EFCore | unresolved | `System.Threading.Tasks.Task<System.Collections.Generic.Dictionary<TKey, TSource>> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ToDictionaryAsync<TSource, TKey>(System.Linq.IQueryable<TSource> source, System.Func<TSource, TKey> keySelector, System.Collections.Generic.IEqualityComparer<TKey> comparer, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) where TKey : notnull` |
| L20-O-0898 | EFCore | unresolved | `System.Threading.Tasks.Task<System.Collections.Generic.Dictionary<TKey, TSource>> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ToDictionaryAsync<TSource, TKey>(System.Linq.IQueryable<TSource> source, System.Func<TSource, TKey> keySelector, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken)) where TKey : notnull` |
| L20-O-0899 | EFCore | unresolved | `System.Threading.Tasks.Task<System.Collections.Generic.HashSet<TSource>> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ToHashSetAsync<TSource>(System.Linq.IQueryable<TSource> source, System.Collections.Generic.IEqualityComparer<TSource>? comparer, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0900 | EFCore | unresolved | `System.Threading.Tasks.Task<System.Collections.Generic.HashSet<TSource>> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ToHashSetAsync<TSource>(System.Linq.IQueryable<TSource> source, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0901 | EFCore | required | `System.Threading.Tasks.Task<System.Collections.Generic.List<TSource>> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ToListAsync<TSource>(System.Linq.IQueryable<TSource> source, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0902 | EFCore | required | `System.Threading.Tasks.Task<System.Decimal> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.AverageAsync(System.Linq.IQueryable<System.Decimal> source, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0903 | EFCore | required | `System.Threading.Tasks.Task<System.Decimal> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.AverageAsync<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Decimal>> selector, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0904 | EFCore | required | `System.Threading.Tasks.Task<System.Decimal> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.SumAsync(System.Linq.IQueryable<System.Decimal> source, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0905 | EFCore | required | `System.Threading.Tasks.Task<System.Decimal> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.SumAsync<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Decimal>> selector, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0906 | EFCore | required | `System.Threading.Tasks.Task<System.Decimal?> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.AverageAsync(System.Linq.IQueryable<System.Decimal?> source, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0907 | EFCore | required | `System.Threading.Tasks.Task<System.Decimal?> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.AverageAsync<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Decimal?>> selector, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0908 | EFCore | required | `System.Threading.Tasks.Task<System.Decimal?> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.SumAsync(System.Linq.IQueryable<System.Decimal?> source, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0909 | EFCore | required | `System.Threading.Tasks.Task<System.Decimal?> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.SumAsync<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Decimal?>> selector, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0910 | EFCore | required | `System.Threading.Tasks.Task<System.Double> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.AverageAsync(System.Linq.IQueryable<System.Double> source, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0911 | EFCore | required | `System.Threading.Tasks.Task<System.Double> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.AverageAsync(System.Linq.IQueryable<System.Int32> source, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0912 | EFCore | required | `System.Threading.Tasks.Task<System.Double> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.AverageAsync(System.Linq.IQueryable<System.Int64> source, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0913 | EFCore | required | `System.Threading.Tasks.Task<System.Double> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.AverageAsync<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Double>> selector, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0914 | EFCore | required | `System.Threading.Tasks.Task<System.Double> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.AverageAsync<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Int32>> selector, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0915 | EFCore | required | `System.Threading.Tasks.Task<System.Double> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.AverageAsync<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Int64>> selector, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0916 | EFCore | required | `System.Threading.Tasks.Task<System.Double> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.SumAsync(System.Linq.IQueryable<System.Double> source, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0917 | EFCore | required | `System.Threading.Tasks.Task<System.Double> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.SumAsync<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Double>> selector, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0918 | EFCore | required | `System.Threading.Tasks.Task<System.Double?> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.AverageAsync(System.Linq.IQueryable<System.Double?> source, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0919 | EFCore | required | `System.Threading.Tasks.Task<System.Double?> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.AverageAsync(System.Linq.IQueryable<System.Int32?> source, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0920 | EFCore | required | `System.Threading.Tasks.Task<System.Double?> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.AverageAsync(System.Linq.IQueryable<System.Int64?> source, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0921 | EFCore | required | `System.Threading.Tasks.Task<System.Double?> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.AverageAsync<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Double?>> selector, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0922 | EFCore | required | `System.Threading.Tasks.Task<System.Double?> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.AverageAsync<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Int32?>> selector, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0923 | EFCore | required | `System.Threading.Tasks.Task<System.Double?> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.AverageAsync<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Int64?>> selector, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0924 | EFCore | required | `System.Threading.Tasks.Task<System.Double?> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.SumAsync(System.Linq.IQueryable<System.Double?> source, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0925 | EFCore | required | `System.Threading.Tasks.Task<System.Double?> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.SumAsync<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Double?>> selector, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0926 | EFCore | required | `System.Threading.Tasks.Task<System.Int32> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.CountAsync<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Boolean>> predicate, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0927 | EFCore | required | `System.Threading.Tasks.Task<System.Int32> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.CountAsync<TSource>(System.Linq.IQueryable<TSource> source, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0928 | EFCore | out-of-scope | `System.Threading.Tasks.Task<System.Int32> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ExecuteDeleteAsync<TSource>(System.Linq.IQueryable<TSource> source, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0929 | EFCore | out-of-scope | `System.Threading.Tasks.Task<System.Int32> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ExecuteUpdateAsync<TSource>(System.Linq.IQueryable<TSource> source, System.Action<Microsoft.EntityFrameworkCore.Query.UpdateSettersBuilder<TSource>> setPropertyCalls, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0930 | EFCore | required | `System.Threading.Tasks.Task<System.Int32> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.SumAsync(System.Linq.IQueryable<System.Int32> source, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0931 | EFCore | required | `System.Threading.Tasks.Task<System.Int32> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.SumAsync<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Int32>> selector, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0932 | EFCore | required | `System.Threading.Tasks.Task<System.Int32?> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.SumAsync(System.Linq.IQueryable<System.Int32?> source, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0933 | EFCore | required | `System.Threading.Tasks.Task<System.Int32?> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.SumAsync<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Int32?>> selector, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0934 | EFCore | required | `System.Threading.Tasks.Task<System.Int64> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.LongCountAsync<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Boolean>> predicate, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0935 | EFCore | required | `System.Threading.Tasks.Task<System.Int64> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.LongCountAsync<TSource>(System.Linq.IQueryable<TSource> source, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0936 | EFCore | required | `System.Threading.Tasks.Task<System.Int64> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.SumAsync(System.Linq.IQueryable<System.Int64> source, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0937 | EFCore | required | `System.Threading.Tasks.Task<System.Int64> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.SumAsync<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Int64>> selector, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0938 | EFCore | required | `System.Threading.Tasks.Task<System.Int64?> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.SumAsync(System.Linq.IQueryable<System.Int64?> source, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0939 | EFCore | required | `System.Threading.Tasks.Task<System.Int64?> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.SumAsync<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Int64?>> selector, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0940 | EFCore | required | `System.Threading.Tasks.Task<System.Single> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.AverageAsync(System.Linq.IQueryable<System.Single> source, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0941 | EFCore | required | `System.Threading.Tasks.Task<System.Single> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.AverageAsync<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Single>> selector, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0942 | EFCore | required | `System.Threading.Tasks.Task<System.Single> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.SumAsync(System.Linq.IQueryable<System.Single> source, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0943 | EFCore | required | `System.Threading.Tasks.Task<System.Single> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.SumAsync<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Single>> selector, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0944 | EFCore | required | `System.Threading.Tasks.Task<System.Single?> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.AverageAsync(System.Linq.IQueryable<System.Single?> source, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0945 | EFCore | required | `System.Threading.Tasks.Task<System.Single?> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.AverageAsync<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Single?>> selector, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0946 | EFCore | required | `System.Threading.Tasks.Task<System.Single?> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.SumAsync(System.Linq.IQueryable<System.Single?> source, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0947 | EFCore | required | `System.Threading.Tasks.Task<System.Single?> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.SumAsync<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Single?>> selector, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0948 | EFCore | required | `System.Threading.Tasks.Task<TResult> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.MaxAsync<TSource, TResult>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, TResult>> selector, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0949 | EFCore | required | `System.Threading.Tasks.Task<TResult> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.MinAsync<TSource, TResult>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, TResult>> selector, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0950 | EFCore | unresolved | `System.Threading.Tasks.Task<TSource> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ElementAtAsync<TSource>(System.Linq.IQueryable<TSource> source, System.Int32 index, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0951 | EFCore | required | `System.Threading.Tasks.Task<TSource> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.FirstAsync<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Boolean>> predicate, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0952 | EFCore | required | `System.Threading.Tasks.Task<TSource> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.FirstAsync<TSource>(System.Linq.IQueryable<TSource> source, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0953 | EFCore | unresolved | `System.Threading.Tasks.Task<TSource> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.LastAsync<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Boolean>> predicate, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0954 | EFCore | unresolved | `System.Threading.Tasks.Task<TSource> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.LastAsync<TSource>(System.Linq.IQueryable<TSource> source, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0955 | EFCore | required | `System.Threading.Tasks.Task<TSource> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.MaxAsync<TSource>(System.Linq.IQueryable<TSource> source, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0956 | EFCore | required | `System.Threading.Tasks.Task<TSource> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.MinAsync<TSource>(System.Linq.IQueryable<TSource> source, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0957 | EFCore | required | `System.Threading.Tasks.Task<TSource> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.SingleAsync<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Boolean>> predicate, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0958 | EFCore | required | `System.Threading.Tasks.Task<TSource> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.SingleAsync<TSource>(System.Linq.IQueryable<TSource> source, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0959 | EFCore | unresolved | `System.Threading.Tasks.Task<TSource?> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ElementAtOrDefaultAsync<TSource>(System.Linq.IQueryable<TSource> source, System.Int32 index, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0960 | EFCore | required | `System.Threading.Tasks.Task<TSource?> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.FirstOrDefaultAsync<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Boolean>> predicate, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0961 | EFCore | required | `System.Threading.Tasks.Task<TSource?> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.FirstOrDefaultAsync<TSource>(System.Linq.IQueryable<TSource> source, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0962 | EFCore | unresolved | `System.Threading.Tasks.Task<TSource?> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.LastOrDefaultAsync<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Boolean>> predicate, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0963 | EFCore | unresolved | `System.Threading.Tasks.Task<TSource?> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.LastOrDefaultAsync<TSource>(System.Linq.IQueryable<TSource> source, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0964 | EFCore | required | `System.Threading.Tasks.Task<TSource?> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.SingleOrDefaultAsync<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Boolean>> predicate, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0965 | EFCore | required | `System.Threading.Tasks.Task<TSource?> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.SingleOrDefaultAsync<TSource>(System.Linq.IQueryable<TSource> source, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0966 | EFCore | required | `System.Threading.Tasks.Task<TSource[]> Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ToArrayAsync<TSource>(System.Linq.IQueryable<TSource> source, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0967 | EFCore | out-of-scope | `System.Threading.Tasks.ValueTask<Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry<TEntity>> Microsoft.EntityFrameworkCore.DbSet<TEntity>.AddAsync(TEntity entity, System.Threading.CancellationToken cancellationToken = default(System.Threading.CancellationToken))` |
| L20-O-0968 | EFCore | out-of-scope | `System.Threading.Tasks.ValueTask<TEntity?> Microsoft.EntityFrameworkCore.DbSet<TEntity>.FindAsync(System.Object?[]? keyValues, System.Threading.CancellationToken cancellationToken)` |
| L20-O-0969 | EFCore | out-of-scope | `System.Threading.Tasks.ValueTask<TEntity?> Microsoft.EntityFrameworkCore.DbSet<TEntity>.FindAsync(params System.Object?[]? keyValues)` |
| L20-O-0970 | ProviderEF | unresolved | `System.TimeSpan Microsoft.EntityFrameworkCore.NpgsqlDbFunctionsExtensions.Distance(Microsoft.EntityFrameworkCore.DbFunctions _, System.DateTime a, System.DateTime b)` |
| L20-O-0971 | ProviderEF | unresolved | `System.TimeSpan Microsoft.EntityFrameworkCore.SqlServerDbFunctionsExtensions.TimeFromParts(Microsoft.EntityFrameworkCore.DbFunctions _, System.Int32 hour, System.Int32 minute, System.Int32 second, System.Int32 fractions, System.Int32 precision)` |
| L20-O-0972 | ProviderEF | unresolved | `System.TimeSpan? Microsoft.EntityFrameworkCore.NpgsqlAggregateDbFunctionsExtensions.Average(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<System.TimeSpan> input)` |
| L20-O-0973 | ProviderEF | unresolved | `System.TimeSpan? Microsoft.EntityFrameworkCore.NpgsqlAggregateDbFunctionsExtensions.Sum(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<System.TimeSpan> input)` |
| L20-O-0974 | EFCore | unresolved | `T Microsoft.EntityFrameworkCore.EF.Constant<T>(T argument)` |
| L20-O-0975 | EFCore | unresolved | `T Microsoft.EntityFrameworkCore.EF.Parameter<T>(T argument)` |
| L20-O-0976 | Enumerable | unresolved | `TAccumulate System.Linq.Enumerable.Aggregate<TSource, TAccumulate>(System.Collections.Generic.IEnumerable<TSource> source, TAccumulate seed, System.Func<TAccumulate, TSource, TAccumulate> func)` |
| L20-O-0977 | Queryable | unresolved | `TAccumulate System.Linq.Queryable.Aggregate<TSource, TAccumulate>(System.Linq.IQueryable<TSource> source, TAccumulate seed, System.Linq.Expressions.Expression<System.Func<TAccumulate, TSource, TAccumulate>> func)` |
| L20-O-0978 | EFCore | out-of-scope | `TEntity? Microsoft.EntityFrameworkCore.DbSet<TEntity>.Find(params System.Object?[]? keyValues)` |
| L20-O-0979 | EFCore | required | `TProperty Microsoft.EntityFrameworkCore.EF.Property<TProperty>(System.Object instance, System.String propertyName)` |
| L20-O-0980 | Enumerable | unresolved | `TResult System.Linq.Enumerable.Aggregate<TSource, TAccumulate, TResult>(System.Collections.Generic.IEnumerable<TSource> source, TAccumulate seed, System.Func<TAccumulate, TSource, TAccumulate> func, System.Func<TAccumulate, TResult> resultSelector)` |
| L20-O-0981 | Queryable | unresolved | `TResult System.Linq.Queryable.Aggregate<TSource, TAccumulate, TResult>(System.Linq.IQueryable<TSource> source, TAccumulate seed, System.Linq.Expressions.Expression<System.Func<TAccumulate, TSource, TAccumulate>> func, System.Linq.Expressions.Expression<System.Func<TAccumulate, TResult>> selector)` |
| L20-O-0982 | Enumerable | unresolved | `TResult? System.Linq.Enumerable.Max<TSource, TResult>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, TResult> selector)` |
| L20-O-0983 | Enumerable | unresolved | `TResult? System.Linq.Enumerable.Min<TSource, TResult>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, TResult> selector)` |
| L20-O-0984 | Queryable | required | `TResult? System.Linq.Queryable.Max<TSource, TResult>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, TResult>> selector)` |
| L20-O-0985 | Queryable | required | `TResult? System.Linq.Queryable.Min<TSource, TResult>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, TResult>> selector)` |
| L20-O-0986 | ProviderEF | unresolved | `TReturn Microsoft.EntityFrameworkCore.NpgsqlAggregateDbFunctionsExtensions.JsonObjectAgg<T1, T2, TReturn>(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<(T1, T2)> keyValuePairs)` |
| L20-O-0987 | ProviderEF | unresolved | `TReturn Microsoft.EntityFrameworkCore.NpgsqlAggregateDbFunctionsExtensions.JsonbObjectAgg<T1, T2, TReturn>(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<(T1, T2)> keyValuePairs)` |
| L20-O-0988 | Enumerable | unresolved | `TSource System.Linq.Enumerable.Aggregate<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, TSource, TSource> func)` |
| L20-O-0989 | Enumerable | unresolved | `TSource System.Linq.Enumerable.ElementAt<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Index index)` |
| L20-O-0990 | Enumerable | unresolved | `TSource System.Linq.Enumerable.ElementAt<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Int32 index)` |
| L20-O-0991 | Enumerable | unresolved | `TSource System.Linq.Enumerable.First<TSource>(System.Collections.Generic.IEnumerable<TSource> source)` |
| L20-O-0992 | Enumerable | unresolved | `TSource System.Linq.Enumerable.First<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Boolean> predicate)` |
| L20-O-0993 | Enumerable | unresolved | `TSource System.Linq.Enumerable.FirstOrDefault<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Boolean> predicate, TSource defaultValue)` |
| L20-O-0994 | Enumerable | unresolved | `TSource System.Linq.Enumerable.FirstOrDefault<TSource>(System.Collections.Generic.IEnumerable<TSource> source, TSource defaultValue)` |
| L20-O-0995 | Enumerable | unresolved | `TSource System.Linq.Enumerable.Last<TSource>(System.Collections.Generic.IEnumerable<TSource> source)` |
| L20-O-0996 | Enumerable | unresolved | `TSource System.Linq.Enumerable.Last<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Boolean> predicate)` |
| L20-O-0997 | Enumerable | unresolved | `TSource System.Linq.Enumerable.LastOrDefault<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Boolean> predicate, TSource defaultValue)` |
| L20-O-0998 | Enumerable | unresolved | `TSource System.Linq.Enumerable.LastOrDefault<TSource>(System.Collections.Generic.IEnumerable<TSource> source, TSource defaultValue)` |
| L20-O-0999 | Enumerable | unresolved | `TSource System.Linq.Enumerable.Single<TSource>(System.Collections.Generic.IEnumerable<TSource> source)` |
| L20-O-1000 | Enumerable | unresolved | `TSource System.Linq.Enumerable.Single<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Boolean> predicate)` |
| L20-O-1001 | Enumerable | unresolved | `TSource System.Linq.Enumerable.SingleOrDefault<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Boolean> predicate, TSource defaultValue)` |
| L20-O-1002 | Enumerable | unresolved | `TSource System.Linq.Enumerable.SingleOrDefault<TSource>(System.Collections.Generic.IEnumerable<TSource> source, TSource defaultValue)` |
| L20-O-1003 | Queryable | unresolved | `TSource System.Linq.Queryable.Aggregate<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, TSource, TSource>> func)` |
| L20-O-1004 | Queryable | required | `TSource System.Linq.Queryable.ElementAt<TSource>(System.Linq.IQueryable<TSource> source, System.Index index)` |
| L20-O-1005 | Queryable | required | `TSource System.Linq.Queryable.ElementAt<TSource>(System.Linq.IQueryable<TSource> source, System.Int32 index)` |
| L20-O-1006 | Queryable | required | `TSource System.Linq.Queryable.First<TSource>(System.Linq.IQueryable<TSource> source)` |
| L20-O-1007 | Queryable | required | `TSource System.Linq.Queryable.First<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Boolean>> predicate)` |
| L20-O-1008 | Queryable | required | `TSource System.Linq.Queryable.FirstOrDefault<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Boolean>> predicate, TSource defaultValue)` |
| L20-O-1009 | Queryable | required | `TSource System.Linq.Queryable.FirstOrDefault<TSource>(System.Linq.IQueryable<TSource> source, TSource defaultValue)` |
| L20-O-1010 | Queryable | unresolved | `TSource System.Linq.Queryable.Last<TSource>(System.Linq.IQueryable<TSource> source)` |
| L20-O-1011 | Queryable | unresolved | `TSource System.Linq.Queryable.Last<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Boolean>> predicate)` |
| L20-O-1012 | Queryable | unresolved | `TSource System.Linq.Queryable.LastOrDefault<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Boolean>> predicate, TSource defaultValue)` |
| L20-O-1013 | Queryable | unresolved | `TSource System.Linq.Queryable.LastOrDefault<TSource>(System.Linq.IQueryable<TSource> source, TSource defaultValue)` |
| L20-O-1014 | Queryable | required | `TSource System.Linq.Queryable.Single<TSource>(System.Linq.IQueryable<TSource> source)` |
| L20-O-1015 | Queryable | required | `TSource System.Linq.Queryable.Single<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Boolean>> predicate)` |
| L20-O-1016 | Queryable | required | `TSource System.Linq.Queryable.SingleOrDefault<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Boolean>> predicate, TSource defaultValue)` |
| L20-O-1017 | Queryable | required | `TSource System.Linq.Queryable.SingleOrDefault<TSource>(System.Linq.IQueryable<TSource> source, TSource defaultValue)` |
| L20-O-1018 | Enumerable | unresolved | `TSource? System.Linq.Enumerable.ElementAtOrDefault<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Index index)` |
| L20-O-1019 | Enumerable | unresolved | `TSource? System.Linq.Enumerable.ElementAtOrDefault<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Int32 index)` |
| L20-O-1020 | Enumerable | unresolved | `TSource? System.Linq.Enumerable.FirstOrDefault<TSource>(System.Collections.Generic.IEnumerable<TSource> source)` |
| L20-O-1021 | Enumerable | unresolved | `TSource? System.Linq.Enumerable.FirstOrDefault<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Boolean> predicate)` |
| L20-O-1022 | Enumerable | unresolved | `TSource? System.Linq.Enumerable.LastOrDefault<TSource>(System.Collections.Generic.IEnumerable<TSource> source)` |
| L20-O-1023 | Enumerable | unresolved | `TSource? System.Linq.Enumerable.LastOrDefault<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Boolean> predicate)` |
| L20-O-1024 | Enumerable | unresolved | `TSource? System.Linq.Enumerable.Max<TSource>(System.Collections.Generic.IEnumerable<TSource> source)` |
| L20-O-1025 | Enumerable | unresolved | `TSource? System.Linq.Enumerable.Max<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Collections.Generic.IComparer<TSource>? comparer)` |
| L20-O-1026 | Enumerable | unresolved | `TSource? System.Linq.Enumerable.MaxBy<TSource, TKey>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, TKey> keySelector)` |
| L20-O-1027 | Enumerable | unresolved | `TSource? System.Linq.Enumerable.MaxBy<TSource, TKey>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, TKey> keySelector, System.Collections.Generic.IComparer<TKey>? comparer)` |
| L20-O-1028 | Enumerable | unresolved | `TSource? System.Linq.Enumerable.Min<TSource>(System.Collections.Generic.IEnumerable<TSource> source)` |
| L20-O-1029 | Enumerable | unresolved | `TSource? System.Linq.Enumerable.Min<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Collections.Generic.IComparer<TSource>? comparer)` |
| L20-O-1030 | Enumerable | unresolved | `TSource? System.Linq.Enumerable.MinBy<TSource, TKey>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, TKey> keySelector)` |
| L20-O-1031 | Enumerable | unresolved | `TSource? System.Linq.Enumerable.MinBy<TSource, TKey>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, TKey> keySelector, System.Collections.Generic.IComparer<TKey>? comparer)` |
| L20-O-1032 | Enumerable | unresolved | `TSource? System.Linq.Enumerable.SingleOrDefault<TSource>(System.Collections.Generic.IEnumerable<TSource> source)` |
| L20-O-1033 | Enumerable | unresolved | `TSource? System.Linq.Enumerable.SingleOrDefault<TSource>(System.Collections.Generic.IEnumerable<TSource> source, System.Func<TSource, System.Boolean> predicate)` |
| L20-O-1034 | Queryable | required | `TSource? System.Linq.Queryable.ElementAtOrDefault<TSource>(System.Linq.IQueryable<TSource> source, System.Index index)` |
| L20-O-1035 | Queryable | required | `TSource? System.Linq.Queryable.ElementAtOrDefault<TSource>(System.Linq.IQueryable<TSource> source, System.Int32 index)` |
| L20-O-1036 | Queryable | required | `TSource? System.Linq.Queryable.FirstOrDefault<TSource>(System.Linq.IQueryable<TSource> source)` |
| L20-O-1037 | Queryable | required | `TSource? System.Linq.Queryable.FirstOrDefault<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Boolean>> predicate)` |
| L20-O-1038 | Queryable | unresolved | `TSource? System.Linq.Queryable.LastOrDefault<TSource>(System.Linq.IQueryable<TSource> source)` |
| L20-O-1039 | Queryable | unresolved | `TSource? System.Linq.Queryable.LastOrDefault<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Boolean>> predicate)` |
| L20-O-1040 | Queryable | required | `TSource? System.Linq.Queryable.Max<TSource>(System.Linq.IQueryable<TSource> source)` |
| L20-O-1041 | Queryable | required | `TSource? System.Linq.Queryable.Max<TSource>(System.Linq.IQueryable<TSource> source, System.Collections.Generic.IComparer<TSource>? comparer)` |
| L20-O-1042 | Queryable | unresolved | `TSource? System.Linq.Queryable.MaxBy<TSource, TKey>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, TKey>> keySelector)` |
| L20-O-1043 | Queryable | unresolved | `TSource? System.Linq.Queryable.MaxBy<TSource, TKey>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, TKey>> keySelector, System.Collections.Generic.IComparer<TKey>? comparer)` |
| L20-O-1044 | Queryable | unresolved | `TSource? System.Linq.Queryable.MaxBy<TSource, TKey>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, TKey>> keySelector, System.Collections.Generic.IComparer<TSource>? comparer)` |
| L20-O-1045 | Queryable | required | `TSource? System.Linq.Queryable.Min<TSource>(System.Linq.IQueryable<TSource> source)` |
| L20-O-1046 | Queryable | required | `TSource? System.Linq.Queryable.Min<TSource>(System.Linq.IQueryable<TSource> source, System.Collections.Generic.IComparer<TSource>? comparer)` |
| L20-O-1047 | Queryable | unresolved | `TSource? System.Linq.Queryable.MinBy<TSource, TKey>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, TKey>> keySelector)` |
| L20-O-1048 | Queryable | unresolved | `TSource? System.Linq.Queryable.MinBy<TSource, TKey>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, TKey>> keySelector, System.Collections.Generic.IComparer<TKey>? comparer)` |
| L20-O-1049 | Queryable | unresolved | `TSource? System.Linq.Queryable.MinBy<TSource, TKey>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, TKey>> keySelector, System.Collections.Generic.IComparer<TSource>? comparer)` |
| L20-O-1050 | Queryable | required | `TSource? System.Linq.Queryable.SingleOrDefault<TSource>(System.Linq.IQueryable<TSource> source)` |
| L20-O-1051 | Queryable | required | `TSource? System.Linq.Queryable.SingleOrDefault<TSource>(System.Linq.IQueryable<TSource> source, System.Linq.Expressions.Expression<System.Func<TSource, System.Boolean>> predicate)` |
| L20-O-1052 | Enumerable | unresolved | `TSource[] System.Linq.Enumerable.ToArray<TSource>(System.Collections.Generic.IEnumerable<TSource> source)` |
| L20-O-1053 | ProviderEF | unresolved | `T[] Microsoft.EntityFrameworkCore.NpgsqlAggregateDbFunctionsExtensions.ArrayAgg<T>(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<T> input)` |
| L20-O-1054 | ProviderEF | unresolved | `T[] Microsoft.EntityFrameworkCore.NpgsqlAggregateDbFunctionsExtensions.JsonAgg<T>(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<T> input)` |
| L20-O-1055 | ProviderEF | unresolved | `T[] Microsoft.EntityFrameworkCore.NpgsqlAggregateDbFunctionsExtensions.JsonbAgg<T>(Microsoft.EntityFrameworkCore.DbFunctions _, System.Collections.Generic.IEnumerable<T> input)` |
| L20-O-1056 | EFCore | out-of-scope | `void Microsoft.EntityFrameworkCore.DbSet<TEntity>.AddRange(System.Collections.Generic.IEnumerable<TEntity> entities)` |
| L20-O-1057 | EFCore | out-of-scope | `void Microsoft.EntityFrameworkCore.DbSet<TEntity>.AddRange(params TEntity[] entities)` |
| L20-O-1058 | EFCore | out-of-scope | `void Microsoft.EntityFrameworkCore.DbSet<TEntity>.AttachRange(System.Collections.Generic.IEnumerable<TEntity> entities)` |
| L20-O-1059 | EFCore | out-of-scope | `void Microsoft.EntityFrameworkCore.DbSet<TEntity>.AttachRange(params TEntity[] entities)` |
| L20-O-1060 | EFCore | out-of-scope | `void Microsoft.EntityFrameworkCore.DbSet<TEntity>.RemoveRange(System.Collections.Generic.IEnumerable<TEntity> entities)` |
| L20-O-1061 | EFCore | out-of-scope | `void Microsoft.EntityFrameworkCore.DbSet<TEntity>.RemoveRange(params TEntity[] entities)` |
| L20-O-1062 | EFCore | out-of-scope | `void Microsoft.EntityFrameworkCore.DbSet<TEntity>.UpdateRange(System.Collections.Generic.IEnumerable<TEntity> entities)` |
| L20-O-1063 | EFCore | out-of-scope | `void Microsoft.EntityFrameworkCore.DbSet<TEntity>.UpdateRange(params TEntity[] entities)` |
| L20-O-1064 | EFCore | out-of-scope | `void Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.Load<TSource>(System.Linq.IQueryable<TSource> source)` |
| L20-O-1065 | EFCore | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.DbFunctionsExtensions.Like(Microsoft.EntityFrameworkCore.DbFunctions _, System.String matchExpression, System.String pattern)` |
| L20-O-1066 | EFCore | unresolved | `System.Boolean Microsoft.EntityFrameworkCore.DbFunctionsExtensions.Like(Microsoft.EntityFrameworkCore.DbFunctions _, System.String matchExpression, System.String pattern, System.String escapeCharacter)` |
| L20-O-1067 | EFCore | unresolved | `System.Double Microsoft.EntityFrameworkCore.DbFunctionsExtensions.Random(Microsoft.EntityFrameworkCore.DbFunctions _)` |
| L20-O-1068 | ProviderEF | unresolved | `System.Linq.IQueryable<TEntity> Microsoft.EntityFrameworkCore.SqlServerDbSetExtensions.TemporalAll<TEntity>(Microsoft.EntityFrameworkCore.DbSet<TEntity> source) where TEntity : class` |
| L20-O-1069 | ProviderEF | unresolved | `System.Linq.IQueryable<TEntity> Microsoft.EntityFrameworkCore.SqlServerDbSetExtensions.TemporalAsOf<TEntity>(Microsoft.EntityFrameworkCore.DbSet<TEntity> source, System.DateTime utcPointInTime) where TEntity : class` |
| L20-O-1070 | ProviderEF | unresolved | `System.Linq.IQueryable<TEntity> Microsoft.EntityFrameworkCore.SqlServerDbSetExtensions.TemporalBetween<TEntity>(Microsoft.EntityFrameworkCore.DbSet<TEntity> source, System.DateTime utcFrom, System.DateTime utcTo) where TEntity : class` |
| L20-O-1071 | ProviderEF | unresolved | `System.Linq.IQueryable<TEntity> Microsoft.EntityFrameworkCore.SqlServerDbSetExtensions.TemporalContainedIn<TEntity>(Microsoft.EntityFrameworkCore.DbSet<TEntity> source, System.DateTime utcFrom, System.DateTime utcTo) where TEntity : class` |
| L20-O-1072 | ProviderEF | unresolved | `System.Linq.IQueryable<TEntity> Microsoft.EntityFrameworkCore.SqlServerDbSetExtensions.TemporalFromTo<TEntity>(Microsoft.EntityFrameworkCore.DbSet<TEntity> source, System.DateTime utcFrom, System.DateTime utcTo) where TEntity : class` |
| L20-O-1073 | EFCore | unresolved | `T Microsoft.EntityFrameworkCore.RelationalDbFunctionsExtensions.Greatest<T>(Microsoft.EntityFrameworkCore.DbFunctions _, params T[] values)` |
| L20-O-1074 | EFCore | unresolved | `T Microsoft.EntityFrameworkCore.RelationalDbFunctionsExtensions.Least<T>(Microsoft.EntityFrameworkCore.DbFunctions _, params T[] values)` |
| L20-O-1075 | EFCore | unresolved | `TProperty Microsoft.EntityFrameworkCore.RelationalDbFunctionsExtensions.Collate<TProperty>(Microsoft.EntityFrameworkCore.DbFunctions _, TProperty operand, System.String collation)` |

## Cases и ожидания

### L20-C-0001 — Select: Одна запись на исходную строку; null связанного объекта не удаляет строку.

`q.Select(x => new { x.Id, Name = x.Detail == null ? null : x.Detail.Name })`

Overloads: L20-O-0787; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Одна запись на исходную строку; null связанного объекта не удаляет строку.

- baseline_core: unresolved, not-run; evidence: L20-E-0002.
- native/sqlite (native-sqlite): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/postgres (native-postgres): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/sqlserver (native-sqlserver): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/mysql (native-mysql): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/mariadb (native-mariadb): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/clickhouse (native-clickhouse): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.

### L20-C-0002 — Where: Фильтр применяется к первым трём упорядоченным строкам, а не к исходной таблице.

`q.OrderBy(x => x.Id).Take(3).Where(x => x.Active)`

Overloads: L20-O-0824; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Фильтр применяется к первым трём упорядоченным строкам, а не к исходной таблице.

- baseline_core: unresolved, not-run; evidence: L20-E-0003.
- native/sqlite (native-sqlite): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/postgres (native-postgres): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/sqlserver (native-sqlserver): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/mysql (native-mysql): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/mariadb (native-mariadb): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/clickhouse (native-clickhouse): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.

### L20-C-0003 — OrderBy: Второй primary ordering определяет итоговый порядок; тест использует уникальный Id.

`q.OrderBy(x => x.Name).OrderBy(x => x.Id)`

Overloads: L20-O-0736; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Второй primary ordering определяет итоговый порядок; тест использует уникальный Id.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/postgres (native-postgres): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/sqlserver (native-sqlserver): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/mysql (native-mysql): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/mariadb (native-mariadb): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/clickhouse (native-clickhouse): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.

### L20-C-0004 — Skip: После сортировки по Id возвращаются пятая, шестая и седьмая строки, если они существуют (отсчёт с единицы).

`q.OrderBy(x => x.Id).Skip(2).Take(5).Skip(2)`

Overloads: L20-O-0811; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: После сортировки по Id возвращаются пятая, шестая и седьмая строки, если они существуют (отсчёт с единицы).

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/postgres (native-postgres): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/sqlserver (native-sqlserver): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/mysql (native-mysql): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/mariadb (native-mariadb): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/clickhouse (native-clickhouse): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.

### L20-C-0005 — Join: Одна строка на каждую совпавшую пару; неприсоединившиеся ключи отсутствуют.

`l.Select(x => new { x.Id }).Join(r, x => x.Id, y => y.ParentId, (x,y) => new { x.Id, y.Value })`

Overloads: L20-O-0779; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Одна строка на каждую совпавшую пару; неприсоединившиеся ключи отсутствуют.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/postgres (native-postgres): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/sqlserver (native-sqlserver): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/mysql (native-mysql): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/mariadb (native-mariadb): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/clickhouse (native-clickhouse): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.

### L20-C-0006 — SelectMany: Пустая правая группа сохраняет левую строку один раз с null справа.

`l.SelectMany(x => r.Where(y => y.ParentId == x.Id).DefaultIfEmpty(), (x,y) => new { x.Id, y })`

Overloads: L20-O-0788; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Пустая правая группа сохраняет левую строку один раз с null справа.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/postgres (native-postgres): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/sqlserver (native-sqlserver): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/mysql (native-mysql): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/mariadb (native-mariadb): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/clickhouse (native-clickhouse): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.

### L20-C-0007 — GroupJoin: После DefaultIfEmpty одна строка с null справа на каждую внешнюю строку без совпадений; при совпадениях одна строка на пару. Повтор ключа не объединяет строки.

`l.GroupJoin(r,x=>x.Id,y=>y.ParentId,(x,g)=>new {x,g}).SelectMany(z=>z.g.DefaultIfEmpty(),(z,y)=>new {z.x,y})`

Overloads: L20-O-0777; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: После DefaultIfEmpty одна строка с null справа на каждую внешнюю строку без совпадений; при совпадениях одна строка на пару. Повтор ключа не объединяет строки.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/postgres (native-postgres): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/sqlserver (native-sqlserver): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/mysql (native-mysql): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/mariadb (native-mariadb): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/clickhouse (native-clickhouse): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.

### L20-C-0008 — Union: Дубликаты совместимого row shape устраняются, включая повторяющееся null; порядок не обещан.

`l.Select(x=>x.Value).Union(r.Select(y=>y.Value))`

Overloads: L20-O-0820; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Дубликаты совместимого row shape устраняются, включая повторяющееся null; порядок не обещан.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/postgres (native-postgres): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/sqlserver (native-sqlserver): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/mysql (native-mysql): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/mariadb (native-mariadb): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/clickhouse (native-clickhouse): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.

### L20-C-0009 — GroupBy: Группы фильтруются по агрегату; null ключи образуют одну группу, нет обещанного порядка.

`Queryable.GroupBy((IQueryable<Row>)q, x => x.Key).Where(g=>g.Count()>1).Select(g=>new {g.Key,N=g.Count()})`

Overloads: L20-O-0753; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Группы фильтруются по агрегату; null ключи образуют одну группу, нет обещанного порядка.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/postgres (native-postgres): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/sqlserver (native-sqlserver): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/mysql (native-mysql): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/mariadb (native-mariadb): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/clickhouse (native-clickhouse): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.

### L20-C-0010 — Any: Остаются строки, для которых после пропуска одного совпадения имеется хотя бы ещё одно.

`q.Where(x => r.Where(y => y.ParentId == x.Id).OrderBy(y=>y.Id).Skip(1).Any())`

Overloads: L20-O-0165; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Остаются строки, для которых после пропуска одного совпадения имеется хотя бы ещё одно.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/postgres (native-postgres): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/sqlserver (native-sqlserver): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/mysql (native-mysql): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/mariadb (native-mariadb): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/clickhouse (native-clickhouse): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.

### L20-C-0011 — Contains: Локальный список определяет членство; пустой набор не пропускает строки.

`q.Where(x => ids.Contains(x.Id))`

Overloads: L20-O-0159; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Локальный список определяет членство; пустой набор не пропускает строки.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/postgres (native-postgres): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/sqlserver (native-sqlserver): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/mysql (native-mysql): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/mariadb (native-mariadb): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/clickhouse (native-clickhouse): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.

### L20-C-0012 — SingleOrDefault: Ноль строк даёт default; одна даёт значение; более одной — ошибка кардинальности.

`q.Where(x=>x.Id==id).SingleOrDefault()`

Overloads: L20-O-1050; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Ноль строк даёт default; одна даёт значение; более одной — ошибка кардинальности.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/postgres (native-postgres): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/sqlserver (native-sqlserver): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/mysql (native-mysql): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/mariadb (native-mariadb): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/clickhouse (native-clickhouse): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.

### L20-C-0013 — ElementAt: При непустом наборе возвращает последнюю в явном порядке строку; пустой набор — отказ по границе.

`q.OrderBy(x=>x.Id).ElementAt(^1)`

Overloads: L20-O-1004; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: При непустом наборе возвращает последнюю в явном порядке строку; пустой набор — отказ по границе.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/postgres (native-postgres): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/sqlserver (native-sqlserver): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/mysql (native-mysql): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/mariadb (native-mariadb): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- native/clickhouse (native-clickhouse): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.

### L20-C-0014 — Include: Корни сохраняются; выбираются не более двух активных дочерних с наименьшими Id на корень.

`db.Parents.Include(p=>p.Children.Where(c=>c.Active).OrderBy(c=>c.Id).Take(2))`

Overloads: L20-O-0014; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Корни сохраняются; выбираются не более двух активных дочерних с наименьшими Id на корень.

- baseline_ef: unresolved, not-run; evidence: L20-E-0008.
- EF/sqlite (ef-sqlite): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- EF/postgres (ef-postgres): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- EF/mysql (ef-mysql): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: требуется отдельная сертификация EF/MariaDB.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0015 — Property: Используется сопоставленное shadow-свойство, а не CLR reflection или подстановка типа.

`db.Rows.Where(x=>EF.Property<int>(x,"TenantId")==tenant)`

Overloads: L20-O-0979; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Используется сопоставленное shadow-свойство, а не CLR reflection или подстановка типа.

- baseline_ef: unresolved, not-run; evidence: L20-E-0016.
- EF/sqlite (ef-sqlite): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- EF/postgres (ef-postgres): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- EF/mysql (ef-mysql): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: требуется отдельная сертификация EF/MariaDB.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0016 — IgnoreQueryFilters: Отключается только названный фильтр; tenant-ограничение и значение текущего контекста сохраняются.

`db.Rows.IgnoreQueryFilters(["SoftDelete"])`

Overloads: L20-O-0765; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Отключается только названный фильтр; tenant-ограничение и значение текущего контекста сохраняются.

- baseline_ef: unresolved, not-run; evidence: L20-E-0015.
- EF/sqlite (ef-sqlite): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- EF/postgres (ef-postgres): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- EF/mysql (ef-mysql): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: требуется отдельная сертификация EF/MariaDB.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0017 — FromSqlRaw: Значение tenant передаётся параметром, не конкатенируется с SQL.

`db.Rows.FromSqlRaw("SELECT * FROM Rows WHERE TenantId = {0}", tenant)`

Overloads: L20-O-0771; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Значение tenant передаётся параметром, не конкатенируется с SQL.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- EF/postgres (ef-postgres): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- EF/mysql (ef-mysql): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: требуется отдельная сертификация EF/MariaDB.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0018 — ToListAsync: Буферизует строки в явном порядке; отмена не превращается в успешный частичный список.

`await db.Rows.OrderBy(x=>x.Id).ToListAsync(token)`

Overloads: L20-O-0901; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Буферизует строки в явном порядке; отмена не превращается в успешный частичный список.

- baseline_ef: unresolved, not-run; evidence: L20-E-0007.
- EF/sqlite (ef-sqlite): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- EF/postgres (ef-postgres): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- EF/mysql (ef-mysql): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: требуется отдельная сертификация EF/MariaDB.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0019 — AsSplitQuery: Явная стратегия соблюдается либо возвращается явный отказ; тихое отбрасывание запрещено.

`db.Parents.Include(x=>x.Children).AsSplitQuery()`

Overloads: L20-O-0768; entries: EF; scope: required; baseline: target-only-contract.
Ожидаемый результат: Явная стратегия соблюдается либо возвращается явный отказ; тихое отбрасывание запрещено.

- EF/sqlite (ef-sqlite): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- EF/postgres (ef-postgres): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- EF/mysql (ef-mysql): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: требуется отдельная сертификация EF/MariaDB.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0020 — AsTracking: Провайдер явно отвергает tracking, а не запускает запрос с молча изменённым поведением.

`db.Rows.AsTracking()`

Overloads: L20-O-0761; entries: EF; scope: required; baseline: target-only-contract.
Ожидаемый результат: Провайдер явно отвергает tracking, а не запускает запрос с молча изменённым поведением.

- EF/sqlite (ef-sqlite): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- EF/postgres (ef-postgres): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- EF/mysql (ef-mysql): unresolved, not-run — Документирована целевая семантика, но точная стратегия/ограничения данного профиля пока не подтверждены.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: требуется отдельная сертификация EF/MariaDB.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0021 — Пустой запрос возвращает Int32 0.

`q.Where(x => false).Count()`

Overloads: L20-O-0614; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Пустой запрос возвращает Int32 0.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Не проверено точное соответствие закреплённому upstream для этой формы; draft блокирует freeze.
- native/postgres (native-postgres): unresolved, not-run — Не проверено точное соответствие закреплённому upstream для этой формы; draft блокирует freeze.
- native/sqlserver (native-sqlserver): unresolved, not-run — Не проверено точное соответствие закреплённому upstream для этой формы; draft блокирует freeze.
- native/mysql (native-mysql): unresolved, not-run — Не проверено точное соответствие закреплённому upstream для этой формы; draft блокирует freeze.
- native/mariadb (native-mariadb): unresolved, not-run — Не проверено точное соответствие закреплённому upstream для этой формы; draft блокирует freeze.
- native/clickhouse (native-clickhouse): unresolved, not-run — Не проверено точное соответствие закреплённому upstream для этой формы; draft блокирует freeze.

### L20-C-0022 — Предикат применяется к первым трём строкам, а не до ограничения; совпадения считаются с кратностью.

`q.Take(3).Count(x => x.Active)`

Overloads: L20-O-0615; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Предикат применяется к первым трём строкам, а не до ограничения; совпадения считаются с кратностью.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Не проверено точное соответствие закреплённому upstream для этой формы; draft блокирует freeze.
- native/postgres (native-postgres): unresolved, not-run — Не проверено точное соответствие закреплённому upstream для этой формы; draft блокирует freeze.
- native/sqlserver (native-sqlserver): unresolved, not-run — Не проверено точное соответствие закреплённому upstream для этой формы; draft блокирует freeze.
- native/mysql (native-mysql): unresolved, not-run — Не проверено точное соответствие закреплённому upstream для этой формы; draft блокирует freeze.
- native/mariadb (native-mariadb): unresolved, not-run — Не проверено точное соответствие закреплённому upstream для этой формы; draft блокирует freeze.
- native/clickhouse (native-clickhouse): unresolved, not-run — Не проверено точное соответствие закреплённому upstream для этой формы; draft блокирует freeze.

### L20-C-0023 — Пустой запрос возвращает Int64 0.

`q.Take(0).LongCount()`

Overloads: L20-O-0703; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Пустой запрос возвращает Int64 0.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Не проверено точное соответствие закреплённому upstream для этой формы; draft блокирует freeze.
- native/postgres (native-postgres): unresolved, not-run — Не проверено точное соответствие закреплённому upstream для этой формы; draft блокирует freeze.
- native/sqlserver (native-sqlserver): unresolved, not-run — Не проверено точное соответствие закреплённому upstream для этой формы; draft блокирует freeze.
- native/mysql (native-mysql): unresolved, not-run — Не проверено точное соответствие закреплённому upstream для этой формы; draft блокирует freeze.
- native/mariadb (native-mariadb): unresolved, not-run — Не проверено точное соответствие закреплённому upstream для этой формы; draft блокирует freeze.
- native/clickhouse (native-clickhouse): unresolved, not-run — Не проверено точное соответствие закреплённому upstream для этой формы; draft блокирует freeze.

### L20-C-0024 — Предикат действует после ограничения; счётчик возвращает Int64 и не сужает результат до Int32.

`q.Take(3).LongCount(x => x.Active)`

Overloads: L20-O-0704; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Предикат действует после ограничения; счётчик возвращает Int64 и не сужает результат до Int32.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Не проверено точное соответствие закреплённому upstream для этой формы; draft блокирует freeze.
- native/postgres (native-postgres): unresolved, not-run — Не проверено точное соответствие закреплённому upstream для этой формы; draft блокирует freeze.
- native/sqlserver (native-sqlserver): unresolved, not-run — Не проверено точное соответствие закреплённому upstream для этой формы; draft блокирует freeze.
- native/mysql (native-mysql): unresolved, not-run — Не проверено точное соответствие закреплённому upstream для этой формы; draft блокирует freeze.
- native/mariadb (native-mariadb): unresolved, not-run — Не проверено точное соответствие закреплённому upstream для этой формы; draft блокирует freeze.
- native/clickhouse (native-clickhouse): unresolved, not-run — Не проверено точное соответствие закреплённому upstream для этой формы; draft блокирует freeze.

### L20-C-0025 — Значения не дублируются, включая null; повторный Distinct не меняет множество; порядок не обещан.

`q.Select(x => x.NullableKey).Distinct().Distinct()`

Overloads: L20-O-0796; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Значения не дублируются, включая null; повторный Distinct не меняет множество; порядок не обещан.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Не проверено точное соответствие закреплённому upstream для этой формы; draft блокирует freeze.
- native/postgres (native-postgres): unresolved, not-run — Не проверено точное соответствие закреплённому upstream для этой формы; draft блокирует freeze.
- native/sqlserver (native-sqlserver): unresolved, not-run — Не проверено точное соответствие закреплённому upstream для этой формы; draft блокирует freeze.
- native/mysql (native-mysql): unresolved, not-run — Не проверено точное соответствие закреплённому upstream для этой формы; draft блокирует freeze.
- native/mariadb (native-mariadb): unresolved, not-run — Не проверено точное соответствие закреплённому upstream для этой формы; draft блокирует freeze.
- native/clickhouse (native-clickhouse): unresolved, not-run — Не проверено точное соответствие закреплённому upstream для этой формы; draft блокирует freeze.

### L20-C-0026 — Явный null comparer выбирает default equality; для строк fixture использует значения без коллизий collation либо проверяет согласованную collation; повторяющийся null остаётся один раз.

`q.Select(x => x.NullableKey).Distinct((IEqualityComparer<string?>?)null)`

Overloads: L20-O-0797; entries: native; scope: unresolved; baseline: baseline-comparison.
Ожидаемый результат: Явный null comparer выбирает default equality; для строк fixture использует значения без коллизий collation либо проверяет согласованную collation; повторяющийся null остаётся один раз.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Не проверено точное соответствие закреплённому upstream для этой формы; draft блокирует freeze.
- native/postgres (native-postgres): unresolved, not-run — Не проверено точное соответствие закреплённому upstream для этой формы; draft блокирует freeze.
- native/sqlserver (native-sqlserver): unresolved, not-run — Не проверено точное соответствие закреплённому upstream для этой формы; draft блокирует freeze.
- native/mysql (native-mysql): unresolved, not-run — Не проверено точное соответствие закреплённому upstream для этой формы; draft блокирует freeze.
- native/mariadb (native-mariadb): unresolved, not-run — Не проверено точное соответствие закреплённому upstream для этой формы; draft блокирует freeze.
- native/clickhouse (native-clickhouse): unresolved, not-run — Не проверено точное соответствие закреплённому upstream для этой формы; draft блокирует freeze.

### L20-C-0027 — В стабильном порядке остаются первые две строки либо все, если их меньше двух.

`q.Take(4).Take(2)`

Overloads: L20-O-0815; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: В стабильном порядке остаются первые две строки либо все, если их меньше двух.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Не проверено точное соответствие закреплённому upstream для этой формы; draft блокирует freeze.
- native/postgres (native-postgres): unresolved, not-run — Не проверено точное соответствие закреплённому upstream для этой формы; draft блокирует freeze.
- native/sqlserver (native-sqlserver): unresolved, not-run — Не проверено точное соответствие закреплённому upstream для этой формы; draft блокирует freeze.
- native/mysql (native-mysql): unresolved, not-run — Не проверено точное соответствие закреплённому upstream для этой формы; draft блокирует freeze.
- native/mariadb (native-mariadb): unresolved, not-run — Не проверено точное соответствие закреплённому upstream для этой формы; draft блокирует freeze.
- native/clickhouse (native-clickhouse): unresolved, not-run — Не проверено точное соответствие закреплённому upstream для этой формы; draft блокирует freeze.

### L20-C-0028 — При наличии трёх строк возвращаются вторая и третья в стабильном порядке; конец диапазона исключён.

`q.Take(1..3)`

Overloads: L20-O-0816; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: При наличии трёх строк возвращаются вторая и третья в стабильном порядке; конец диапазона исключён.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Не проверено точное соответствие закреплённому upstream для этой формы; draft блокирует freeze.
- native/postgres (native-postgres): unresolved, not-run — Не проверено точное соответствие закреплённому upstream для этой формы; draft блокирует freeze.
- native/sqlserver (native-sqlserver): unresolved, not-run — Не проверено точное соответствие закреплённому upstream для этой формы; draft блокирует freeze.
- native/mysql (native-mysql): unresolved, not-run — Не проверено точное соответствие закреплённому upstream для этой формы; draft блокирует freeze.
- native/mariadb (native-mariadb): unresolved, not-run — Не проверено точное соответствие закреплённому upstream для этой формы; draft блокирует freeze.
- native/clickhouse (native-clickhouse): unresolved, not-run — Не проверено точное соответствие закреплённому upstream для этой формы; draft блокирует freeze.

### L20-C-0029 — Массив содержит строки в порядке Id; пустой запрос даёт пустой массив; отмена не даёт успешный частичный массив.

`await db.Parents.OrderBy(x => x.Id).ToArrayAsync(token)`

Overloads: L20-O-0966; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Массив содержит строки в порядке Id; пустой запрос даёт пустой массив; отмена не даёт успешный частичный массив.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — Не проверено точное соответствие закреплённому upstream для этой формы; draft блокирует freeze.
- EF/postgres (ef-postgres): unresolved, not-run — Не проверено точное соответствие закреплённому upstream для этой формы; draft блокирует freeze.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — Не проверено точное соответствие закреплённому upstream для этой формы; draft блокирует freeze.
- EF/mysql (ef-mysql): unresolved, not-run — Не проверено точное соответствие закреплённому upstream для этой формы; draft блокирует freeze.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: требуется отдельная сертификация EF/MariaDB.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0030 — Путь через коллекцию загружает Detail каждого ребёнка; корень без детей не теряется.

`db.Parents.Include(x => x.Children).ThenInclude(x => x.Detail)`

Overloads: L20-O-0015; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Путь через коллекцию загружает Detail каждого ребёнка; корень без детей не теряется.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — Не проверено точное соответствие закреплённому upstream для этой формы; draft блокирует freeze.
- EF/postgres (ef-postgres): unresolved, not-run — Не проверено точное соответствие закреплённому upstream для этой формы; draft блокирует freeze.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — Не проверено точное соответствие закреплённому upstream для этой формы; draft блокирует freeze.
- EF/mysql (ef-mysql): unresolved, not-run — Не проверено точное соответствие закреплённому upstream для этой формы; draft блокирует freeze.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: требуется отдельная сертификация EF/MariaDB.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0031 — Путь через одиночную навигацию загружает Category; корень с отсутствующей необязательной Detail не теряется.

`db.Parents.Include(x => x.Detail).ThenInclude(x => x.Category)`

Overloads: L20-O-0016; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Путь через одиночную навигацию загружает Category; корень с отсутствующей необязательной Detail не теряется.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — Не проверено точное соответствие закреплённому upstream для этой формы; draft блокирует freeze.
- EF/postgres (ef-postgres): unresolved, not-run — Не проверено точное соответствие закреплённому upstream для этой формы; draft блокирует freeze.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — Не проверено точное соответствие закреплённому upstream для этой формы; draft блокирует freeze.
- EF/mysql (ef-mysql): unresolved, not-run — Не проверено точное соответствие закреплённому upstream для этой формы; draft блокирует freeze.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: требуется отдельная сертификация EF/MariaDB.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0032 — All — L20-O-0164

`q.All(x => x.Active)`

Overloads: L20-O-0164; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Пусто → true; одна неактивная строка → false.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — All: не подтверждён закреплённый путь baseline для точной формы L20-O-0164 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — All: не подтверждён закреплённый путь baseline для точной формы L20-O-0164 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — All: не подтверждён закреплённый путь baseline для точной формы L20-O-0164 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — All: не подтверждён закреплённый путь baseline для точной формы L20-O-0164 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — All: не подтверждён закреплённый путь baseline для точной формы L20-O-0164 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — All: не подтверждён закреплённый путь baseline для точной формы L20-O-0164 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0033 — Any — L20-O-0166

`q.Any(x => x.Active)`

Overloads: L20-O-0166; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Пусто → false; одна совпавшая строка → true.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Any: не подтверждён закреплённый путь baseline для точной формы L20-O-0166 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — Any: не подтверждён закреплённый путь baseline для точной формы L20-O-0166 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — Any: не подтверждён закреплённый путь baseline для точной формы L20-O-0166 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — Any: не подтверждён закреплённый путь baseline для точной формы L20-O-0166 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — Any: не подтверждён закреплённый путь baseline для точной формы L20-O-0166 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — Any: не подтверждён закреплённый путь baseline для точной формы L20-O-0166 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0034 — Contains — L20-O-0167

`q.Select(x => x.Id).Contains(wantedId)`

Overloads: L20-O-0167; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Совпадение значения wantedId → true; отсутствующее значение и пустой вход → false.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Contains: не подтверждён закреплённый путь baseline для точной формы L20-O-0167 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — Contains: не подтверждён закреплённый путь baseline для точной формы L20-O-0167 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — Contains: не подтверждён закреплённый путь baseline для точной формы L20-O-0167 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — Contains: не подтверждён закреплённый путь baseline для точной формы L20-O-0167 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — Contains: не подтверждён закреплённый путь baseline для точной формы L20-O-0167 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — Contains: не подтверждён закреплённый путь baseline для точной формы L20-O-0167 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0035 — Contains — L20-O-0168

`q.Select(x => x.Id).Contains(wantedId, null)`

Overloads: L20-O-0168; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Совпадение значения wantedId → true; отсутствующее значение и пустой вход → false. Явный null comparer использует сравнение по умолчанию.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Contains: не подтверждён закреплённый путь baseline для точной формы L20-O-0168 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — Contains: не подтверждён закреплённый путь baseline для точной формы L20-O-0168 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — Contains: не подтверждён закреплённый путь baseline для точной формы L20-O-0168 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — Contains: не подтверждён закреплённый путь baseline для точной формы L20-O-0168 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — Contains: не подтверждён закреплённый путь baseline для точной формы L20-O-0168 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — Contains: не подтверждён закреплённый путь baseline для точной формы L20-O-0168 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0036 — AsEnumerable — L20-O-0225

`q.AsEnumerable().Select(LocalOnly)`

Overloads: L20-O-0225; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Серверный префикс сохраняется; LocalOnly исполняется только после явной клиентской границы.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — AsEnumerable: не подтверждён закреплённый путь baseline для точной формы L20-O-0225 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — AsEnumerable: не подтверждён закреплённый путь baseline для точной формы L20-O-0225 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — AsEnumerable: не подтверждён закреплённый путь baseline для точной формы L20-O-0225 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — AsEnumerable: не подтверждён закреплённый путь baseline для точной формы L20-O-0225 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — AsEnumerable: не подтверждён закреплённый путь baseline для точной формы L20-O-0225 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — AsEnumerable: не подтверждён закреплённый путь baseline для точной формы L20-O-0225 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0037 — Average — L20-O-0283

`q.Select(x => (decimal)x.Value).Average()`

Overloads: L20-O-0283; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 3; вход decimal, результат типа из сигнатуры. Пустой вход даёт ошибку пустой последовательности.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0283 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0283 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0283 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0283 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0283 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0283 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0038 — Average — L20-O-0284

`q.Average(x => (decimal)x.Value)`

Overloads: L20-O-0284; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 3; вход decimal, результат типа из сигнатуры. Пустой вход даёт ошибку пустой последовательности.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0284 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0284 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0284 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0284 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0284 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0284 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0039 — Sum — L20-O-0285

`q.Select(x => (decimal)x.Value).Sum()`

Overloads: L20-O-0285; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 9; вход decimal, результат типа из сигнатуры. Пустой вход даёт 0.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0285 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0285 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0285 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0285 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0285 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0285 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0040 — Sum — L20-O-0286

`q.Sum(x => (decimal)x.Value)`

Overloads: L20-O-0286; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 9; вход decimal, результат типа из сигнатуры. Пустой вход даёт 0.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0286 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0286 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0286 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0286 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0286 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0286 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0041 — Average — L20-O-0295

`q.Select(x => (decimal?)x.NullableValue).Average()`

Overloads: L20-O-0295; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 3; вход decimal?, результат типа из сигнатуры. Пустой вход даёт null. Null пропускается; только null равнозначно пустому входу.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0295 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0295 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0295 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0295 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0295 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0295 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0042 — Average — L20-O-0296

`q.Average(x => (decimal?)x.NullableValue)`

Overloads: L20-O-0296; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 3; вход decimal?, результат типа из сигнатуры. Пустой вход даёт null. Null пропускается; только null равнозначно пустому входу.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0296 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0296 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0296 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0296 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0296 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0296 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0043 — Sum — L20-O-0297

`q.Select(x => (decimal?)x.NullableValue).Sum()`

Overloads: L20-O-0297; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 9; вход decimal?, результат типа из сигнатуры. Пустой вход даёт 0. Null пропускается; только null равнозначно пустому входу.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0297 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0297 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0297 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0297 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0297 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0297 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0044 — Sum — L20-O-0298

`q.Sum(x => (decimal?)x.NullableValue)`

Overloads: L20-O-0298; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 9; вход decimal?, результат типа из сигнатуры. Пустой вход даёт 0. Null пропускается; только null равнозначно пустому входу.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0298 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0298 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0298 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0298 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0298 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0298 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0045 — Average — L20-O-0325

`q.Select(x => (double)x.Value).Average()`

Overloads: L20-O-0325; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 3; вход double, результат типа из сигнатуры. Пустой вход даёт ошибку пустой последовательности.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0325 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0325 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0325 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0325 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0325 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0325 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0046 — Average — L20-O-0326

`q.Select(x => (int)x.Value).Average()`

Overloads: L20-O-0326; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 3; вход int, результат типа из сигнатуры. Пустой вход даёт ошибку пустой последовательности.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0326 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0326 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0326 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0326 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0326 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0326 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0047 — Average — L20-O-0327

`q.Select(x => (long)x.Value).Average()`

Overloads: L20-O-0327; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 3; вход long, результат типа из сигнатуры. Пустой вход даёт ошибку пустой последовательности.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0327 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0327 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0327 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0327 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0327 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0327 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0048 — Average — L20-O-0328

`q.Average(x => (double)x.Value)`

Overloads: L20-O-0328; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 3; вход double, результат типа из сигнатуры. Пустой вход даёт ошибку пустой последовательности.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0328 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0328 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0328 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0328 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0328 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0328 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0049 — Average — L20-O-0329

`q.Average(x => (int)x.Value)`

Overloads: L20-O-0329; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 3; вход int, результат типа из сигнатуры. Пустой вход даёт ошибку пустой последовательности.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0329 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0329 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0329 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0329 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0329 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0329 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0050 — Average — L20-O-0330

`q.Average(x => (long)x.Value)`

Overloads: L20-O-0330; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 3; вход long, результат типа из сигнатуры. Пустой вход даёт ошибку пустой последовательности.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0330 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0330 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0330 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0330 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0330 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0330 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0051 — Sum — L20-O-0331

`q.Select(x => (double)x.Value).Sum()`

Overloads: L20-O-0331; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 9; вход double, результат типа из сигнатуры. Пустой вход даёт 0.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0331 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0331 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0331 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0331 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0331 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0331 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0052 — Sum — L20-O-0332

`q.Sum(x => (double)x.Value)`

Overloads: L20-O-0332; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 9; вход double, результат типа из сигнатуры. Пустой вход даёт 0.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0332 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0332 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0332 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0332 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0332 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0332 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0053 — Average — L20-O-0411

`q.Select(x => (double?)x.NullableValue).Average()`

Overloads: L20-O-0411; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 3; вход double?, результат типа из сигнатуры. Пустой вход даёт null. Null пропускается; только null равнозначно пустому входу.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0411 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0411 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0411 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0411 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0411 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0411 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0054 — Average — L20-O-0412

`q.Select(x => (int?)x.NullableValue).Average()`

Overloads: L20-O-0412; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 3; вход int?, результат типа из сигнатуры. Пустой вход даёт null. Null пропускается; только null равнозначно пустому входу.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0412 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0412 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0412 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0412 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0412 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0412 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0055 — Average — L20-O-0413

`q.Select(x => (long?)x.NullableValue).Average()`

Overloads: L20-O-0413; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 3; вход long?, результат типа из сигнатуры. Пустой вход даёт null. Null пропускается; только null равнозначно пустому входу.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0413 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0413 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0413 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0413 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0413 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0413 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0056 — Average — L20-O-0414

`q.Average(x => (double?)x.NullableValue)`

Overloads: L20-O-0414; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 3; вход double?, результат типа из сигнатуры. Пустой вход даёт null. Null пропускается; только null равнозначно пустому входу.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0414 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0414 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0414 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0414 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0414 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0414 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0057 — Average — L20-O-0415

`q.Average(x => (int?)x.NullableValue)`

Overloads: L20-O-0415; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 3; вход int?, результат типа из сигнатуры. Пустой вход даёт null. Null пропускается; только null равнозначно пустому входу.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0415 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0415 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0415 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0415 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0415 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0415 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0058 — Average — L20-O-0416

`q.Average(x => (long?)x.NullableValue)`

Overloads: L20-O-0416; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 3; вход long?, результат типа из сигнатуры. Пустой вход даёт null. Null пропускается; только null равнозначно пустому входу.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0416 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0416 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0416 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0416 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0416 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0416 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0059 — Sum — L20-O-0417

`q.Select(x => (double?)x.NullableValue).Sum()`

Overloads: L20-O-0417; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 9; вход double?, результат типа из сигнатуры. Пустой вход даёт 0. Null пропускается; только null равнозначно пустому входу.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0417 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0417 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0417 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0417 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0417 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0417 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0060 — Sum — L20-O-0418

`q.Sum(x => (double?)x.NullableValue)`

Overloads: L20-O-0418; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 9; вход double?, результат типа из сигнатуры. Пустой вход даёт 0. Null пропускается; только null равнозначно пустому входу.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0418 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0418 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0418 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0418 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0418 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0418 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0061 — Sum — L20-O-0616

`q.Select(x => (int)x.Value).Sum()`

Overloads: L20-O-0616; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 9; вход int, результат типа из сигнатуры. Пустой вход даёт 0.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0616 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0616 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0616 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0616 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0616 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0616 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0062 — Sum — L20-O-0617

`q.Sum(x => (int)x.Value)`

Overloads: L20-O-0617; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 9; вход int, результат типа из сигнатуры. Пустой вход даёт 0.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0617 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0617 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0617 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0617 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0617 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0617 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0063 — Sum — L20-O-0692

`q.Select(x => (int?)x.NullableValue).Sum()`

Overloads: L20-O-0692; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 9; вход int?, результат типа из сигнатуры. Пустой вход даёт 0. Null пропускается; только null равнозначно пустому входу.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0692 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0692 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0692 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0692 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0692 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0692 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0064 — Sum — L20-O-0693

`q.Sum(x => (int?)x.NullableValue)`

Overloads: L20-O-0693; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 9; вход int?, результат типа из сигнатуры. Пустой вход даёт 0. Null пропускается; только null равнозначно пустому входу.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0693 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0693 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0693 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0693 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0693 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0693 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0065 — Sum — L20-O-0705

`q.Select(x => (long)x.Value).Sum()`

Overloads: L20-O-0705; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 9; вход long, результат типа из сигнатуры. Пустой вход даёт 0.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0705 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0705 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0705 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0705 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0705 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0705 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0066 — Sum — L20-O-0706

`q.Sum(x => (long)x.Value)`

Overloads: L20-O-0706; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 9; вход long, результат типа из сигнатуры. Пустой вход даёт 0.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0706 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0706 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0706 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0706 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0706 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0706 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0067 — Sum — L20-O-0714

`q.Select(x => (long?)x.NullableValue).Sum()`

Overloads: L20-O-0714; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 9; вход long?, результат типа из сигнатуры. Пустой вход даёт 0. Null пропускается; только null равнозначно пустому входу.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0714 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0714 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0714 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0714 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0714 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0714 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0068 — Sum — L20-O-0715

`q.Sum(x => (long?)x.NullableValue)`

Overloads: L20-O-0715; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 9; вход long?, результат типа из сигнатуры. Пустой вход даёт 0. Null пропускается; только null равнозначно пустому входу.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0715 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0715 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0715 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0715 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0715 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0715 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0069 — OrderBy — L20-O-0737

`q.OrderBy(x => x.Id, null)`

Overloads: L20-O-0737; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: сортирует Id по возрастанию. Явный null comparer использует сравнение по умолчанию.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — OrderBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0737 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — OrderBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0737 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — OrderBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0737 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — OrderBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0737 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — OrderBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0737 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — OrderBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0737 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0070 — OrderByDescending — L20-O-0738

`q.OrderByDescending(x => x.Id)`

Overloads: L20-O-0738; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: сортирует Id по убыванию.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — OrderByDescending: не подтверждён закреплённый путь baseline для точной формы L20-O-0738 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — OrderByDescending: не подтверждён закреплённый путь baseline для точной формы L20-O-0738 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — OrderByDescending: не подтверждён закреплённый путь baseline для точной формы L20-O-0738 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — OrderByDescending: не подтверждён закреплённый путь baseline для точной формы L20-O-0738 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — OrderByDescending: не подтверждён закреплённый путь baseline для точной формы L20-O-0738 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — OrderByDescending: не подтверждён закреплённый путь baseline для точной формы L20-O-0738 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0071 — OrderByDescending — L20-O-0739

`q.OrderByDescending(x => x.Id, null)`

Overloads: L20-O-0739; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: сортирует Id по убыванию. Явный null comparer использует сравнение по умолчанию.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — OrderByDescending: не подтверждён закреплённый путь baseline для точной формы L20-O-0739 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — OrderByDescending: не подтверждён закреплённый путь baseline для точной формы L20-O-0739 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — OrderByDescending: не подтверждён закреплённый путь baseline для точной формы L20-O-0739 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — OrderByDescending: не подтверждён закреплённый путь baseline для точной формы L20-O-0739 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — OrderByDescending: не подтверждён закреплённый путь baseline для точной формы L20-O-0739 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — OrderByDescending: не подтверждён закреплённый путь baseline для точной формы L20-O-0739 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0072 — ThenBy — L20-O-0740

`q.OrderBy(x => x.Group).ThenBy(x => x.Id)`

Overloads: L20-O-0740; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Сохраняет первичный порядок по Group, для одинаковой группы сортирует Id по возрастанию.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — ThenBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0740 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — ThenBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0740 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — ThenBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0740 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — ThenBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0740 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — ThenBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0740 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — ThenBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0740 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0073 — ThenBy — L20-O-0741

`q.OrderBy(x => x.Group).ThenBy(x => x.Id, null)`

Overloads: L20-O-0741; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Сохраняет первичный порядок по Group, для одинаковой группы сортирует Id по возрастанию. Явный null comparer использует сравнение по умолчанию.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — ThenBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0741 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — ThenBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0741 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — ThenBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0741 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — ThenBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0741 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — ThenBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0741 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — ThenBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0741 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0074 — ThenByDescending — L20-O-0742

`q.OrderBy(x => x.Group).ThenByDescending(x => x.Id)`

Overloads: L20-O-0742; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Сохраняет первичный порядок по Group, для одинаковой группы сортирует Id по убыванию.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — ThenByDescending: не подтверждён закреплённый путь baseline для точной формы L20-O-0742 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — ThenByDescending: не подтверждён закреплённый путь baseline для точной формы L20-O-0742 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — ThenByDescending: не подтверждён закреплённый путь baseline для точной формы L20-O-0742 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — ThenByDescending: не подтверждён закреплённый путь baseline для точной формы L20-O-0742 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — ThenByDescending: не подтверждён закреплённый путь baseline для точной формы L20-O-0742 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — ThenByDescending: не подтверждён закреплённый путь baseline для точной формы L20-O-0742 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0075 — ThenByDescending — L20-O-0743

`q.OrderBy(x => x.Group).ThenByDescending(x => x.Id, null)`

Overloads: L20-O-0743; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Сохраняет первичный порядок по Group, для одинаковой группы сортирует Id по убыванию. Явный null comparer использует сравнение по умолчанию.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — ThenByDescending: не подтверждён закреплённый путь baseline для точной формы L20-O-0743 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — ThenByDescending: не подтверждён закреплённый путь baseline для точной формы L20-O-0743 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — ThenByDescending: не подтверждён закреплённый путь baseline для точной формы L20-O-0743 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — ThenByDescending: не подтверждён закреплённый путь baseline для точной формы L20-O-0743 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — ThenByDescending: не подтверждён закреплённый путь baseline для точной формы L20-O-0743 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — ThenByDescending: не подтверждён закреплённый путь baseline для точной формы L20-O-0743 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0076 — GroupBy — L20-O-0751

`q.GroupBy(x => x.NullableKey, x => x.Value)`

Overloads: L20-O-0751; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Null-ключ даёт одну группу; дубликаты сохраняют кратность. На каждый ключ группа значений Value.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — GroupBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0751 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — GroupBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0751 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — GroupBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0751 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — GroupBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0751 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — GroupBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0751 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — GroupBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0751 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0077 — GroupBy — L20-O-0752

`q.GroupBy(x => x.NullableKey, x => x.Value, null)`

Overloads: L20-O-0752; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Null-ключ даёт одну группу; дубликаты сохраняют кратность. На каждый ключ группа значений Value. Явный null comparer использует сравнение по умолчанию.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — GroupBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0752 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — GroupBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0752 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — GroupBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0752 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — GroupBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0752 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — GroupBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0752 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — GroupBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0752 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0078 — GroupBy — L20-O-0753

`q.GroupBy(x => x.NullableKey)`

Overloads: L20-O-0753; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Null-ключ даёт одну группу; дубликаты сохраняют кратность. На каждый ключ группа исходных строк.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — GroupBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0753 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — GroupBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0753 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — GroupBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0753 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — GroupBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0753 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — GroupBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0753 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — GroupBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0753 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0079 — GroupBy — L20-O-0754

`q.GroupBy(x => x.NullableKey, null)`

Overloads: L20-O-0754; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Null-ключ даёт одну группу; дубликаты сохраняют кратность. На каждый ключ группа исходных строк. Явный null comparer использует сравнение по умолчанию.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — GroupBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0754 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — GroupBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0754 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — GroupBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0754 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — GroupBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0754 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — GroupBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0754 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — GroupBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0754 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0080 — IgnoreQueryFilters — L20-O-0764

`db.Parents.IgnoreQueryFilters()`

Overloads: L20-O-0764; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Отключаются все настроенные фильтры, а не только именованный; сравниваются строки, скрытые каждым фильтром.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — IgnoreQueryFilters: не подтверждён закреплённый путь baseline для точной формы L20-O-0764 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — IgnoreQueryFilters: не подтверждён закреплённый путь baseline для точной формы L20-O-0764 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — IgnoreQueryFilters: не подтверждён закреплённый путь baseline для точной формы L20-O-0764 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — IgnoreQueryFilters: не подтверждён закреплённый путь baseline для точной формы L20-O-0764 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. IgnoreQueryFilters: не подтверждён закреплённый путь baseline для точной формы L20-O-0764 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0081 — Include — L20-O-0766

`db.Parents.Include("Children")`

Overloads: L20-O-0766; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Строковая навигация загружает детей; родитель без детей остаётся.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — Include: не подтверждён закреплённый путь baseline для точной формы L20-O-0766 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — Include: не подтверждён закреплённый путь baseline для точной формы L20-O-0766 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — Include: не подтверждён закреплённый путь baseline для точной формы L20-O-0766 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — Include: не подтверждён закреплённый путь baseline для точной формы L20-O-0766 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. Include: не подтверждён закреплённый путь baseline для точной формы L20-O-0766 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0082 — AsSingleQuery — L20-O-0767

`db.Parents.Include(p => p.Children).AsSingleQuery()`

Overloads: L20-O-0767; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Корни и коллекции сохраняют кардинальность; одна команда либо явный отказ, не тихий split.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — AsSingleQuery: не подтверждён закреплённый путь baseline для точной формы L20-O-0767 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — AsSingleQuery: не подтверждён закреплённый путь baseline для точной формы L20-O-0767 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — AsSingleQuery: не подтверждён закреплённый путь baseline для точной формы L20-O-0767 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — AsSingleQuery: не подтверждён закреплённый путь baseline для точной формы L20-O-0767 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. AsSingleQuery: не подтверждён закреплённый путь baseline для точной формы L20-O-0767 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0083 — FromSql — L20-O-0769

`db.Parents.FromSql($"SELECT * FROM Parents WHERE Id = {id}")`

Overloads: L20-O-0769; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Значение id передано параметром, возвращены только совпадающие строки.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — FromSql: не подтверждён закреплённый путь baseline для точной формы L20-O-0769 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — FromSql: не подтверждён закреплённый путь baseline для точной формы L20-O-0769 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — FromSql: не подтверждён закреплённый путь baseline для точной формы L20-O-0769 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — FromSql: не подтверждён закреплённый путь baseline для точной формы L20-O-0769 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. FromSql: не подтверждён закреплённый путь baseline для точной формы L20-O-0769 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0084 — FromSqlInterpolated — L20-O-0770

`db.Parents.FromSqlInterpolated($"SELECT * FROM Parents WHERE Id = {id}")`

Overloads: L20-O-0770; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Значение id передано параметром, возвращены только совпадающие строки.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — FromSqlInterpolated: не подтверждён закреплённый путь baseline для точной формы L20-O-0770 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — FromSqlInterpolated: не подтверждён закреплённый путь baseline для точной формы L20-O-0770 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — FromSqlInterpolated: не подтверждён закреплённый путь baseline для точной формы L20-O-0770 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — FromSqlInterpolated: не подтверждён закреплённый путь baseline для точной формы L20-O-0770 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. FromSqlInterpolated: не подтверждён закреплённый путь baseline для точной формы L20-O-0770 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0085 — GroupBy — L20-O-0773

`q.GroupBy(x => x.NullableKey, x => x.Value, (key, rows) => new { key, Count = rows.Count() })`

Overloads: L20-O-0773; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Null-ключ даёт одну группу; дубликаты сохраняют кратность. На каждый ключ одна проекция с числом элементов.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — GroupBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0773 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — GroupBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0773 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — GroupBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0773 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — GroupBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0773 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — GroupBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0773 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — GroupBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0773 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0086 — GroupBy — L20-O-0774

`q.GroupBy(x => x.NullableKey, x => x.Value, (key, rows) => new { key, Count = rows.Count() }, null)`

Overloads: L20-O-0774; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Null-ключ даёт одну группу; дубликаты сохраняют кратность. На каждый ключ одна проекция с числом элементов. Явный null comparer использует сравнение по умолчанию.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — GroupBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0774 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — GroupBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0774 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — GroupBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0774 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — GroupBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0774 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — GroupBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0774 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — GroupBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0774 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0087 — GroupBy — L20-O-0775

`q.GroupBy(x => x.NullableKey, (key, rows) => new { key, Count = rows.Count() })`

Overloads: L20-O-0775; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Null-ключ даёт одну группу; дубликаты сохраняют кратность. На каждый ключ одна проекция с числом элементов.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — GroupBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0775 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — GroupBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0775 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — GroupBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0775 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — GroupBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0775 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — GroupBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0775 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — GroupBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0775 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0088 — GroupBy — L20-O-0776

`q.GroupBy(x => x.NullableKey, (key, rows) => new { key, Count = rows.Count() }, null)`

Overloads: L20-O-0776; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Null-ключ даёт одну группу; дубликаты сохраняют кратность. На каждый ключ одна проекция с числом элементов. Явный null comparer использует сравнение по умолчанию.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — GroupBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0776 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — GroupBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0776 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — GroupBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0776 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — GroupBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0776 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — GroupBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0776 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — GroupBy: не подтверждён закреплённый путь baseline для точной формы L20-O-0776 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0089 — GroupJoin — L20-O-0778

`q.GroupJoin(other, x => x.Id, y => y.ParentId, (x, y) => new { x.Id, Count = y.Count() }, null)`

Overloads: L20-O-0778; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Один результат на внешний элемент, включая элементы с повторяющимся ключом. Пустая группа даёт Count = 0; null comparer означает сравнение по умолчанию.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — GroupJoin: не подтверждён закреплённый путь baseline для точной формы L20-O-0778 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — GroupJoin: не подтверждён закреплённый путь baseline для точной формы L20-O-0778 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — GroupJoin: не подтверждён закреплённый путь baseline для точной формы L20-O-0778 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — GroupJoin: не подтверждён закреплённый путь baseline для точной формы L20-O-0778 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — GroupJoin: не подтверждён закреплённый путь baseline для точной формы L20-O-0778 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — GroupJoin: не подтверждён закреплённый путь baseline для точной формы L20-O-0778 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0090 — Join — L20-O-0780

`q.Join(other, x => x.Id, y => y.ParentId, (x, y) => new { x.Id, y.Value }, null)`

Overloads: L20-O-0780; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Одна строка на каждую совпавшую пару; ключ без пары не возвращается. Явный null comparer использует сравнение по умолчанию.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Join: не подтверждён закреплённый путь baseline для точной формы L20-O-0780 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — Join: не подтверждён закреплённый путь baseline для точной формы L20-O-0780 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — Join: не подтверждён закреплённый путь baseline для точной формы L20-O-0780 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — Join: не подтверждён закреплённый путь baseline для точной формы L20-O-0780 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — Join: не подтверждён закреплённый путь baseline для точной формы L20-O-0780 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — Join: не подтверждён закреплённый путь baseline для точной формы L20-O-0780 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0091 — Select — L20-O-0786

`q.OrderBy(x => x.Id).Select((x, i) => new { x.Id, Index = i })`

Overloads: L20-O-0786; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Проекция сохраняет каждую строку и индекс с нуля в явном порядке.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Select: не подтверждён закреплённый путь baseline для точной формы L20-O-0786 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — Select: не подтверждён закреплённый путь baseline для точной формы L20-O-0786 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — Select: не подтверждён закреплённый путь baseline для точной формы L20-O-0786 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — Select: не подтверждён закреплённый путь baseline для точной формы L20-O-0786 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — Select: не подтверждён закреплённый путь baseline для точной формы L20-O-0786 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — Select: не подтверждён закреплённый путь baseline для точной формы L20-O-0786 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0092 — SelectMany — L20-O-0789

`q.OrderBy(x => x.Id).SelectMany((x, i) => x.Children.Where(y => y.Position >= i), (x, y) => new { x.Id, y.Value })`

Overloads: L20-O-0789; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Результат содержит все пары, прошедшие селектор; пустая коллекция не даёт строк. Индекс вычисляется по внешнему источнику до разворачивания.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — SelectMany: не подтверждён закреплённый путь baseline для точной формы L20-O-0789 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — SelectMany: не подтверждён закреплённый путь baseline для точной формы L20-O-0789 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — SelectMany: не подтверждён закреплённый путь baseline для точной формы L20-O-0789 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — SelectMany: не подтверждён закреплённый путь baseline для точной формы L20-O-0789 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — SelectMany: не подтверждён закреплённый путь baseline для точной формы L20-O-0789 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — SelectMany: не подтверждён закреплённый путь baseline для точной формы L20-O-0789 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0093 — SelectMany — L20-O-0790

`q.OrderBy(x => x.Id).SelectMany(x => x.Children)`

Overloads: L20-O-0790; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Результат содержит все пары, прошедшие селектор; пустая коллекция не даёт строк.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — SelectMany: не подтверждён закреплённый путь baseline для точной формы L20-O-0790 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — SelectMany: не подтверждён закреплённый путь baseline для точной формы L20-O-0790 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — SelectMany: не подтверждён закреплённый путь baseline для точной формы L20-O-0790 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — SelectMany: не подтверждён закреплённый путь baseline для точной формы L20-O-0790 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — SelectMany: не подтверждён закреплённый путь baseline для точной формы L20-O-0790 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — SelectMany: не подтверждён закреплённый путь baseline для точной формы L20-O-0790 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0094 — SelectMany — L20-O-0791

`q.OrderBy(x => x.Id).SelectMany((x, i) => x.Children.Where(y => y.Position >= i))`

Overloads: L20-O-0791; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Результат содержит все пары, прошедшие селектор; пустая коллекция не даёт строк. Индекс вычисляется по внешнему источнику до разворачивания.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — SelectMany: не подтверждён закреплённый путь baseline для точной формы L20-O-0791 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — SelectMany: не подтверждён закреплённый путь baseline для точной формы L20-O-0791 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — SelectMany: не подтверждён закреплённый путь baseline для точной формы L20-O-0791 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — SelectMany: не подтверждён закреплённый путь baseline для точной формы L20-O-0791 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — SelectMany: не подтверждён закреплённый путь baseline для точной формы L20-O-0791 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — SelectMany: не подтверждён закреплённый путь baseline для точной формы L20-O-0791 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0095 — Concat — L20-O-0794

`q.Select(x => x.NullableKey).Concat(other.Select(y => y.NullableKey))`

Overloads: L20-O-0794; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Кратности обеих сторон суммируются. Включить повторяющийся null на обеих сторонах; порядок не утверждается.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Concat: не подтверждён закреплённый путь baseline для точной формы L20-O-0794 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — Concat: не подтверждён закреплённый путь baseline для точной формы L20-O-0794 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — Concat: не подтверждён закреплённый путь baseline для точной формы L20-O-0794 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — Concat: не подтверждён закреплённый путь baseline для точной формы L20-O-0794 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — Concat: не подтверждён закреплённый путь baseline для точной формы L20-O-0794 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — Concat: не подтверждён закреплённый путь baseline для точной формы L20-O-0794 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0096 — DefaultIfEmpty — L20-O-0795

`q.Select(x => x.Id).DefaultIfEmpty(-1)`

Overloads: L20-O-0795; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Непустой вход сохраняет строки; пустой возвращает ровно -1.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — DefaultIfEmpty: не подтверждён закреплённый путь baseline для точной формы L20-O-0795 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — DefaultIfEmpty: не подтверждён закреплённый путь baseline для точной формы L20-O-0795 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — DefaultIfEmpty: не подтверждён закреплённый путь baseline для точной формы L20-O-0795 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — DefaultIfEmpty: не подтверждён закреплённый путь baseline для точной формы L20-O-0795 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — DefaultIfEmpty: не подтверждён закреплённый путь baseline для точной формы L20-O-0795 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — DefaultIfEmpty: не подтверждён закреплённый путь baseline для точной формы L20-O-0795 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0097 — Except — L20-O-0800

`q.Select(x => x.NullableKey).Except(other.Select(y => y.NullableKey))`

Overloads: L20-O-0800; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Уникальные значения слева, отсутствующие справа. Включить повторяющийся null на обеих сторонах; порядок не утверждается.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Except: не подтверждён закреплённый путь baseline для точной формы L20-O-0800 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — Except: не подтверждён закреплённый путь baseline для точной формы L20-O-0800 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — Except: не подтверждён закреплённый путь baseline для точной формы L20-O-0800 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — Except: не подтверждён закреплённый путь baseline для точной формы L20-O-0800 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — Except: не подтверждён закреплённый путь baseline для точной формы L20-O-0800 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — Except: не подтверждён закреплённый путь baseline для точной формы L20-O-0800 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0098 — Except — L20-O-0801

`q.Select(x => x.NullableKey).Except(other.Select(y => y.NullableKey), null)`

Overloads: L20-O-0801; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Уникальные значения слева, отсутствующие справа. Включить повторяющийся null на обеих сторонах; порядок не утверждается. Явный null comparer использует сравнение по умолчанию.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Except: не подтверждён закреплённый путь baseline для точной формы L20-O-0801 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — Except: не подтверждён закреплённый путь baseline для точной формы L20-O-0801 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — Except: не подтверждён закреплённый путь baseline для точной формы L20-O-0801 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — Except: не подтверждён закреплённый путь baseline для точной формы L20-O-0801 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — Except: не подтверждён закреплённый путь baseline для точной формы L20-O-0801 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — Except: не подтверждён закреплённый путь baseline для точной формы L20-O-0801 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0099 — Intersect — L20-O-0804

`q.Select(x => x.NullableKey).Intersect(other.Select(y => y.NullableKey))`

Overloads: L20-O-0804; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Уникальные значения из обеих сторон. Включить повторяющийся null на обеих сторонах; порядок не утверждается.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Intersect: не подтверждён закреплённый путь baseline для точной формы L20-O-0804 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — Intersect: не подтверждён закреплённый путь baseline для точной формы L20-O-0804 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — Intersect: не подтверждён закреплённый путь baseline для точной формы L20-O-0804 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — Intersect: не подтверждён закреплённый путь baseline для точной формы L20-O-0804 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — Intersect: не подтверждён закреплённый путь baseline для точной формы L20-O-0804 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — Intersect: не подтверждён закреплённый путь baseline для точной формы L20-O-0804 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0100 — Intersect — L20-O-0805

`q.Select(x => x.NullableKey).Intersect(other.Select(y => y.NullableKey), null)`

Overloads: L20-O-0805; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Уникальные значения из обеих сторон. Включить повторяющийся null на обеих сторонах; порядок не утверждается. Явный null comparer использует сравнение по умолчанию.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Intersect: не подтверждён закреплённый путь baseline для точной формы L20-O-0805 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — Intersect: не подтверждён закреплённый путь baseline для точной формы L20-O-0805 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — Intersect: не подтверждён закреплённый путь baseline для точной формы L20-O-0805 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — Intersect: не подтверждён закреплённый путь baseline для точной формы L20-O-0805 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — Intersect: не подтверждён закреплённый путь baseline для точной формы L20-O-0805 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — Intersect: не подтверждён закреплённый путь baseline для точной формы L20-O-0805 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0101 — Union — L20-O-0821

`q.Select(x => x.NullableKey).Union(other.Select(y => y.NullableKey), null)`

Overloads: L20-O-0821; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Уникальные значения из любой стороны. Включить повторяющийся null на обеих сторонах; порядок не утверждается. Явный null comparer использует сравнение по умолчанию.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Union: не подтверждён закреплённый путь baseline для точной формы L20-O-0821 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — Union: не подтверждён закреплённый путь baseline для точной формы L20-O-0821 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — Union: не подтверждён закреплённый путь baseline для точной формы L20-O-0821 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — Union: не подтверждён закреплённый путь baseline для точной формы L20-O-0821 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — Union: не подтверждён закреплённый путь baseline для точной формы L20-O-0821 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — Union: не подтверждён закреплённый путь baseline для точной формы L20-O-0821 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0102 — Where — L20-O-0825

`q.OrderBy(x => x.Id).Where((x, i) => i % 2 == 0)`

Overloads: L20-O-0825; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Возвращаются элементы с чётным индексом, начиная с нуля.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Where: не подтверждён закреплённый путь baseline для точной формы L20-O-0825 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — Where: не подтверждён закреплённый путь baseline для точной формы L20-O-0825 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — Where: не подтверждён закреплённый путь baseline для точной формы L20-O-0825 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — Where: не подтверждён закреплённый путь baseline для точной формы L20-O-0825 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — Where: не подтверждён закреплённый путь baseline для точной формы L20-O-0825 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — Where: не подтверждён закреплённый путь baseline для точной формы L20-O-0825 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0103 — DefaultIfEmpty — L20-O-0826

`q.Select(x => x.Id).DefaultIfEmpty()`

Overloads: L20-O-0826; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Непустой вход сохраняет строки; пустой возвращает ровно один default(int).

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — DefaultIfEmpty: не подтверждён закреплённый путь baseline для точной формы L20-O-0826 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — DefaultIfEmpty: не подтверждён закреплённый путь baseline для точной формы L20-O-0826 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — DefaultIfEmpty: не подтверждён закреплённый путь baseline для точной формы L20-O-0826 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — DefaultIfEmpty: не подтверждён закреплённый путь baseline для точной формы L20-O-0826 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — DefaultIfEmpty: не подтверждён закреплённый путь baseline для точной формы L20-O-0826 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — DefaultIfEmpty: не подтверждён закреплённый путь baseline для точной формы L20-O-0826 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0104 — Average — L20-O-0847

`q.Select(x => (float)x.Value).Average()`

Overloads: L20-O-0847; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 3; вход float, результат типа из сигнатуры. Пустой вход даёт ошибку пустой последовательности.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0847 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0847 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0847 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0847 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0847 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0847 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0105 — Average — L20-O-0848

`q.Average(x => (float)x.Value)`

Overloads: L20-O-0848; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 3; вход float, результат типа из сигнатуры. Пустой вход даёт ошибку пустой последовательности.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0848 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0848 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0848 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0848 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0848 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0848 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0106 — Sum — L20-O-0849

`q.Select(x => (float)x.Value).Sum()`

Overloads: L20-O-0849; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 9; вход float, результат типа из сигнатуры. Пустой вход даёт 0.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0849 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0849 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0849 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0849 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0849 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0849 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0107 — Sum — L20-O-0850

`q.Sum(x => (float)x.Value)`

Overloads: L20-O-0850; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 9; вход float, результат типа из сигнатуры. Пустой вход даёт 0.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0850 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0850 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0850 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0850 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0850 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0850 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0108 — Average — L20-O-0859

`q.Select(x => (float?)x.NullableValue).Average()`

Overloads: L20-O-0859; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 3; вход float?, результат типа из сигнатуры. Пустой вход даёт null. Null пропускается; только null равнозначно пустому входу.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0859 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0859 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0859 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0859 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0859 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0859 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0109 — Average — L20-O-0860

`q.Average(x => (float?)x.NullableValue)`

Overloads: L20-O-0860; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 3; вход float?, результат типа из сигнатуры. Пустой вход даёт null. Null пропускается; только null равнозначно пустому входу.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0860 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0860 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0860 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0860 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0860 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — Average: не подтверждён закреплённый путь baseline для точной формы L20-O-0860 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0110 — Sum — L20-O-0861

`q.Select(x => (float?)x.NullableValue).Sum()`

Overloads: L20-O-0861; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 9; вход float?, результат типа из сигнатуры. Пустой вход даёт 0. Null пропускается; только null равнозначно пустому входу.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0861 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0861 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0861 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0861 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0861 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0861 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0111 — Sum — L20-O-0862

`q.Sum(x => (float?)x.NullableValue)`

Overloads: L20-O-0862; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 9; вход float?, результат типа из сигнатуры. Пустой вход даёт 0. Null пропускается; только null равнозначно пустому входу.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0862 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0862 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0862 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0862 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0862 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — Sum: не подтверждён закреплённый путь baseline для точной формы L20-O-0862 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0112 — AllAsync — L20-O-0891

`await db.Rows.AllAsync(x => x.Active, token)`

Overloads: L20-O-0891; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Пусто → true; одна неактивная строка → false. Отдельный сценарий отмены не возвращает успешный результат.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — AllAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0891 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — AllAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0891 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — AllAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0891 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — AllAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0891 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. AllAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0891 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0113 — AnyAsync — L20-O-0892

`await db.Rows.AnyAsync(x => x.Active, token)`

Overloads: L20-O-0892; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Пусто → false; одна совпавшая строка → true. Отдельный сценарий отмены не возвращает успешный результат.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — AnyAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0892 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — AnyAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0892 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — AnyAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0892 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — AnyAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0892 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. AnyAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0892 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0114 — AnyAsync — L20-O-0893

`await db.Rows.AnyAsync(token)`

Overloads: L20-O-0893; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Пусто → false; одна совпавшая строка → true. Отдельный сценарий отмены не возвращает успешный результат.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — AnyAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0893 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — AnyAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0893 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — AnyAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0893 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — AnyAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0893 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. AnyAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0893 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0115 — ContainsAsync — L20-O-0894

`await db.Rows.Select(x => x.Id).ContainsAsync(wantedId, token)`

Overloads: L20-O-0894; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Совпадение значения wantedId → true; отсутствующее значение и пустой вход → false. Отдельный сценарий отмены не возвращает успешный результат.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — ContainsAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0894 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — ContainsAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0894 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — ContainsAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0894 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — ContainsAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0894 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. ContainsAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0894 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0116 — AverageAsync — L20-O-0902

`await db.Rows.Select(x => (decimal)x.Value).AverageAsync(token)`

Overloads: L20-O-0902; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 3; вход decimal, результат типа из сигнатуры. Пустой вход даёт ошибку пустой последовательности. Отдельный сценарий отмены не возвращает успешный результат.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0902 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0902 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0902 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0902 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0902 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0117 — AverageAsync — L20-O-0903

`await db.Rows.AverageAsync(x => (decimal)x.Value, token)`

Overloads: L20-O-0903; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 3; вход decimal, результат типа из сигнатуры. Пустой вход даёт ошибку пустой последовательности. Отдельный сценарий отмены не возвращает успешный результат.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0903 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0903 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0903 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0903 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0903 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0118 — SumAsync — L20-O-0904

`await db.Rows.Select(x => (decimal)x.Value).SumAsync(token)`

Overloads: L20-O-0904; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 9; вход decimal, результат типа из сигнатуры. Пустой вход даёт 0. Отдельный сценарий отмены не возвращает успешный результат.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0904 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0904 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0904 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0904 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0904 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0119 — SumAsync — L20-O-0905

`await db.Rows.SumAsync(x => (decimal)x.Value, token)`

Overloads: L20-O-0905; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 9; вход decimal, результат типа из сигнатуры. Пустой вход даёт 0. Отдельный сценарий отмены не возвращает успешный результат.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0905 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0905 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0905 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0905 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0905 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0120 — AverageAsync — L20-O-0906

`await db.Rows.Select(x => (decimal?)x.NullableValue).AverageAsync(token)`

Overloads: L20-O-0906; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 3; вход decimal?, результат типа из сигнатуры. Пустой вход даёт null. Null пропускается; только null равнозначно пустому входу. Отдельный сценарий отмены не возвращает успешный результат.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0906 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0906 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0906 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0906 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0906 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0121 — AverageAsync — L20-O-0907

`await db.Rows.AverageAsync(x => (decimal?)x.NullableValue, token)`

Overloads: L20-O-0907; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 3; вход decimal?, результат типа из сигнатуры. Пустой вход даёт null. Null пропускается; только null равнозначно пустому входу. Отдельный сценарий отмены не возвращает успешный результат.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0907 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0907 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0907 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0907 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0907 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0122 — SumAsync — L20-O-0908

`await db.Rows.Select(x => (decimal?)x.NullableValue).SumAsync(token)`

Overloads: L20-O-0908; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 9; вход decimal?, результат типа из сигнатуры. Пустой вход даёт 0. Null пропускается; только null равнозначно пустому входу. Отдельный сценарий отмены не возвращает успешный результат.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0908 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0908 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0908 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0908 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0908 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0123 — SumAsync — L20-O-0909

`await db.Rows.SumAsync(x => (decimal?)x.NullableValue, token)`

Overloads: L20-O-0909; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 9; вход decimal?, результат типа из сигнатуры. Пустой вход даёт 0. Null пропускается; только null равнозначно пустому входу. Отдельный сценарий отмены не возвращает успешный результат.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0909 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0909 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0909 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0909 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0909 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0124 — AverageAsync — L20-O-0910

`await db.Rows.Select(x => (double)x.Value).AverageAsync(token)`

Overloads: L20-O-0910; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 3; вход double, результат типа из сигнатуры. Пустой вход даёт ошибку пустой последовательности. Отдельный сценарий отмены не возвращает успешный результат.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0910 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0910 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0910 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0910 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0910 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0125 — AverageAsync — L20-O-0911

`await db.Rows.Select(x => (int)x.Value).AverageAsync(token)`

Overloads: L20-O-0911; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 3; вход int, результат типа из сигнатуры. Пустой вход даёт ошибку пустой последовательности. Отдельный сценарий отмены не возвращает успешный результат.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0911 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0911 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0911 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0911 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0911 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0126 — AverageAsync — L20-O-0912

`await db.Rows.Select(x => (long)x.Value).AverageAsync(token)`

Overloads: L20-O-0912; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 3; вход long, результат типа из сигнатуры. Пустой вход даёт ошибку пустой последовательности. Отдельный сценарий отмены не возвращает успешный результат.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0912 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0912 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0912 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0912 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0912 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0127 — AverageAsync — L20-O-0913

`await db.Rows.AverageAsync(x => (double)x.Value, token)`

Overloads: L20-O-0913; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 3; вход double, результат типа из сигнатуры. Пустой вход даёт ошибку пустой последовательности. Отдельный сценарий отмены не возвращает успешный результат.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0913 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0913 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0913 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0913 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0913 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0128 — AverageAsync — L20-O-0914

`await db.Rows.AverageAsync(x => (int)x.Value, token)`

Overloads: L20-O-0914; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 3; вход int, результат типа из сигнатуры. Пустой вход даёт ошибку пустой последовательности. Отдельный сценарий отмены не возвращает успешный результат.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0914 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0914 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0914 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0914 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0914 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0129 — AverageAsync — L20-O-0915

`await db.Rows.AverageAsync(x => (long)x.Value, token)`

Overloads: L20-O-0915; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 3; вход long, результат типа из сигнатуры. Пустой вход даёт ошибку пустой последовательности. Отдельный сценарий отмены не возвращает успешный результат.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0915 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0915 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0915 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0915 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0915 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0130 — SumAsync — L20-O-0916

`await db.Rows.Select(x => (double)x.Value).SumAsync(token)`

Overloads: L20-O-0916; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 9; вход double, результат типа из сигнатуры. Пустой вход даёт 0. Отдельный сценарий отмены не возвращает успешный результат.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0916 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0916 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0916 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0916 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0916 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0131 — SumAsync — L20-O-0917

`await db.Rows.SumAsync(x => (double)x.Value, token)`

Overloads: L20-O-0917; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 9; вход double, результат типа из сигнатуры. Пустой вход даёт 0. Отдельный сценарий отмены не возвращает успешный результат.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0917 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0917 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0917 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0917 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0917 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0132 — AverageAsync — L20-O-0918

`await db.Rows.Select(x => (double?)x.NullableValue).AverageAsync(token)`

Overloads: L20-O-0918; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 3; вход double?, результат типа из сигнатуры. Пустой вход даёт null. Null пропускается; только null равнозначно пустому входу. Отдельный сценарий отмены не возвращает успешный результат.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0918 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0918 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0918 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0918 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0918 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0133 — AverageAsync — L20-O-0919

`await db.Rows.Select(x => (int?)x.NullableValue).AverageAsync(token)`

Overloads: L20-O-0919; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 3; вход int?, результат типа из сигнатуры. Пустой вход даёт null. Null пропускается; только null равнозначно пустому входу. Отдельный сценарий отмены не возвращает успешный результат.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0919 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0919 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0919 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0919 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0919 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0134 — AverageAsync — L20-O-0920

`await db.Rows.Select(x => (long?)x.NullableValue).AverageAsync(token)`

Overloads: L20-O-0920; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 3; вход long?, результат типа из сигнатуры. Пустой вход даёт null. Null пропускается; только null равнозначно пустому входу. Отдельный сценарий отмены не возвращает успешный результат.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0920 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0920 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0920 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0920 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0920 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0135 — AverageAsync — L20-O-0921

`await db.Rows.AverageAsync(x => (double?)x.NullableValue, token)`

Overloads: L20-O-0921; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 3; вход double?, результат типа из сигнатуры. Пустой вход даёт null. Null пропускается; только null равнозначно пустому входу. Отдельный сценарий отмены не возвращает успешный результат.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0921 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0921 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0921 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0921 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0921 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0136 — AverageAsync — L20-O-0922

`await db.Rows.AverageAsync(x => (int?)x.NullableValue, token)`

Overloads: L20-O-0922; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 3; вход int?, результат типа из сигнатуры. Пустой вход даёт null. Null пропускается; только null равнозначно пустому входу. Отдельный сценарий отмены не возвращает успешный результат.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0922 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0922 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0922 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0922 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0922 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0137 — AverageAsync — L20-O-0923

`await db.Rows.AverageAsync(x => (long?)x.NullableValue, token)`

Overloads: L20-O-0923; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 3; вход long?, результат типа из сигнатуры. Пустой вход даёт null. Null пропускается; только null равнозначно пустому входу. Отдельный сценарий отмены не возвращает успешный результат.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0923 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0923 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0923 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0923 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0923 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0138 — SumAsync — L20-O-0924

`await db.Rows.Select(x => (double?)x.NullableValue).SumAsync(token)`

Overloads: L20-O-0924; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 9; вход double?, результат типа из сигнатуры. Пустой вход даёт 0. Null пропускается; только null равнозначно пустому входу. Отдельный сценарий отмены не возвращает успешный результат.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0924 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0924 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0924 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0924 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0924 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0139 — SumAsync — L20-O-0925

`await db.Rows.SumAsync(x => (double?)x.NullableValue, token)`

Overloads: L20-O-0925; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 9; вход double?, результат типа из сигнатуры. Пустой вход даёт 0. Null пропускается; только null равнозначно пустому входу. Отдельный сценарий отмены не возвращает успешный результат.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0925 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0925 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0925 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0925 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0925 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0140 — CountAsync — L20-O-0926

`await db.Rows.CountAsync(x => x.Active, token)`

Overloads: L20-O-0926; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Количество совпадений с кратностью в Int32, пусто → 0; непредставимое количество не переполняется молча. Отдельный сценарий отмены не возвращает успешный результат.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — CountAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0926 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — CountAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0926 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — CountAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0926 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — CountAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0926 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. CountAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0926 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0141 — CountAsync — L20-O-0927

`await db.Rows.CountAsync(token)`

Overloads: L20-O-0927; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Количество совпадений с кратностью в Int32, пусто → 0; непредставимое количество не переполняется молча. Отдельный сценарий отмены не возвращает успешный результат.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — CountAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0927 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — CountAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0927 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — CountAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0927 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — CountAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0927 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. CountAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0927 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0142 — SumAsync — L20-O-0930

`await db.Rows.Select(x => (int)x.Value).SumAsync(token)`

Overloads: L20-O-0930; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 9; вход int, результат типа из сигнатуры. Пустой вход даёт 0. Отдельный сценарий отмены не возвращает успешный результат.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0930 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0930 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0930 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0930 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0930 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0143 — SumAsync — L20-O-0931

`await db.Rows.SumAsync(x => (int)x.Value, token)`

Overloads: L20-O-0931; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 9; вход int, результат типа из сигнатуры. Пустой вход даёт 0. Отдельный сценарий отмены не возвращает успешный результат.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0931 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0931 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0931 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0931 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0931 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0144 — SumAsync — L20-O-0932

`await db.Rows.Select(x => (int?)x.NullableValue).SumAsync(token)`

Overloads: L20-O-0932; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 9; вход int?, результат типа из сигнатуры. Пустой вход даёт 0. Null пропускается; только null равнозначно пустому входу. Отдельный сценарий отмены не возвращает успешный результат.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0932 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0932 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0932 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0932 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0932 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0145 — SumAsync — L20-O-0933

`await db.Rows.SumAsync(x => (int?)x.NullableValue, token)`

Overloads: L20-O-0933; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 9; вход int?, результат типа из сигнатуры. Пустой вход даёт 0. Null пропускается; только null равнозначно пустому входу. Отдельный сценарий отмены не возвращает успешный результат.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0933 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0933 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0933 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0933 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0933 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0146 — LongCountAsync — L20-O-0934

`await db.Rows.LongCountAsync(x => x.Active, token)`

Overloads: L20-O-0934; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Количество совпадений с кратностью в Int64, пусто → 0. Отдельный сценарий отмены не возвращает успешный результат.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — LongCountAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0934 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — LongCountAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0934 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — LongCountAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0934 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — LongCountAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0934 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. LongCountAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0934 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0147 — LongCountAsync — L20-O-0935

`await db.Rows.LongCountAsync(token)`

Overloads: L20-O-0935; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Количество совпадений с кратностью в Int64, пусто → 0. Отдельный сценарий отмены не возвращает успешный результат.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — LongCountAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0935 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — LongCountAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0935 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — LongCountAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0935 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — LongCountAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0935 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. LongCountAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0935 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0148 — SumAsync — L20-O-0936

`await db.Rows.Select(x => (long)x.Value).SumAsync(token)`

Overloads: L20-O-0936; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 9; вход long, результат типа из сигнатуры. Пустой вход даёт 0. Отдельный сценарий отмены не возвращает успешный результат.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0936 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0936 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0936 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0936 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0936 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0149 — SumAsync — L20-O-0937

`await db.Rows.SumAsync(x => (long)x.Value, token)`

Overloads: L20-O-0937; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 9; вход long, результат типа из сигнатуры. Пустой вход даёт 0. Отдельный сценарий отмены не возвращает успешный результат.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0937 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0937 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0937 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0937 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0937 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0150 — SumAsync — L20-O-0938

`await db.Rows.Select(x => (long?)x.NullableValue).SumAsync(token)`

Overloads: L20-O-0938; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 9; вход long?, результат типа из сигнатуры. Пустой вход даёт 0. Null пропускается; только null равнозначно пустому входу. Отдельный сценарий отмены не возвращает успешный результат.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0938 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0938 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0938 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0938 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0938 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0151 — SumAsync — L20-O-0939

`await db.Rows.SumAsync(x => (long?)x.NullableValue, token)`

Overloads: L20-O-0939; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 9; вход long?, результат типа из сигнатуры. Пустой вход даёт 0. Null пропускается; только null равнозначно пустому входу. Отдельный сценарий отмены не возвращает успешный результат.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0939 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0939 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0939 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0939 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0939 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0152 — AverageAsync — L20-O-0940

`await db.Rows.Select(x => (float)x.Value).AverageAsync(token)`

Overloads: L20-O-0940; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 3; вход float, результат типа из сигнатуры. Пустой вход даёт ошибку пустой последовательности. Отдельный сценарий отмены не возвращает успешный результат.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0940 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0940 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0940 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0940 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0940 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0153 — AverageAsync — L20-O-0941

`await db.Rows.AverageAsync(x => (float)x.Value, token)`

Overloads: L20-O-0941; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 3; вход float, результат типа из сигнатуры. Пустой вход даёт ошибку пустой последовательности. Отдельный сценарий отмены не возвращает успешный результат.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0941 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0941 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0941 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0941 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0941 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0154 — SumAsync — L20-O-0942

`await db.Rows.Select(x => (float)x.Value).SumAsync(token)`

Overloads: L20-O-0942; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 9; вход float, результат типа из сигнатуры. Пустой вход даёт 0. Отдельный сценарий отмены не возвращает успешный результат.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0942 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0942 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0942 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0942 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0942 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0155 — SumAsync — L20-O-0943

`await db.Rows.SumAsync(x => (float)x.Value, token)`

Overloads: L20-O-0943; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 9; вход float, результат типа из сигнатуры. Пустой вход даёт 0. Отдельный сценарий отмены не возвращает успешный результат.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0943 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0943 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0943 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0943 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0943 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0156 — AverageAsync — L20-O-0944

`await db.Rows.Select(x => (float?)x.NullableValue).AverageAsync(token)`

Overloads: L20-O-0944; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 3; вход float?, результат типа из сигнатуры. Пустой вход даёт null. Null пропускается; только null равнозначно пустому входу. Отдельный сценарий отмены не возвращает успешный результат.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0944 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0944 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0944 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0944 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0944 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0157 — AverageAsync — L20-O-0945

`await db.Rows.AverageAsync(x => (float?)x.NullableValue, token)`

Overloads: L20-O-0945; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 3; вход float?, результат типа из сигнатуры. Пустой вход даёт null. Null пропускается; только null равнозначно пустому входу. Отдельный сценарий отмены не возвращает успешный результат.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0945 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0945 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0945 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0945 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. AverageAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0945 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0158 — SumAsync — L20-O-0946

`await db.Rows.Select(x => (float?)x.NullableValue).SumAsync(token)`

Overloads: L20-O-0946; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 9; вход float?, результат типа из сигнатуры. Пустой вход даёт 0. Null пропускается; только null равнозначно пустому входу. Отдельный сценарий отмены не возвращает успешный результат.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0946 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0946 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0946 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0946 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0946 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0159 — SumAsync — L20-O-0947

`await db.Rows.SumAsync(x => (float?)x.NullableValue, token)`

Overloads: L20-O-0947; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для значений 2, 2, 5 результат 9; вход float?, результат типа из сигнатуры. Пустой вход даёт 0. Null пропускается; только null равнозначно пустому входу. Отдельный сценарий отмены не возвращает успешный результат.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0947 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0947 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0947 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0947 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. SumAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0947 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0160 — MaxAsync — L20-O-0948

`await db.Rows.MaxAsync(x => x.NullableValue, token)`

Overloads: L20-O-0948; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для null, 2, 2, 5 экстремум 5; для пустого nullable-входа и только null результат null. Отдельный сценарий отмены не возвращает успешный результат.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — MaxAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0948 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — MaxAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0948 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — MaxAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0948 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — MaxAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0948 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. MaxAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0948 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0161 — MinAsync — L20-O-0949

`await db.Rows.MinAsync(x => x.NullableValue, token)`

Overloads: L20-O-0949; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для null, 2, 2, 5 экстремум 2; для пустого nullable-входа и только null результат null. Отдельный сценарий отмены не возвращает успешный результат.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — MinAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0949 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — MinAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0949 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — MinAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0949 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — MinAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0949 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. MinAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0949 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0162 — FirstAsync — L20-O-0951

`await db.Rows.OrderBy(x => x.Id).Select(x => x.Id).FirstAsync(id => id > 0, token)`

Overloads: L20-O-0951; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Найденное значение — первый подходящий Id; при отсутствии значения — явная ошибка. Отдельный сценарий отмены не возвращает успешный результат.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — FirstAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0951 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — FirstAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0951 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — FirstAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0951 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — FirstAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0951 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. FirstAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0951 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0163 — FirstAsync — L20-O-0952

`await db.Rows.OrderBy(x => x.Id).Select(x => x.Id).FirstAsync(token)`

Overloads: L20-O-0952; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Найденное значение — первый подходящий Id; при отсутствии значения — явная ошибка. Отдельный сценарий отмены не возвращает успешный результат.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — FirstAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0952 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — FirstAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0952 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — FirstAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0952 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — FirstAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0952 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. FirstAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0952 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0164 — MaxAsync — L20-O-0955

`await db.Rows.Select(x => x.NullableValue).MaxAsync(token)`

Overloads: L20-O-0955; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для null, 2, 2, 5 экстремум 5; для пустого nullable-входа и только null результат null. Отдельный сценарий отмены не возвращает успешный результат.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — MaxAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0955 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — MaxAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0955 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — MaxAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0955 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — MaxAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0955 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. MaxAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0955 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0165 — MinAsync — L20-O-0956

`await db.Rows.Select(x => x.NullableValue).MinAsync(token)`

Overloads: L20-O-0956; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для null, 2, 2, 5 экстремум 2; для пустого nullable-входа и только null результат null. Отдельный сценарий отмены не возвращает успешный результат.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — MinAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0956 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — MinAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0956 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — MinAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0956 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — MinAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0956 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. MinAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0956 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0166 — SingleAsync — L20-O-0957

`await db.Rows.OrderBy(x => x.Id).Select(x => x.Id).SingleAsync(id => id > 0, token)`

Overloads: L20-O-0957; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Найденное значение — единственный подходящий Id; при отсутствии значения — явная ошибка. Два совпадения дают ошибку кардинальности. Отдельный сценарий отмены не возвращает успешный результат.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — SingleAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0957 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — SingleAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0957 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — SingleAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0957 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — SingleAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0957 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. SingleAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0957 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0167 — SingleAsync — L20-O-0958

`await db.Rows.OrderBy(x => x.Id).Select(x => x.Id).SingleAsync(token)`

Overloads: L20-O-0958; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Найденное значение — единственный подходящий Id; при отсутствии значения — явная ошибка. Два совпадения дают ошибку кардинальности. Отдельный сценарий отмены не возвращает успешный результат.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — SingleAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0958 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — SingleAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0958 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — SingleAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0958 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — SingleAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0958 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. SingleAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0958 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0168 — FirstOrDefaultAsync — L20-O-0960

`await db.Rows.OrderBy(x => x.Id).Select(x => x.Id).FirstOrDefaultAsync(id => id > 0, token)`

Overloads: L20-O-0960; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Найденное значение — первый подходящий Id; при отсутствии значения — default(int). Отдельный сценарий отмены не возвращает успешный результат.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — FirstOrDefaultAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0960 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — FirstOrDefaultAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0960 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — FirstOrDefaultAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0960 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — FirstOrDefaultAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0960 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. FirstOrDefaultAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0960 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0169 — FirstOrDefaultAsync — L20-O-0961

`await db.Rows.OrderBy(x => x.Id).Select(x => x.Id).FirstOrDefaultAsync(token)`

Overloads: L20-O-0961; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Найденное значение — первый подходящий Id; при отсутствии значения — default(int). Отдельный сценарий отмены не возвращает успешный результат.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — FirstOrDefaultAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0961 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — FirstOrDefaultAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0961 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — FirstOrDefaultAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0961 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — FirstOrDefaultAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0961 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. FirstOrDefaultAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0961 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0170 — SingleOrDefaultAsync — L20-O-0964

`await db.Rows.OrderBy(x => x.Id).Select(x => x.Id).SingleOrDefaultAsync(id => id > 0, token)`

Overloads: L20-O-0964; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Найденное значение — единственный подходящий Id; при отсутствии значения — default(int). Два совпадения дают ошибку кардинальности. Отдельный сценарий отмены не возвращает успешный результат.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — SingleOrDefaultAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0964 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — SingleOrDefaultAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0964 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — SingleOrDefaultAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0964 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — SingleOrDefaultAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0964 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. SingleOrDefaultAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0964 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0171 — SingleOrDefaultAsync — L20-O-0965

`await db.Rows.OrderBy(x => x.Id).Select(x => x.Id).SingleOrDefaultAsync(token)`

Overloads: L20-O-0965; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Найденное значение — единственный подходящий Id; при отсутствии значения — default(int). Два совпадения дают ошибку кардинальности. Отдельный сценарий отмены не возвращает успешный результат.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): unresolved, not-run — SingleOrDefaultAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0965 в данном профиле; ожидание не является runtime-свидетельством.
- EF/postgres (ef-postgres): unresolved, not-run — SingleOrDefaultAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0965 в данном профиле; ожидание не является runtime-свидетельством.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — SingleOrDefaultAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0965 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mysql (ef-mysql): unresolved, not-run — SingleOrDefaultAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0965 в данном профиле; ожидание не является runtime-свидетельством.
- EF/mariadb (ef-mariadb): unresolved, not-run — Условная применимость: отдельная сертификация EF/MariaDB. SingleOrDefaultAsync: не подтверждён закреплённый путь baseline для точной формы L20-O-0965 в данном профиле; ожидание не является runtime-свидетельством.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует.

### L20-C-0172 — Max — L20-O-0984

`q.Max(x => x.NullableValue)`

Overloads: L20-O-0984; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для null, 2, 2, 5 экстремум 5; для пустого nullable-входа и только null результат null.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Max: не подтверждён закреплённый путь baseline для точной формы L20-O-0984 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — Max: не подтверждён закреплённый путь baseline для точной формы L20-O-0984 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — Max: не подтверждён закреплённый путь baseline для точной формы L20-O-0984 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — Max: не подтверждён закреплённый путь baseline для точной формы L20-O-0984 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — Max: не подтверждён закреплённый путь baseline для точной формы L20-O-0984 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — Max: не подтверждён закреплённый путь baseline для точной формы L20-O-0984 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0173 — Min — L20-O-0985

`q.Min(x => x.NullableValue)`

Overloads: L20-O-0985; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для null, 2, 2, 5 экстремум 2; для пустого nullable-входа и только null результат null.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Min: не подтверждён закреплённый путь baseline для точной формы L20-O-0985 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — Min: не подтверждён закреплённый путь baseline для точной формы L20-O-0985 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — Min: не подтверждён закреплённый путь baseline для точной формы L20-O-0985 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — Min: не подтверждён закреплённый путь baseline для точной формы L20-O-0985 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — Min: не подтверждён закреплённый путь baseline для точной формы L20-O-0985 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — Min: не подтверждён закреплённый путь baseline для точной формы L20-O-0985 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0174 — ElementAt — L20-O-1005

`q.OrderBy(x => x.Id).Select(x => x.Id).ElementAt(1)`

Overloads: L20-O-1005; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Найденное значение — второй Id; при отсутствии значения — явная ошибка.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — ElementAt: не подтверждён закреплённый путь baseline для точной формы L20-O-1005 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — ElementAt: не подтверждён закреплённый путь baseline для точной формы L20-O-1005 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — ElementAt: не подтверждён закреплённый путь baseline для точной формы L20-O-1005 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — ElementAt: не подтверждён закреплённый путь baseline для точной формы L20-O-1005 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — ElementAt: не подтверждён закреплённый путь baseline для точной формы L20-O-1005 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — ElementAt: не подтверждён закреплённый путь baseline для точной формы L20-O-1005 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0175 — First — L20-O-1006

`q.OrderBy(x => x.Id).Select(x => x.Id).First()`

Overloads: L20-O-1006; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Найденное значение — первый подходящий Id; при отсутствии значения — явная ошибка.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — First: не подтверждён закреплённый путь baseline для точной формы L20-O-1006 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — First: не подтверждён закреплённый путь baseline для точной формы L20-O-1006 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — First: не подтверждён закреплённый путь baseline для точной формы L20-O-1006 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — First: не подтверждён закреплённый путь baseline для точной формы L20-O-1006 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — First: не подтверждён закреплённый путь baseline для точной формы L20-O-1006 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — First: не подтверждён закреплённый путь baseline для точной формы L20-O-1006 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0176 — First — L20-O-1007

`q.OrderBy(x => x.Id).Select(x => x.Id).First(id => id > 0)`

Overloads: L20-O-1007; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Найденное значение — первый подходящий Id; при отсутствии значения — явная ошибка.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — First: не подтверждён закреплённый путь baseline для точной формы L20-O-1007 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — First: не подтверждён закреплённый путь baseline для точной формы L20-O-1007 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — First: не подтверждён закреплённый путь baseline для точной формы L20-O-1007 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — First: не подтверждён закреплённый путь baseline для точной формы L20-O-1007 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — First: не подтверждён закреплённый путь baseline для точной формы L20-O-1007 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — First: не подтверждён закреплённый путь baseline для точной формы L20-O-1007 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0177 — FirstOrDefault — L20-O-1008

`q.OrderBy(x => x.Id).Select(x => x.Id).FirstOrDefault(id => id > 0, -1)`

Overloads: L20-O-1008; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Найденное значение — первый подходящий Id; при отсутствии значения — -1.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — FirstOrDefault: не подтверждён закреплённый путь baseline для точной формы L20-O-1008 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — FirstOrDefault: не подтверждён закреплённый путь baseline для точной формы L20-O-1008 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — FirstOrDefault: не подтверждён закреплённый путь baseline для точной формы L20-O-1008 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — FirstOrDefault: не подтверждён закреплённый путь baseline для точной формы L20-O-1008 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — FirstOrDefault: не подтверждён закреплённый путь baseline для точной формы L20-O-1008 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — FirstOrDefault: не подтверждён закреплённый путь baseline для точной формы L20-O-1008 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0178 — FirstOrDefault — L20-O-1009

`q.OrderBy(x => x.Id).Select(x => x.Id).FirstOrDefault(-1)`

Overloads: L20-O-1009; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Найденное значение — первый подходящий Id; при отсутствии значения — -1.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — FirstOrDefault: не подтверждён закреплённый путь baseline для точной формы L20-O-1009 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — FirstOrDefault: не подтверждён закреплённый путь baseline для точной формы L20-O-1009 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — FirstOrDefault: не подтверждён закреплённый путь baseline для точной формы L20-O-1009 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — FirstOrDefault: не подтверждён закреплённый путь baseline для точной формы L20-O-1009 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — FirstOrDefault: не подтверждён закреплённый путь baseline для точной формы L20-O-1009 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — FirstOrDefault: не подтверждён закреплённый путь baseline для точной формы L20-O-1009 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0179 — Single — L20-O-1014

`q.OrderBy(x => x.Id).Select(x => x.Id).Single()`

Overloads: L20-O-1014; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Найденное значение — единственный подходящий Id; при отсутствии значения — явная ошибка. Два совпадения дают ошибку кардинальности.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Single: не подтверждён закреплённый путь baseline для точной формы L20-O-1014 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — Single: не подтверждён закреплённый путь baseline для точной формы L20-O-1014 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — Single: не подтверждён закреплённый путь baseline для точной формы L20-O-1014 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — Single: не подтверждён закреплённый путь baseline для точной формы L20-O-1014 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — Single: не подтверждён закреплённый путь baseline для точной формы L20-O-1014 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — Single: не подтверждён закреплённый путь baseline для точной формы L20-O-1014 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0180 — Single — L20-O-1015

`q.OrderBy(x => x.Id).Select(x => x.Id).Single(id => id > 0)`

Overloads: L20-O-1015; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Найденное значение — единственный подходящий Id; при отсутствии значения — явная ошибка. Два совпадения дают ошибку кардинальности.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Single: не подтверждён закреплённый путь baseline для точной формы L20-O-1015 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — Single: не подтверждён закреплённый путь baseline для точной формы L20-O-1015 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — Single: не подтверждён закреплённый путь baseline для точной формы L20-O-1015 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — Single: не подтверждён закреплённый путь baseline для точной формы L20-O-1015 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — Single: не подтверждён закреплённый путь baseline для точной формы L20-O-1015 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — Single: не подтверждён закреплённый путь baseline для точной формы L20-O-1015 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0181 — SingleOrDefault — L20-O-1016

`q.OrderBy(x => x.Id).Select(x => x.Id).SingleOrDefault(id => id > 0, -1)`

Overloads: L20-O-1016; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Найденное значение — единственный подходящий Id; при отсутствии значения — -1. Два совпадения дают ошибку кардинальности.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — SingleOrDefault: не подтверждён закреплённый путь baseline для точной формы L20-O-1016 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — SingleOrDefault: не подтверждён закреплённый путь baseline для точной формы L20-O-1016 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — SingleOrDefault: не подтверждён закреплённый путь baseline для точной формы L20-O-1016 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — SingleOrDefault: не подтверждён закреплённый путь baseline для точной формы L20-O-1016 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — SingleOrDefault: не подтверждён закреплённый путь baseline для точной формы L20-O-1016 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — SingleOrDefault: не подтверждён закреплённый путь baseline для точной формы L20-O-1016 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0182 — SingleOrDefault — L20-O-1017

`q.OrderBy(x => x.Id).Select(x => x.Id).SingleOrDefault(-1)`

Overloads: L20-O-1017; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Найденное значение — единственный подходящий Id; при отсутствии значения — -1. Два совпадения дают ошибку кардинальности.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — SingleOrDefault: не подтверждён закреплённый путь baseline для точной формы L20-O-1017 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — SingleOrDefault: не подтверждён закреплённый путь baseline для точной формы L20-O-1017 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — SingleOrDefault: не подтверждён закреплённый путь baseline для точной формы L20-O-1017 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — SingleOrDefault: не подтверждён закреплённый путь baseline для точной формы L20-O-1017 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — SingleOrDefault: не подтверждён закреплённый путь baseline для точной формы L20-O-1017 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — SingleOrDefault: не подтверждён закреплённый путь baseline для точной формы L20-O-1017 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0183 — ElementAtOrDefault — L20-O-1034

`q.OrderBy(x => x.Id).Select(x => x.Id).ElementAtOrDefault(^1)`

Overloads: L20-O-1034; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Найденное значение — последний Id; при отсутствии значения — default(int).

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — ElementAtOrDefault: не подтверждён закреплённый путь baseline для точной формы L20-O-1034 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — ElementAtOrDefault: не подтверждён закреплённый путь baseline для точной формы L20-O-1034 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — ElementAtOrDefault: не подтверждён закреплённый путь baseline для точной формы L20-O-1034 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — ElementAtOrDefault: не подтверждён закреплённый путь baseline для точной формы L20-O-1034 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — ElementAtOrDefault: не подтверждён закреплённый путь baseline для точной формы L20-O-1034 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — ElementAtOrDefault: не подтверждён закреплённый путь baseline для точной формы L20-O-1034 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0184 — ElementAtOrDefault — L20-O-1035

`q.OrderBy(x => x.Id).Select(x => x.Id).ElementAtOrDefault(1)`

Overloads: L20-O-1035; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Найденное значение — второй Id; при отсутствии значения — default(int).

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — ElementAtOrDefault: не подтверждён закреплённый путь baseline для точной формы L20-O-1035 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — ElementAtOrDefault: не подтверждён закреплённый путь baseline для точной формы L20-O-1035 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — ElementAtOrDefault: не подтверждён закреплённый путь baseline для точной формы L20-O-1035 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — ElementAtOrDefault: не подтверждён закреплённый путь baseline для точной формы L20-O-1035 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — ElementAtOrDefault: не подтверждён закреплённый путь baseline для точной формы L20-O-1035 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — ElementAtOrDefault: не подтверждён закреплённый путь baseline для точной формы L20-O-1035 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0185 — FirstOrDefault — L20-O-1036

`q.OrderBy(x => x.Id).Select(x => x.Id).FirstOrDefault()`

Overloads: L20-O-1036; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Найденное значение — первый подходящий Id; при отсутствии значения — default(int).

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — FirstOrDefault: не подтверждён закреплённый путь baseline для точной формы L20-O-1036 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — FirstOrDefault: не подтверждён закреплённый путь baseline для точной формы L20-O-1036 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — FirstOrDefault: не подтверждён закреплённый путь baseline для точной формы L20-O-1036 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — FirstOrDefault: не подтверждён закреплённый путь baseline для точной формы L20-O-1036 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — FirstOrDefault: не подтверждён закреплённый путь baseline для точной формы L20-O-1036 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — FirstOrDefault: не подтверждён закреплённый путь baseline для точной формы L20-O-1036 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0186 — FirstOrDefault — L20-O-1037

`q.OrderBy(x => x.Id).Select(x => x.Id).FirstOrDefault(id => id > 0)`

Overloads: L20-O-1037; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Найденное значение — первый подходящий Id; при отсутствии значения — default(int).

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — FirstOrDefault: не подтверждён закреплённый путь baseline для точной формы L20-O-1037 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — FirstOrDefault: не подтверждён закреплённый путь baseline для точной формы L20-O-1037 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — FirstOrDefault: не подтверждён закреплённый путь baseline для точной формы L20-O-1037 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — FirstOrDefault: не подтверждён закреплённый путь baseline для точной формы L20-O-1037 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — FirstOrDefault: не подтверждён закреплённый путь baseline для точной формы L20-O-1037 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — FirstOrDefault: не подтверждён закреплённый путь baseline для точной формы L20-O-1037 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0187 — Max — L20-O-1040

`q.Select(x => x.NullableValue).Max()`

Overloads: L20-O-1040; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для null, 2, 2, 5 экстремум 5; для пустого nullable-входа и только null результат null.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Max: не подтверждён закреплённый путь baseline для точной формы L20-O-1040 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — Max: не подтверждён закреплённый путь baseline для точной формы L20-O-1040 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — Max: не подтверждён закреплённый путь baseline для точной формы L20-O-1040 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — Max: не подтверждён закреплённый путь baseline для точной формы L20-O-1040 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — Max: не подтверждён закреплённый путь baseline для точной формы L20-O-1040 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — Max: не подтверждён закреплённый путь baseline для точной формы L20-O-1040 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0188 — Max — L20-O-1041

`q.Select(x => x.NullableValue).Max(null)`

Overloads: L20-O-1041; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для null, 2, 2, 5 экстремум 5; для пустого nullable-входа и только null результат null. Явный null comparer использует сравнение по умолчанию.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Max: не подтверждён закреплённый путь baseline для точной формы L20-O-1041 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — Max: не подтверждён закреплённый путь baseline для точной формы L20-O-1041 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — Max: не подтверждён закреплённый путь baseline для точной формы L20-O-1041 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — Max: не подтверждён закреплённый путь baseline для точной формы L20-O-1041 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — Max: не подтверждён закреплённый путь baseline для точной формы L20-O-1041 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — Max: не подтверждён закреплённый путь baseline для точной формы L20-O-1041 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0189 — Min — L20-O-1045

`q.Select(x => x.NullableValue).Min()`

Overloads: L20-O-1045; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для null, 2, 2, 5 экстремум 2; для пустого nullable-входа и только null результат null.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Min: не подтверждён закреплённый путь baseline для точной формы L20-O-1045 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — Min: не подтверждён закреплённый путь baseline для точной формы L20-O-1045 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — Min: не подтверждён закреплённый путь baseline для точной формы L20-O-1045 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — Min: не подтверждён закреплённый путь baseline для точной формы L20-O-1045 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — Min: не подтверждён закреплённый путь baseline для точной формы L20-O-1045 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — Min: не подтверждён закреплённый путь baseline для точной формы L20-O-1045 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0190 — Min — L20-O-1046

`q.Select(x => x.NullableValue).Min(null)`

Overloads: L20-O-1046; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Для null, 2, 2, 5 экстремум 2; для пустого nullable-входа и только null результат null. Явный null comparer использует сравнение по умолчанию.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — Min: не подтверждён закреплённый путь baseline для точной формы L20-O-1046 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — Min: не подтверждён закреплённый путь baseline для точной формы L20-O-1046 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — Min: не подтверждён закреплённый путь baseline для точной формы L20-O-1046 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — Min: не подтверждён закреплённый путь baseline для точной формы L20-O-1046 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — Min: не подтверждён закреплённый путь baseline для точной формы L20-O-1046 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — Min: не подтверждён закреплённый путь baseline для точной формы L20-O-1046 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0191 — SingleOrDefault — L20-O-1051

`q.OrderBy(x => x.Id).Select(x => x.Id).SingleOrDefault(id => id > 0)`

Overloads: L20-O-1051; entries: native; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Найденное значение — единственный подходящий Id; при отсутствии значения — default(int). Два совпадения дают ошибку кардинальности.

- baseline_core: unresolved, not-run; evidence: —.
- native/sqlite (native-sqlite): unresolved, not-run — SingleOrDefault: не подтверждён закреплённый путь baseline для точной формы L20-O-1051 в данном профиле; ожидание не является runtime-свидетельством.
- native/postgres (native-postgres): unresolved, not-run — SingleOrDefault: не подтверждён закреплённый путь baseline для точной формы L20-O-1051 в данном профиле; ожидание не является runtime-свидетельством.
- native/sqlserver (native-sqlserver): unresolved, not-run — SingleOrDefault: не подтверждён закреплённый путь baseline для точной формы L20-O-1051 в данном профиле; ожидание не является runtime-свидетельством.
- native/mysql (native-mysql): unresolved, not-run — SingleOrDefault: не подтверждён закреплённый путь baseline для точной формы L20-O-1051 в данном профиле; ожидание не является runtime-свидетельством.
- native/mariadb (native-mariadb): unresolved, not-run — SingleOrDefault: не подтверждён закреплённый путь baseline для точной формы L20-O-1051 в данном профиле; ожидание не является runtime-свидетельством.
- native/clickhouse (native-clickhouse): unresolved, not-run — SingleOrDefault: не подтверждён закреплённый путь baseline для точной формы L20-O-1051 в данном профиле; ожидание не является runtime-свидетельством.

### L20-C-0192 — DateDiffDay — два non-null DateTime в скалярной проекции EF / SQL Server

`db.Intervals.Select(x => EF.Functions.DateDiffDay(x.Start, x.End))`

Overloads: L20-O-0548; entries: EF; scope: required; baseline: baseline-comparison.
Ожидаемый результат: Проекция возвращает один Int32 на строку: число пересечённых границ календарных дней со знаком, а не число истёкших 24-часовых периодов. Сравнивается мультимножество значений (дубликаты сохраняются, порядок не задан); пустой вход даёт пустой результат.

- baseline_ef: unresolved, not-run; evidence: —.
- EF/sqlite (ef-sqlite): not-applicable, not-run — Сценарий привязан к расширению Microsoft.EntityFrameworkCore.SqlServer; SQLite EF не является источником этой формы.
- EF/postgres (ef-postgres): not-applicable, not-run — Сценарий привязан к расширению Microsoft.EntityFrameworkCore.SqlServer; PostgreSQL EF не является источником этой формы.
- EF/sqlserver (ef-sqlserver): unresolved, not-run — Обязательное сравнение точной формы; результат baseline и ожидание NextORM ещё не подтверждены.
- EF/mysql (ef-mysql): not-applicable, not-run — Сценарий привязан к расширению Microsoft.EntityFrameworkCore.SqlServer; MySQL EF не является источником этой формы.
- EF/mariadb (ef-mariadb): not-applicable, not-run — MariaDB EF — отдельный условный профиль; даже при сертификации этот SQL Server-специфичный сценарий к нему не относится.
- EF/clickhouse (ef-clickhouse): not-applicable, not-run — EF-адаптер ClickHouse отсутствует; это не оценка native.

## Профили
- native-sqlite: native sqlite; версию deployed SQLite требуется измерить позднее; not-run.
- native-postgres: native postgres; 17-alpine (кандидат); not-run.
- native-sqlserver: native sqlserver; 2025-latest (кандидат); not-run.
- native-mysql: native mysql; 8.4 (кандидат); not-run.
- native-mariadb: native mariadb; 11.4 (кандидат); not-run.
- native-clickhouse: native clickhouse; 25.8-alpine (кандидат); not-run.
- ef-sqlite: EF sqlite; версию deployed SQLite требуется измерить позднее; not-run.
- ef-postgres: EF postgres; 17-alpine (кандидат); not-run.
- ef-sqlserver: EF sqlserver; 2025-latest (кандидат); not-run.
- ef-mysql: EF mysql; 8.4 (кандидат); not-run.
- ef-mariadb: conditional; требуется отдельная сертификация EF/MariaDB; 11.4 (кандидат); not-run.
- ef-clickhouse: неприменимо: нет EF-адаптера ClickHouse; 25.8-alpine (кандидат); not-run.

## Baseline evidence
- L20-E-0001 (native): unresolved, not-run; L20-S-0034 — Подготавливает тело лямбды в SelectContext; индекс ведётся отдельным CounterContext. Не подтверждена применимость к каждой форме и профилю.
- L20-E-0002 (native): unresolved, not-run; L20-S-0034 — Подготавливает тело лямбды в SelectContext; индекс ведётся отдельным CounterContext. Не подтверждена применимость к каждой форме и профилю.
- L20-E-0003 (native): unresolved, not-run; L20-S-0037 — Разворачивает предикат и строит WHERE; после DISTINCT/Take/Skip добавляет SubQueryContext. Не подтверждена применимость к каждой форме и профилю.
- L20-E-0004 (native): unresolved, not-run; L20-S-0037 — Разворачивает предикат и строит WHERE; после DISTINCT/Take/Skip добавляет SubQueryContext. Не подтверждена применимость к каждой форме и профилю.
- L20-E-0005 (native): unresolved, not-run; L20-S-0019 — Проверка принадлежности: конкретные null/профили проверяются отдельно. Не подтверждена применимость к каждой форме и профилю.
- L20-E-0006 (native): unresolved, not-run; L20-S-0019 — Проверка принадлежности: конкретные null/профили проверяются отдельно. Не подтверждена применимость к каждой форме и профилю.
- L20-E-0007 (EF): unresolved, not-run; L20-S-0023 — Закреплённый мост — исходная точка; требуется конкретное соответствие оператора и преобразования выражения. Не подтверждена применимость к каждой форме и профилю.
- L20-E-0008 (EF): unresolved, not-run; L20-S-0023 — Закреплённый мост — исходная точка; требуется конкретное соответствие оператора и преобразования выражения. Не подтверждена применимость к каждой форме и профилю.
- L20-E-0009 (EF): unresolved, not-run; L20-S-0023 — Закреплённый мост — исходная точка; требуется конкретное соответствие оператора и преобразования выражения. Не подтверждена применимость к каждой форме и профилю.
- L20-E-0010 (EF): unresolved, not-run; L20-S-0023 — Закреплённый мост — исходная точка; требуется конкретное соответствие оператора и преобразования выражения. Не подтверждена применимость к каждой форме и профилю.
- L20-E-0011 (EF): unresolved, not-run; L20-S-0023 — Закреплённый мост — исходная точка; требуется конкретное соответствие оператора и преобразования выражения. Не подтверждена применимость к каждой форме и профилю.
- L20-E-0012 (EF): unresolved, not-run; L20-S-0023 — Закреплённый мост — исходная точка; требуется конкретное соответствие оператора и преобразования выражения. Не подтверждена применимость к каждой форме и профилю.
- L20-E-0013 (EF): unresolved, not-run; L20-S-0023 — Закреплённый мост — исходная точка; требуется конкретное соответствие оператора и преобразования выражения. Не подтверждена применимость к каждой форме и профилю.
- L20-E-0014 (EF): unresolved, not-run; L20-S-0023 — Закреплённый мост — исходная точка; требуется конкретное соответствие оператора и преобразования выражения. Не подтверждена применимость к каждой форме и профилю.
- L20-E-0015 (EF): unresolved, not-run; L20-S-0023 — Закреплённый мост — исходная точка; требуется конкретное соответствие оператора и преобразования выражения. Не подтверждена применимость к каждой форме и профилю.
- L20-E-0016 (EF): unresolved, not-run; L20-S-0023 — Закреплённый мост — исходная точка; требуется конкретное соответствие оператора и преобразования выражения. Не подтверждена применимость к каждой форме и профилю.

## Исходные JSON

SHA-256 исходных байтов:
- `00-overloads.json`: `fca5d386e82b39ccf57e48a4fb72787349558fadd1fdced38cc70f1677285c46`
- `00-cases.json`: `fbdddf5cca701a86a88a7f02e22fae4e9d664c9c3e665fb9c20d1365c95b29da`
- `00-provider-expectations.json`: `c2290046da3371bb4788a56e831a4799cc5707e0de609e86c7f2995dd0dc2620`
- `00-sources.lock.json`: `924dd1fc63b2221a0548d747ca4bf3456dc0964a8c650e6ebb31aad1d11d5d48`
