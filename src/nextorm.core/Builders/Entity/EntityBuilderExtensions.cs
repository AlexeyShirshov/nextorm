using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace NextORM.Core;

/// <summary>
/// Extension methods for <see cref="EntityBuilder{TEntity}"/> that bind raw sources to mapped entity
/// types and execute query terminals.
/// </summary>
public static class EntityBuilderExtensions
{
    /// <summary>
    /// Binds a direct raw source (<see cref="DataContextExtensions.FromSql"/> or
    /// <see cref="DataContextExtensions.From(IDataContext, string)"/>) to
    /// <typeparamref name="TEntity"/> so its global query filters can be applied. A configured mapping
    /// takes precedence over the auto mapping.
    /// <para>
    /// Declare the output columns exposed by the raw SQL. Binding does not add or rename columns and
    /// does not guarantee that every filter runs, so it is not a security boundary.
    /// </para>
    /// <para>
    /// Only direct named/raw sources qualify. Composition written before the call over the untyped
    /// source — predicates (<c>Where</c>/<c>PreWhere</c>), <c>OrderBy</c>, grouping/<c>Having</c>,
    /// <c>LimitBy</c>/<c>DistinctOn</c>, paging, filter scope and source modifiers — is carried onto
    /// the bound builder (its lambdas are re-rooted from <see cref="TableAlias"/> onto
    /// <typeparamref name="TEntity"/>). Joins, projections, eager loads, query components, array joins
    /// and named windows change the source shape and still reject the call. The receiver is not mutated.
    /// </para>
    /// <para>
    /// Binding is self-sufficient: it registers <typeparamref name="TEntity"/>'s mapping on the context
    /// through the same path as <c>From&lt;TEntity&gt;()</c>, so typed member projections and entity
    /// materialization work with no prior <c>From&lt;TEntity&gt;</c>. Registration is process-wide, as
    /// it is for <c>From&lt;TEntity&gt;()</c>; a repeated bind is a no-op. Register a custom mapping with
    /// <c>From&lt;TEntity&gt;(cfg)</c> before binding when needed.
    /// </para>
    /// <para>
    /// A filter whose declared columns are all present is injected; a filter with missing columns is
    /// skipped rather than failing the query. With an empty declared-column list, a filter with a proven
    /// zero-column dependency is applied; column-dependent or undetermined filters are skipped. Each
    /// skipped filter emits one <c>RawSourceFilterSkipped</c> warning on the
    /// <c>NextORM.QueryFilters</c> category while a plan is prepared on a cache miss. The reason is
    /// <c>MissingColumns</c> or <c>UndeterminedColumns</c>; missing names are physical mapped columns.
    /// Cache hits do not re-emit the warning, and its message contains no SQL text, table names,
    /// parameter names, or captured values.
    /// </para>
    /// </summary>
    /// <typeparam name="TEntity">The mapped entity type whose metadata and filters are used.</typeparam>
    /// <param name="source">
    /// The direct raw/named source builder created by <c>FromSql</c> or <c>From(string)</c>. Predicates,
    /// sorting, grouping, paging, filter scope and source modifiers written before the call are carried
    /// onto the bound builder; joins, projections, eager loads, query components, array joins and named
    /// windows reject the call. A CTE declaration (<c>Ctes</c>) or a derived-table sub-query hint
    /// (<c>SubQueryHint</c>) is source metadata, not composition, and does not disqualify the binding.
    /// </param>
    /// <param name="availableColumns">The output columns the raw source exposes; names are compared case-insensitively.</param>
    /// <returns>A new typed builder over the same raw source, carrying the binding and any carried composition.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="availableColumns"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="availableColumns"/> contains a <see langword="null"/> or blank entry.</exception>
    /// <exception cref="NotSupportedException">The receiver is not a direct raw/named source, or <typeparamref name="TEntity"/> is exactly <see cref="TableAlias"/> (a mapped subclass of <see cref="TableAlias"/> is accepted).</exception>
    /// <exception cref="InvalidOperationException">The source has been composed with a join, projection, eager load, query component, array join or named window.</exception>
    public static EntityBuilder<TEntity> BindEntity<TEntity>(this EntityBuilder<TableAlias> source, IReadOnlyCollection<string> availableColumns)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(availableColumns);

        var binding = new FromExpression.EntityBinding(typeof(TEntity), NormalizeColumns(availableColumns));

        // Register the mapping eagerly so binding is never a silent no-op and is self-sufficient: it
        // goes through the very same generic registration path as From<TEntity>(), so typed member
        // projections and entity materialization work with no prior From<TEntity>(). A mapping already
        // present in the configured cache (a user's From<TEntity>(cfg)) is left untouched, and a broken
        // mapping fails here instead of producing a query whose filters were silently dropped. The
        // registration is process-wide, exactly like From<TEntity>(); a repeated bind is a no-op. The
        // metadata is not frozen into the binding; the filter resolver re-resolves it per preparation,
        // so DataContextCache.Clear() is honored. TableAlias is rejected later with NotSupportedException
        // and has no mapping to register.
        if (typeof(TEntity) != typeof(TableAlias) && !IsRegisteredInMetadata(typeof(TEntity)))
            _ = DataContextExtensions.ResolveMetadata<TEntity>(source.DataProvider, null);

        return source.BindEntitySource<TEntity>(binding);
    }

    /// <summary>
    /// Whether <paramref name="entityType"/> already has a usable entry in the process-wide configured
    /// metadata cache. An entry without a table name is not a registration (the registration path
    /// rebuilds it), matching the lookup in <see cref="DataContextExtensions.ResolveMetadata{TEntity}"/>.
    /// </summary>
    private static bool IsRegisteredInMetadata(Type entityType)
        => DataContextCache.Metadata.TryGetValue(entityType, out var metadata)
            && !string.IsNullOrEmpty(metadata.TableName);

    /// <summary>Copies, deduplicates and case-insensitively sorts the declared output columns.</summary>
    /// <param name="availableColumns">The caller-declared columns.</param>
    /// <returns>An owned, normalized column list.</returns>
    /// <exception cref="ArgumentException">An entry is <see langword="null"/> or blank.</exception>
    private static string[] NormalizeColumns(IReadOnlyCollection<string> availableColumns)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var column in availableColumns)
        {
            if (string.IsNullOrWhiteSpace(column))
                throw new ArgumentException("Available columns must be non-null and non-blank.", nameof(availableColumns));
            set.Add(column);
        }

        var result = new string[set.Count];
        set.CopyTo(result);
        Array.Sort(result, StringComparer.OrdinalIgnoreCase);
        return result;
    }

    /// <summary>Returns this builder's command combined with <paramref name="other"/>'s rows through <c>UNION</c> (duplicates removed).</summary>
    /// <typeparam name="T">The entity type (or <see cref="TableAlias"/> for an untyped source) this builder projects.</typeparam>
    /// <param name="source">The left operand builder; must not be <see langword="null"/>.</param>
    /// <param name="other">The right operand builder; must not be <see langword="null"/>.</param>
    /// <returns>A builder over the set-operation command, readable like any other builder over <typeparamref name="T"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="other"/> is <see langword="null"/>.</exception>
    public static EntityBuilder<T> Union<T>(this EntityBuilder<T> source, EntityBuilder<T> other)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(other);
        return source.DataProvider.From(ToOperandCommand(source).Union(ToOperandCommand(other)));
    }

    /// <summary>Returns this builder's command combined with <paramref name="other"/>'s rows through <c>UNION ALL</c> (duplicates preserved).</summary>
    /// <typeparam name="T">The entity type (or <see cref="TableAlias"/> for an untyped source) this builder projects.</typeparam>
    /// <param name="source">The left operand builder; must not be <see langword="null"/>.</param>
    /// <param name="other">The right operand builder; must not be <see langword="null"/>.</param>
    /// <returns>A builder over the set-operation command, readable like any other builder over <typeparamref name="T"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="other"/> is <see langword="null"/>.</exception>
    public static EntityBuilder<T> UnionAll<T>(this EntityBuilder<T> source, EntityBuilder<T> other)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(other);
        return source.DataProvider.From(ToOperandCommand(source).UnionAll(ToOperandCommand(other)));
    }

    /// <summary>Returns this builder's command combined with <paramref name="other"/>'s rows through <c>INTERSECT</c> (distinct rows present in both operands).</summary>
    /// <typeparam name="T">The entity type (or <see cref="TableAlias"/> for an untyped source) this builder projects.</typeparam>
    /// <param name="source">The left operand builder; must not be <see langword="null"/>.</param>
    /// <param name="other">The right operand builder; must not be <see langword="null"/>.</param>
    /// <returns>A builder over the set-operation command, readable like any other builder over <typeparamref name="T"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="other"/> is <see langword="null"/>.</exception>
    public static EntityBuilder<T> Intersect<T>(this EntityBuilder<T> source, EntityBuilder<T> other)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(other);
        return source.DataProvider.From(ToOperandCommand(source).Intersect(ToOperandCommand(other)));
    }

    /// <summary>Returns this builder's command combined with <paramref name="other"/>'s rows through <c>INTERSECT ALL</c> (duplicates preserved).</summary>
    /// <typeparam name="T">The entity type (or <see cref="TableAlias"/> for an untyped source) this builder projects.</typeparam>
    /// <param name="source">The left operand builder; must not be <see langword="null"/>.</param>
    /// <param name="other">The right operand builder; must not be <see langword="null"/>.</param>
    /// <returns>A builder over the set-operation command, readable like any other builder over <typeparamref name="T"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="other"/> is <see langword="null"/>.</exception>
    public static EntityBuilder<T> IntersectAll<T>(this EntityBuilder<T> source, EntityBuilder<T> other)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(other);
        return source.DataProvider.From(ToOperandCommand(source).IntersectAll(ToOperandCommand(other)));
    }

    /// <summary>Returns this builder's command combined with <paramref name="other"/>'s rows through <c>EXCEPT</c> (distinct rows of this builder not present in the other).</summary>
    /// <typeparam name="T">The entity type (or <see cref="TableAlias"/> for an untyped source) this builder projects.</typeparam>
    /// <param name="source">The left operand builder; must not be <see langword="null"/>.</param>
    /// <param name="other">The right operand builder; must not be <see langword="null"/>.</param>
    /// <returns>A builder over the set-operation command, readable like any other builder over <typeparamref name="T"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="other"/> is <see langword="null"/>.</exception>
    public static EntityBuilder<T> Except<T>(this EntityBuilder<T> source, EntityBuilder<T> other)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(other);
        return source.DataProvider.From(ToOperandCommand(source).Except(ToOperandCommand(other)));
    }

    /// <summary>Returns this builder's command combined with <paramref name="other"/>'s rows through <c>EXCEPT ALL</c> (duplicates preserved).</summary>
    /// <typeparam name="T">The entity type (or <see cref="TableAlias"/> for an untyped source) this builder projects.</typeparam>
    /// <param name="source">The left operand builder; must not be <see langword="null"/>.</param>
    /// <param name="other">The right operand builder; must not be <see langword="null"/>.</param>
    /// <returns>A builder over the set-operation command, readable like any other builder over <typeparamref name="T"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="other"/> is <see langword="null"/>.</exception>
    public static EntityBuilder<T> ExceptAll<T>(this EntityBuilder<T> source, EntityBuilder<T> other)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(other);
        return source.DataProvider.From(ToOperandCommand(source).ExceptAll(ToOperandCommand(other)));
    }

    /// <summary>Returns this builder's command combined with <paramref name="other"/>'s rows through a keyed union: deduplicated by <paramref name="keySelector"/>, first occurrence wins (left side first).</summary>
    /// <typeparam name="T">The entity type (or <see cref="TableAlias"/> for an untyped source) this builder projects.</typeparam>
    /// <typeparam name="TKey">The key type computed by <paramref name="keySelector"/>.</typeparam>
    /// <param name="source">The left operand builder; must not be <see langword="null"/>.</param>
    /// <param name="other">The right operand builder; must not be <see langword="null"/>.</param>
    /// <param name="keySelector">The key selector applied to elements of both sides; must not be <see langword="null"/>.</param>
    /// <returns>A builder over the keyed union command, readable like any other builder over <typeparamref name="T"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/>, <paramref name="other"/> or <paramref name="keySelector"/> is <see langword="null"/>.</exception>
    public static EntityBuilder<T> UnionBy<T, TKey>(this EntityBuilder<T> source, EntityBuilder<T> other, Expression<Func<T, TKey>> keySelector)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(other);
        ArgumentNullException.ThrowIfNull(keySelector);
        return source.DataProvider.From(ToOperandCommand(source).UnionBy(ToOperandCommand(other), keySelector));
    }

    /// <summary>Returns this builder's command combined with <paramref name="other"/> through a keyed union: deduplicated by <paramref name="keySelector"/>, first occurrence wins (left side first).</summary>
    /// <typeparam name="T">The entity type (or <see cref="TableAlias"/> for an untyped source) this builder projects.</typeparam>
    /// <typeparam name="TKey">The key type computed by <paramref name="keySelector"/>.</typeparam>
    /// <param name="source">The left operand builder; must not be <see langword="null"/>.</param>
    /// <param name="other">The right operand command; must not be <see langword="null"/>.</param>
    /// <param name="keySelector">The key selector applied to elements of both sides; must not be <see langword="null"/>.</param>
    /// <returns>A builder over the keyed union command, readable like any other builder over <typeparamref name="T"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/>, <paramref name="other"/> or <paramref name="keySelector"/> is <see langword="null"/>.</exception>
    public static EntityBuilder<T> UnionBy<T, TKey>(this EntityBuilder<T> source, QueryCommand<T> other, Expression<Func<T, TKey>> keySelector)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(other);
        ArgumentNullException.ThrowIfNull(keySelector);
        return source.DataProvider.From(ToOperandCommand(source).UnionBy(ToOperandCommand(other), keySelector));
    }

    /// <summary>Returns this builder's command combined with <paramref name="other"/>'s keys through a keyed intersect: first-occurrence rows of this builder whose key (<paramref name="keySelector"/>) appears in <paramref name="other"/>.</summary>
    /// <typeparam name="T">The entity type (or <see cref="TableAlias"/> for an untyped source) this builder projects.</typeparam>
    /// <typeparam name="TKey">The key type computed by <paramref name="keySelector"/>.</typeparam>
    /// <param name="source">The left operand builder; must not be <see langword="null"/>.</param>
    /// <param name="other">The right operand builder, keyed by the same selector; must not be <see langword="null"/>.</param>
    /// <param name="keySelector">The key selector applied to elements of both sides; must not be <see langword="null"/>.</param>
    /// <returns>A builder over the keyed intersect command, readable like any other builder over <typeparamref name="T"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/>, <paramref name="other"/> or <paramref name="keySelector"/> is <see langword="null"/>.</exception>
    public static EntityBuilder<T> IntersectBy<T, TKey>(this EntityBuilder<T> source, EntityBuilder<T> other, Expression<Func<T, TKey>> keySelector)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(other);
        ArgumentNullException.ThrowIfNull(keySelector);
        return source.DataProvider.From(ToOperandCommand(source).IntersectBy(other.Select(keySelector), keySelector));
    }

    /// <summary>Returns this builder's command combined with the keys of <paramref name="otherKeys"/> through a keyed intersect: first-occurrence rows of this builder whose key (<paramref name="keySelector"/>) appears among the keys.</summary>
    /// <typeparam name="T">The entity type (or <see cref="TableAlias"/> for an untyped source) this builder projects.</typeparam>
    /// <typeparam name="TKey">The key type computed by <paramref name="keySelector"/> and projected by <paramref name="otherKeys"/>.</typeparam>
    /// <param name="source">The left operand builder; must not be <see langword="null"/>.</param>
    /// <param name="otherKeys">A command projecting the keys to intersect with; must not be <see langword="null"/>.</param>
    /// <param name="keySelector">The key selector applied to this builder's elements; must not be <see langword="null"/>.</param>
    /// <returns>A builder over the keyed intersect command, readable like any other builder over <typeparamref name="T"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/>, <paramref name="otherKeys"/> or <paramref name="keySelector"/> is <see langword="null"/>.</exception>
    public static EntityBuilder<T> IntersectBy<T, TKey>(this EntityBuilder<T> source, QueryCommand<TKey> otherKeys, Expression<Func<T, TKey>> keySelector)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(otherKeys);
        ArgumentNullException.ThrowIfNull(keySelector);
        return source.DataProvider.From(ToOperandCommand(source).IntersectBy(otherKeys, keySelector));
    }

    /// <summary>Returns this builder's command combined with <paramref name="other"/>'s keys through a keyed except: first-occurrence rows of this builder whose key (<paramref name="keySelector"/>) does not appear in <paramref name="other"/>.</summary>
    /// <typeparam name="T">The entity type (or <see cref="TableAlias"/> for an untyped source) this builder projects.</typeparam>
    /// <typeparam name="TKey">The key type computed by <paramref name="keySelector"/>.</typeparam>
    /// <param name="source">The left operand builder; must not be <see langword="null"/>.</param>
    /// <param name="other">The right operand builder, keyed by the same selector; must not be <see langword="null"/>.</param>
    /// <param name="keySelector">The key selector applied to elements of both sides; must not be <see langword="null"/>.</param>
    /// <returns>A builder over the keyed except command, readable like any other builder over <typeparamref name="T"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/>, <paramref name="other"/> or <paramref name="keySelector"/> is <see langword="null"/>.</exception>
    public static EntityBuilder<T> ExceptBy<T, TKey>(this EntityBuilder<T> source, EntityBuilder<T> other, Expression<Func<T, TKey>> keySelector)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(other);
        ArgumentNullException.ThrowIfNull(keySelector);
        return source.DataProvider.From(ToOperandCommand(source).ExceptBy(other.Select(keySelector), keySelector));
    }

    /// <summary>Returns this builder's command combined with the keys of <paramref name="otherKeys"/> through a keyed except: first-occurrence rows of this builder whose key (<paramref name="keySelector"/>) does not appear among the keys.</summary>
    /// <typeparam name="T">The entity type (or <see cref="TableAlias"/> for an untyped source) this builder projects.</typeparam>
    /// <typeparam name="TKey">The key type computed by <paramref name="keySelector"/> and projected by <paramref name="otherKeys"/>.</typeparam>
    /// <param name="source">The left operand builder; must not be <see langword="null"/>.</param>
    /// <param name="otherKeys">A command projecting the keys to exclude; must not be <see langword="null"/>.</param>
    /// <param name="keySelector">The key selector applied to this builder's elements; must not be <see langword="null"/>.</param>
    /// <returns>A builder over the keyed except command, readable like any other builder over <typeparamref name="T"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/>, <paramref name="otherKeys"/> or <paramref name="keySelector"/> is <see langword="null"/>.</exception>
    public static EntityBuilder<T> ExceptBy<T, TKey>(this EntityBuilder<T> source, QueryCommand<TKey> otherKeys, Expression<Func<T, TKey>> keySelector)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(otherKeys);
        ArgumentNullException.ThrowIfNull(keySelector);
        return source.DataProvider.From(ToOperandCommand(source).ExceptBy(otherKeys, keySelector));
    }

    /// <summary>Returns this builder's command combined with <paramref name="other"/> through <c>UNION</c> (duplicates removed).</summary>
    /// <typeparam name="T">The entity type (or <see cref="TableAlias"/> for an untyped source) this builder projects.</typeparam>
    /// <typeparam name="TResult">The project type of the second operand.</typeparam>
    /// <param name="source">The left operand builder; must not be <see langword="null"/>.</param>
    /// <param name="other">The right operand command; must not be <see langword="null"/>.</param>
    /// <returns>A builder over the set-operation command, readable like any other builder over <typeparamref name="T"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="other"/> is <see langword="null"/>.</exception>
    public static EntityBuilder<T> Union<T, TResult>(this EntityBuilder<T> source, QueryCommand<TResult> other)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(other);
        return source.DataProvider.From(ToOperandCommand(source).Union(ToOperandCommand(other)));
    }

    /// <summary>Returns this builder's command combined with <paramref name="other"/> through <c>UNION ALL</c> (duplicates preserved).</summary>
    /// <typeparam name="T">The entity type (or <see cref="TableAlias"/> for an untyped source) this builder projects.</typeparam>
    /// <typeparam name="TResult">The project type of the second operand.</typeparam>
    /// <param name="source">The left operand builder; must not be <see langword="null"/>.</param>
    /// <param name="other">The right operand command; must not be <see langword="null"/>.</param>
    /// <returns>A builder over the set-operation command, readable like any other builder over <typeparamref name="T"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="other"/> is <see langword="null"/>.</exception>
    public static EntityBuilder<T> UnionAll<T, TResult>(this EntityBuilder<T> source, QueryCommand<TResult> other)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(other);
        return source.DataProvider.From(ToOperandCommand(source).UnionAll(ToOperandCommand(other)));
    }

    /// <summary>Returns this builder's command combined with <paramref name="other"/> through <c>INTERSECT</c> (distinct rows present in both operands).</summary>
    /// <typeparam name="T">The entity type (or <see cref="TableAlias"/> for an untyped source) this builder projects.</typeparam>
    /// <typeparam name="TResult">The project type of the second operand.</typeparam>
    /// <param name="source">The left operand builder; must not be <see langword="null"/>.</param>
    /// <param name="other">The right operand command; must not be <see langword="null"/>.</param>
    /// <returns>A builder over the set-operation command, readable like any other builder over <typeparamref name="T"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="other"/> is <see langword="null"/>.</exception>
    public static EntityBuilder<T> Intersect<T, TResult>(this EntityBuilder<T> source, QueryCommand<TResult> other)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(other);
        return source.DataProvider.From(ToOperandCommand(source).Intersect(ToOperandCommand(other)));
    }

    /// <summary>Returns this builder's command combined with <paramref name="other"/> through <c>INTERSECT ALL</c> (duplicates preserved).</summary>
    /// <typeparam name="T">The entity type (or <see cref="TableAlias"/> for an untyped source) this builder projects.</typeparam>
    /// <typeparam name="TResult">The project type of the second operand.</typeparam>
    /// <param name="source">The left operand builder; must not be <see langword="null"/>.</param>
    /// <param name="other">The right operand command; must not be <see langword="null"/>.</param>
    /// <returns>A builder over the set-operation command, readable like any other builder over <typeparamref name="T"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="other"/> is <see langword="null"/>.</exception>
    public static EntityBuilder<T> IntersectAll<T, TResult>(this EntityBuilder<T> source, QueryCommand<TResult> other)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(other);
        return source.DataProvider.From(ToOperandCommand(source).IntersectAll(ToOperandCommand(other)));
    }

    /// <summary>Returns this builder's command combined with <paramref name="other"/> through <c>EXCEPT</c> (distinct rows of this builder not present in the other).</summary>
    /// <typeparam name="T">The entity type (or <see cref="TableAlias"/> for an untyped source) this builder projects.</typeparam>
    /// <typeparam name="TResult">The project type of the second operand.</typeparam>
    /// <param name="source">The left operand builder; must not be <see langword="null"/>.</param>
    /// <param name="other">The right operand command; must not be <see langword="null"/>.</param>
    /// <returns>A builder over the set-operation command, readable like any other builder over <typeparamref name="T"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="other"/> is <see langword="null"/>.</exception>
    public static EntityBuilder<T> Except<T, TResult>(this EntityBuilder<T> source, QueryCommand<TResult> other)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(other);
        return source.DataProvider.From(ToOperandCommand(source).Except(ToOperandCommand(other)));
    }

    /// <summary>Returns this builder's command combined with <paramref name="other"/> through <c>EXCEPT ALL</c> (duplicates preserved).</summary>
    /// <typeparam name="T">The entity type (or <see cref="TableAlias"/> for an untyped source) this builder projects.</typeparam>
    /// <typeparam name="TResult">The project type of the second operand.</typeparam>
    /// <param name="source">The left operand builder; must not be <see langword="null"/>.</param>
    /// <param name="other">The right operand command; must not be <see langword="null"/>.</param>
    /// <returns>A builder over the set-operation command, readable like any other builder over <typeparamref name="T"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="other"/> is <see langword="null"/>.</exception>
    public static EntityBuilder<T> ExceptAll<T, TResult>(this EntityBuilder<T> source, QueryCommand<TResult> other)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(other);
        return source.DataProvider.From(ToOperandCommand(source).ExceptAll(ToOperandCommand(other)));
    }

    /// <summary>
    /// The operand command for the builder set operations above. A whole-row untyped
    /// (<see cref="TableAlias"/>) builder has no mapped columns or projection to prepare, so its
    /// command is marked <c>IgnoreColumns</c>: preparation then accepts it and the branch renders
    /// the wildcard (<c>select *</c>), which is the only shape an untyped whole-row source has (#494).
    /// </summary>
    private static QueryCommand<T> ToOperandCommand<T>(EntityBuilder<T> builder)
    {
        var command = builder.ToParentCommand();
        if (typeof(T) == typeof(TableAlias))
            command.IgnoreColumns = true;

        return command;
    }

    /// <summary>The operand command for the builder set operations above; see the builder overload.</summary>
    private static QueryCommand<TResult> ToOperandCommand<TResult>(QueryCommand<TResult> command)
    {
        if (typeof(TResult) != typeof(TableAlias))
            return command;

        var clone = (QueryCommand<TResult>)command.Clone();
        clone.IgnoreColumns = true;
        return clone;
    }

    /// <summary>Writes the builder's <c>Select</c> result as CSV to <paramref name="destination"/>.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="destination">The stream that receives the UTF-8 CSV; it stays open.</param>
    /// <param name="options">The CSV dialect options, or <c>null</c> for the defaults.</param>
    /// <param name="cancellationToken">A token that cancels the write.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    public static void WriteCsv<TEntity>(this EntityBuilder<TEntity> builder, Stream destination, CsvStreamOptions? options = null, CancellationToken cancellationToken = default, params ReadOnlySpan<object?> @params)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.ToParentCommand().WriteCsv(destination, options, cancellationToken, @params);
    }

    /// <summary>Asynchronously writes the builder's <c>Select</c> result as CSV to <paramref name="destination"/>.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="destination">The stream that receives the UTF-8 CSV; it stays open.</param>
    /// <param name="options">The CSV dialect options, or <c>null</c> for the defaults.</param>
    /// <param name="cancellationToken">A token that cancels the write.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task that completes when the CSV has been written.</returns>
    public static Task WriteCsvAsync<TEntity>(this EntityBuilder<TEntity> builder, Stream destination, CsvStreamOptions? options = null, CancellationToken cancellationToken = default, params object?[] @params)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder.ToParentCommand().WriteCsvAsync(destination, options, cancellationToken, @params);
    }

    /// <summary>
    /// Streams the matching entities as an asynchronous sequence without buffering the whole result set.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>An asynchronous sequence over the matching entities.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static IAsyncEnumerable<TEntity> ToAsyncEnumerable<TEntity>(this EntityBuilder<TEntity> builder, params object[] @params) => builder.ToAsyncEnumerable(CancellationToken.None, @params);
    /// <summary>
    /// Streams the matching entities as an asynchronous sequence without buffering the whole result set.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="cancellationToken">A token used to cancel the operation.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>An asynchronous sequence over the matching entities.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static IAsyncEnumerable<TEntity> ToAsyncEnumerable<TEntity>(this EntityBuilder<TEntity> builder, CancellationToken cancellationToken, params object[] @params) => builder.ToParentCommand().ToAsyncEnumerable(cancellationToken, @params);
    /// <summary>
    /// Executes the query and returns the matching entities as a synchronous sequence.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A sequence over the matching entities.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static IEnumerable<TEntity> ToEnumerable<TEntity>(this EntityBuilder<TEntity> builder, params object[] @params) => builder.ToParentCommand().ToEnumerable(@params);

    /// <summary>
    /// Writes the query's projected rows directly to <paramref name="destination"/> as a JSON array,
    /// without materializing a <typeparamref name="TEntity"/> per row. The destination is owned by the
    /// caller and is never closed. Supported on database providers only.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="destination">
    /// The caller-owned output stream; it remains open. On a read, serialization, output, or cancellation
    /// error, the operation stops and propagates the original exception. Bytes already written remain;
    /// the writer does not roll back, append a recovery tail, or call <c>Stream.Flush</c>.
    /// </param>
    /// <exception cref="NotSupportedException">The query runs on the in-memory provider.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void WriteJson<TEntity>(this EntityBuilder<TEntity> builder, Stream destination)
        => builder.ToParentCommand().WriteJson(destination);

    /// <summary>
    /// Writes the query's projected rows directly to <paramref name="destination"/> as JSON using
    /// <paramref name="options"/>, without materializing a <typeparamref name="TEntity"/> per row. The
    /// destination is owned by the caller and is never closed. Supported on database providers only.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="destination">
    /// The caller-owned output stream; it remains open. On a read, serialization, output, or cancellation
    /// error, the operation stops and propagates the original exception. Bytes already written remain;
    /// the writer does not roll back, append a recovery tail, or call <c>Stream.Flush</c>.
    /// </param>
    /// <param name="options">The JSON container and shaping options.</param>
    /// <exception cref="NotSupportedException">The query runs on the in-memory provider, the projection shape is not supported, or the option combination is invalid.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void WriteJson<TEntity>(this EntityBuilder<TEntity> builder, Stream destination, JsonStreamOptions options)
        => builder.ToParentCommand().WriteJson(destination, options);

    /// <summary>
    /// Asynchronously writes the query's projected rows directly to <paramref name="destination"/> as a
    /// JSON array, without materializing a <typeparamref name="TEntity"/> per row. The destination is
    /// owned by the caller and is never closed. Supported on database providers only.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="destination">
    /// The caller-owned output stream; it remains open. On a read, serialization, output, or cancellation
    /// error, the operation stops and propagates the original exception. Bytes already written remain;
    /// the writer does not roll back, append a recovery tail, or call <c>Stream.Flush</c>.
    /// </param>
    /// <param name="cancellationToken">A token observed while reading rows and writing to the stream.</param>
    /// <returns>A task that completes when the whole document has been written.</returns>
    /// <exception cref="NotSupportedException">The query runs on the in-memory provider.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task WriteJsonAsync<TEntity>(this EntityBuilder<TEntity> builder, Stream destination, CancellationToken cancellationToken = default)
        => builder.ToParentCommand().WriteJsonAsync(destination, cancellationToken);

    /// <summary>
    /// Asynchronously writes the query's projected rows directly to <paramref name="destination"/> as
    /// JSON using <paramref name="options"/>, without materializing a <typeparamref name="TEntity"/> per
    /// row. The destination is owned by the caller and is never closed. Supported on database providers only.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="destination">
    /// The caller-owned output stream; it remains open. On a read, serialization, output, or cancellation
    /// error, the operation stops and propagates the original exception. Bytes already written remain;
    /// the writer does not roll back, append a recovery tail, or call <c>Stream.Flush</c>.
    /// </param>
    /// <param name="options">The JSON container and shaping options.</param>
    /// <param name="cancellationToken">A token observed while reading rows and writing to the stream.</param>
    /// <returns>A task that completes when the whole document has been written.</returns>
    /// <exception cref="NotSupportedException">The query runs on the in-memory provider, the projection shape is not supported, or the option combination is invalid.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task WriteJsonAsync<TEntity>(this EntityBuilder<TEntity> builder, Stream destination, JsonStreamOptions options, CancellationToken cancellationToken = default)
        => builder.ToParentCommand().WriteJsonAsync(destination, options, cancellationToken);

    /// <summary>
    /// Writes the query's projected rows directly to <paramref name="stream"/> as JSON using
    /// <paramref name="options"/> and binding the positional SQL parameter values in
    /// <paramref name="params"/>, without materializing a <typeparamref name="TEntity"/> per row. The
    /// destination is owned by the caller and is never closed. Supported on database providers only.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="stream">
    /// The caller-owned output stream; it remains open. On a read, serialization, output, or cancellation
    /// error, the operation stops and propagates the original exception. Bytes already written remain;
    /// the writer does not roll back, append a recovery tail, or call <c>Stream.Flush</c>.
    /// </param>
    /// <param name="options">The JSON container and shaping options.</param>
    /// <param name="cancellationToken">A token observed while preparing, reading rows and writing to the stream.</param>
    /// <param name="params">
    /// The positional SQL parameter values, in the order their placeholders appear. An empty set binds
    /// nothing; a <see langword="null"/> element binds <see cref="System.DBNull"/>.
    /// </param>
    /// <exception cref="NotSupportedException">The query runs on the in-memory provider, the projection shape is not supported, or the option combination is invalid.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/>, <paramref name="stream"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void WriteJson<TEntity>(this EntityBuilder<TEntity> builder, Stream stream, JsonStreamOptions options, CancellationToken cancellationToken, params ReadOnlySpan<object?> @params)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.ToParentCommand().WriteJson(stream, options, cancellationToken, @params);
    }

    /// <summary>
    /// Asynchronously writes the query's projected rows directly to <paramref name="stream"/> as JSON
    /// using <paramref name="options"/> and binding the positional SQL parameter values in
    /// <paramref name="params"/>, without materializing a <typeparamref name="TEntity"/> per row. The
    /// destination is owned by the caller and is never closed. Supported on database providers only.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="stream">
    /// The caller-owned output stream; it remains open. On a read, serialization, output, or cancellation
    /// error, the operation stops and propagates the original exception. Bytes already written remain;
    /// the writer does not roll back, append a recovery tail, or call <c>Stream.Flush</c>.
    /// </param>
    /// <param name="options">The JSON container and shaping options.</param>
    /// <param name="cancellationToken">A token observed while preparing, reading rows and writing to the stream.</param>
    /// <param name="params">
    /// The positional SQL parameter values, in the order their placeholders appear. An empty set binds
    /// nothing; a <see langword="null"/> element binds <see cref="System.DBNull"/>.
    /// </param>
    /// <returns>A task that completes when the whole document has been written.</returns>
    /// <exception cref="NotSupportedException">The query runs on the in-memory provider, the projection shape is not supported, or the option combination is invalid.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/>, <paramref name="stream"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task WriteJsonAsync<TEntity>(this EntityBuilder<TEntity> builder, Stream stream, JsonStreamOptions options, CancellationToken cancellationToken, params object?[] @params)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder.ToParentCommand().WriteJsonAsync(stream, options, cancellationToken, @params);
    }

    /// <summary>
    /// Determines whether the query matches at least one row.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <returns>true if the query matches at least one row; otherwise, false.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool Any<TEntity>(this EntityBuilder<TEntity> builder) => Any(builder, ReadOnlySpan<object?>.Empty);
    /// <summary>
    /// Determines whether the query matches at least one row.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>true if the query matches at least one row; otherwise, false.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool Any<TEntity>(this EntityBuilder<TEntity> builder, params ReadOnlySpan<object?> @params) => AnyCore(builder, @params);
    private static bool AnyCore<TEntity>(EntityBuilder<TEntity> builder, ReadOnlySpan<object?> @params)
    {
        // I7/M2 native route: a value-agnostic shape derived from the builder, the compiled holder the
        // miss published and the current closure values bound into it. Nothing is built, prepared or
        // re-rendered on a hit; an ineligible builder keeps the legacy path below.
        var preparedCommand = PrepareAnyInvocation(builder, @params, CancellationToken.None);
        return builder.DataProvider.ExecuteScalar<bool>(preparedCommand, @params, true);
    }
    /// <summary>
    /// Determines asynchronously whether the query matches at least one row.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is true if the query matches at least one row; otherwise, false.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<bool> AnyAsync<TEntity>(this EntityBuilder<TEntity> builder, params object[] @params) => AnyAsync(builder, CancellationToken.None, @params);
    /// <summary>
    /// Determines asynchronously whether the query matches at least one row.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="cancellationToken">A token used to cancel the operation.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is true if the query matches at least one row; otherwise, false.</returns>
    public static async Task<bool> AnyAsync<TEntity>(this EntityBuilder<TEntity> builder, CancellationToken cancellationToken, params object[] @params)
    {
        var preparedCommand = PrepareAnyInvocation(builder, @params, cancellationToken);
        return await builder.DataProvider.ExecuteScalar<bool>(preparedCommand, @params, true, cancellationToken).ConfigureAwait(false);
    }

    internal static IPreparedQueryCommand<bool> PrepareAnyInvocation<TEntity>(
        EntityBuilder<TEntity> builder, ReadOnlySpan<object?> args, CancellationToken token)
    {
        var provider = builder.DataProvider;
        if (provider is SourceDataContext source)
            return source.PrepareSource<bool>(builder.ToCommand(), streaming: false, token, exists: true);

        var context = provider as DataContext;
        using var activity = context is null ? null : QueryActivities.Source.StartActivity(QueryActivities.QueryPrepare);
        using var metrics = context?.BeginPreparationMetrics();
        if (NativeAnyRoute.TryPrepare(builder, args, metrics) is { } native)
            return native;

        if (builder.IsShardScoped)
            return PrepareScopedAny(builder, context, metrics);

        var cmd = builder.ToParentCommand();
        cmd.IgnoreColumns = true;
        var query = GetAnyCommand(provider, cmd);
        var prepared = context is null
            ? provider.GetPreparedQueryCommand(query, false, true, token)
            : context.PrepareTerminal(query, token, metrics);
        try
        {
            NativeAnyRoute.Publish(builder, query, prepared, metrics);
        }
        catch
        {
            metrics?.SuppressResult();
            throw;
        }
        return prepared;
    }

    /// <summary>
    /// Evaluates <c>EXISTS</c> for a shard-scoped builder on a command of its own, so the bucket's scope
    /// reaches both the rendered table names and the connection the statement runs on.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The builder carrying the bucket scope.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns><see langword="true"/> when the bucket has at least one matching row.</returns>
    private static bool ExecuteScopedAny<TEntity>(EntityBuilder<TEntity> builder, ReadOnlySpan<object?> @params)
    {
        var preparedCommand = PrepareScopedAny(builder);
        return builder.DataProvider.ExecuteScalar<bool>(preparedCommand, @params, true);
    }

    /// <summary>Asynchronous twin of <c>ExecuteScopedAny</c>.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The builder carrying the bucket scope.</param>
    /// <param name="cancellationToken">A token used to cancel the operation.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is whether the bucket has at least one matching row.</returns>
    private static Task<bool> ExecuteScopedAnyAsync<TEntity>(
        EntityBuilder<TEntity> builder, CancellationToken cancellationToken, object[] @params)
    {
        var preparedCommand = PrepareScopedAny(builder);
        return builder.DataProvider.ExecuteScalar<bool>(preparedCommand, @params, true, cancellationToken);
    }

    /// <summary>Builds and prepares a private <c>EXISTS</c> command carrying the builder's bucket scope.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The builder carrying the bucket scope.</param>
    /// <returns>The prepared command bound to the bucket's scope.</returns>
    /// <param name="context">The SQL context that owns the terminal, when available.</param>
    /// <param name="metrics">Observations owned by the current preparation invocation.</param>
    private static IPreparedQueryCommand<bool> PrepareScopedAny<TEntity>(EntityBuilder<TEntity> builder,
        DataContext? context = null, PreparationMetrics? metrics = null)
    {
        var queryCommand = AnyCommand(builder);
        queryCommand.MappingVariant = builder.MappingVariant;
        // The EXISTS command is built from a query definition, so it has no source type of its own; record
        // the entity the scope belongs to so the planner can route the bucket to its topology's host.
        queryCommand.RouteEntityType = typeof(TEntity);
        return context is null
            ? builder.DataProvider.GetPreparedQueryCommand(queryCommand, false, true, CancellationToken.None)
            : context.PrepareTerminal(queryCommand, CancellationToken.None, metrics);
    }

    /// <summary>
    /// Builds the command that evaluates whether the query matches any rows.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <returns>The command that evaluates EXISTS for the query.</returns>
    public static QueryCommand<bool> AnyCommand<TEntity>(this EntityBuilder<TEntity> builder)
    {
        var cmd = builder.ToParentCommand();
        var queryCommand = builder.DataProvider.CreateCommand<bool>(new QueryDefinition
        {
            Exp = (TableAlias _) => SqlFunctions.Sql.exists(cmd),
            Logger = builder.Logger,
        });
        queryCommand.SingleRow = true;
        cmd.IgnoreColumns = true;
        return queryCommand;
    }
    /// <summary>
    /// Builds a command that requests at most one row, shared by First and FirstOrDefault.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <returns>A command that requests at most one row.</returns>
    public static QueryCommand<TEntity?> FirstOrFirstOrDefaultCommand<TEntity>(this EntityBuilder<TEntity> builder)
    {
        var cmd = builder.ToParentCommand();
        cmd.Paging.Limit = 1;
        cmd.SingleRow = true;
#pragma warning disable CS8619 // Nullability of reference types in value doesn't match target type.
        return cmd;
#pragma warning restore CS8619 // Nullability of reference types in value doesn't match target type.
    }
    /// <summary>
    /// Builds a command that requests at most one row, shared by First and FirstOrDefault.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <typeparam name="TResult">The type produced by the projection expression.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to project.</param>
    /// <returns>A command that requests at most one row.</returns>
    public static QueryCommand<TResult?> FirstOrFirstOrDefaultCommand<TEntity, TResult>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, TResult>> exp)
    {
        var cmd = builder.SelectParent(exp);
        cmd.Paging.Limit = 1;
        cmd.SingleRow = true;
#pragma warning disable CS8619 // Nullability of reference types in value doesn't match target type.
        return cmd;
#pragma warning restore CS8619 // Nullability of reference types in value doesn't match target type.
    }
    /// <summary>
    /// Builds a command that requests at most two rows, enough to tell Single from SingleOrDefault at execution time.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <typeparam name="TResult">The type produced by the projection expression.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to project.</param>
    /// <returns>A command that requests at most two rows.</returns>
    public static QueryCommand<TResult?> SingleOrSingleOrDefaultCommand<TEntity, TResult>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, TResult>> exp)
    {
        var cmd = builder.SelectParent(exp);
        cmd.Paging.Limit = 2;
#pragma warning disable CS8619 // Nullability of reference types in value doesn't match target type.
        return cmd;
#pragma warning restore CS8619 // Nullability of reference types in value doesn't match target type.
    }
    /// <summary>
    /// Builds a command that requests at most two rows, enough to tell Single from SingleOrDefault at execution time.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <returns>A command that requests at most two rows.</returns>
    public static QueryCommand<TEntity> SingleOrSingleOrDefaultCommand<TEntity>(this EntityBuilder<TEntity> builder)
    {
        var cmd = builder.ToParentCommand();
        cmd.Paging.Limit = 2;
        return cmd;
    }

    /// <summary>
    /// Executes the query and materializes the matching entities into a list, binding no query parameters.
    /// </summary>
    /// <remarks>
    /// The parameterless form is the expression-tree-usable terminal: the <c>params ReadOnlySpan&lt;object?&gt;</c>
    /// overload is a ref struct and an expanded <c>params</c> collection, so a query expression tree that ends in
    /// <c>ToList()</c> cannot reference it (<c>CS8640</c>/<c>CS9226</c>). Both overloads execute the identical
    /// query; a zero-argument call simply takes this one.
    /// </remarks>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <returns>A list containing the matching entities.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static List<TEntity> ToList<TEntity>(this EntityBuilder<TEntity> builder)
        => MaterializeList(builder, ReadOnlySpan<object?>.Empty);
    /// <summary>
    /// Executes the query and materializes the matching entities into a list. When the builder carries a
    /// <c>JoinInto</c> declaration or a single-query (<c>EagerLoadMode.SingleQuery</c>) eager load, one denormalized
    /// command is executed and its rows are stitched; otherwise the parent query is executed and any
    /// split <c>LoadWith</c> children are loaded afterwards.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A list containing the matching entities.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static List<TEntity> ToList<TEntity>(this EntityBuilder<TEntity> builder, params ReadOnlySpan<object?> @params)
        => MaterializeList(builder, @params);
    /// <summary>
    /// Executes the query asynchronously and materializes the matching entities into a list.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is a list containing the matching entities.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<List<TEntity>> ToListAsync<TEntity>(this EntityBuilder<TEntity> builder, params object[] @params) => ToListAsync(builder, CancellationToken.None, @params);
    /// <summary>
    /// Executes the query asynchronously and materializes the matching entities into a list.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="cancellationToken">A token used to cancel the operation.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is a list containing the matching entities.</returns>
    public static Task<List<TEntity>> ToListAsync<TEntity>(this EntityBuilder<TEntity> builder, CancellationToken cancellationToken, params object[] @params)
        => MaterializeListAsync(builder, cancellationToken, @params);
    /// <summary>
    /// Executes the query and materializes the matching entities into an array, binding no query parameters.
    /// </summary>
    /// <remarks>
    /// The parameterless form is the expression-tree-usable terminal: the <c>params ReadOnlySpan&lt;object?&gt;</c>
    /// overload is a ref struct and an expanded <c>params</c> collection, so a query expression tree that ends in
    /// <c>ToArray()</c> cannot reference it (<c>CS8640</c>/<c>CS9226</c>). Both overloads execute the identical
    /// query; a zero-argument call simply takes this one.
    /// </remarks>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <returns>An array containing the matching entities.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static TEntity[] ToArray<TEntity>(this EntityBuilder<TEntity> builder)
        => ToArray(builder, ReadOnlySpan<object?>.Empty);
    /// <summary>
    /// Executes the query and materializes the matching entities into an array, applying the same
    /// stitching as <see cref="ToList{TEntity}(EntityBuilder{TEntity}, ReadOnlySpan{object?})"/>.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>An array containing the matching entities.</returns>
    public static TEntity[] ToArray<TEntity>(this EntityBuilder<TEntity> builder, params ReadOnlySpan<object?> @params)
    {
        if (!UsesStitching(builder))
            return builder.ToParentCommand().ToArray(@params);

        return [.. MaterializeList(builder, @params)];
    }
    /// <summary>
    /// Executes the query asynchronously and materializes the matching entities into an array, applying the
    /// same stitching as <see cref="ToListAsync{TEntity}(EntityBuilder{TEntity}, CancellationToken, object[])"/>.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is an array containing the matching entities.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<TEntity[]> ToArrayAsync<TEntity>(this EntityBuilder<TEntity> builder, params object[] @params) => ToArrayAsync(builder, CancellationToken.None, @params);
    /// <summary>
    /// Executes the query asynchronously and materializes the matching entities into an array, applying the
    /// same stitching as <see cref="ToListAsync{TEntity}(EntityBuilder{TEntity}, CancellationToken, object[])"/>.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="cancellationToken">A token used to cancel the operation.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is an array containing the matching entities.</returns>
    public static async Task<TEntity[]> ToArrayAsync<TEntity>(this EntityBuilder<TEntity> builder, CancellationToken cancellationToken, params object[] @params)
    {
        if (!UsesStitching(builder))
            return await builder.ToParentCommand().ToArrayAsync(cancellationToken, @params).ConfigureAwait(false);

        return [.. await MaterializeListAsync(builder, cancellationToken, @params).ConfigureAwait(false)];
    }

    /// <summary>
    /// Whether the builder materializes through a stitched result: a <c>JoinInto</c> declaration, a
    /// single-query (<c>EagerLoadMode.SingleQuery</c>) eager-load set, or a split <c>LoadWith</c> set. The
    /// non-stitching terminals bypass this and evaluate the parent only.
    /// </summary>
    private static bool UsesStitching<TEntity>(EntityBuilder<TEntity> builder)
        => builder.JoinIntos is { Count: > 0 } || builder.LoadSpecs is { Count: > 0 };

    /// <summary>Whether the builder must run its <c>LoadWith</c> collections through the single-query path.</summary>
    private static bool UsesSingleQueryLoading<TEntity>(EntityBuilder<TEntity> builder)
        => builder.SingleQuery && builder.LoadSpecs is { Count: > 0 };

    /// <summary>
    /// Frontend normalization for the shared nested eager-load contract: turns the declarations on
    /// <paramref name="builder"/> into an <see cref="EagerLoadGraph"/> for <paramref name="context"/>,
    /// resolving the single graph-wide mode, carrying the root's global-query-filter scope, and validating
    /// the declared finite graph. A cyclic declaration or a nested declaration whose explicit mode conflicts
    /// with the graph-wide mode fails closed with <see cref="NotSupportedException"/> before any command is
    /// built. It builds no command and never touches <see cref="QueryCommand.Cache"/>.
    /// </summary>
    /// <typeparam name="TEntity">The root entity type.</typeparam>
    /// <param name="builder">The builder whose eager-load declarations are normalized.</param>
    /// <param name="context">The data context used to resolve child query builders.</param>
    /// <returns>The normalized nested eager-load graph.</returns>
    internal static EagerLoadGraph NormalizeEagerLoadGraph<TEntity>(this EntityBuilder<TEntity> builder, IDataContext context)
        => EagerLoadGraph.Build(builder, context);

    /// <summary>
    /// Marks a split parent command whose eager-load graph contains a child <c>Limit</c>/<c>Offset</c>/
    /// <c>Page</c>, and validates every paged child before any SQL runs. The marked command is rejected by
    /// preparation on the in-memory provider (no SQL window); on a SQL provider the paged child is
    /// validated here through <see cref="IEagerLoadSpec{TEntity}.ValidatePerParentPaging"/> so an
    /// unsupported shape or an unordered page fails closed before the parent statement executes or a plan
    /// is inserted, instead of emitting silently wrong rows. Building the child query here (through
    /// <see cref="IEagerLoadSpec{TEntity}.RequiresPerParentTopN"/>) is what makes the paging visible to
    /// preparation; the same child builder is reused by execution, so the child-query factory is invoked
    /// at most once per load. Non-stitching terminals bypass this and never build a child.
    /// </summary>
    /// <param name="builder">The split eager-load builder about to execute its parent query.</param>
    /// <param name="command">The parent command that preparation will validate.</param>
    private static void MarkPerParentTopN<TEntity>(EntityBuilder<TEntity> builder, QueryCommand command)
    {
        if (builder.LoadSpecs is not { Count: > 0 } specs)
            return;

        for (var i = 0; i < specs.Count; i++)
        {
            if (specs[i].RequiresPerParentTopN(builder.DataProvider))
            {
                // Fail closed here, at preparation, before the parent statement runs and before a plan is
                // inserted: the ranked child source cannot lower an unsupported child shape or an
                // unordered page, so it must be rejected rather than silently emit wrong rows.
                specs[i].ValidatePerParentPaging(builder.DataProvider);
                command.HasPerParentEagerTopN = true;
            }
        }
    }

    /// <summary>
    /// Materializes the builder for the list terminals: one stitched command for <c>JoinInto</c> /
    /// single-query <c>LoadWith</c>, otherwise the parent query followed by the split child loads.
    /// </summary>
    private static List<TEntity> MaterializeList<TEntity>(EntityBuilder<TEntity> builder, ReadOnlySpan<object?> @params)
    {
        if (builder.DataProvider is DataContext { HasEntityAccessPolicy: true } context &&
            builder.LoadSpecs is { Count: > 0 } && !UsesSingleQueryLoading(builder))
        {
            var requirements = new List<EntityAccessRequirements?>();
            var execution = PrepareEntityList(builder, context, requirements, CancellationToken.None);
            return execution.Read(context, context.PreflightAccess(requirements), @params);
        }

        if (UsesSingleQueryLoading(builder))
        {
            // Validate the whole declared graph once (deterministic cycle guard, one graph-wide mode, no
            // conflicting nested mode) before any nested join is built or recursed, so an invalid graph
            // fails closed instead of recursing without limit or being reinterpreted.
            _ = builder.NormalizeEagerLoadGraph(builder.DataProvider);
            var (specs, joins) = builder.BuildSingleQueryJoins();
            var rows = builder.CreatePairCommand(specs, joins).ToObjectList(@params);
            return JoinIntoStitcher.Stitch(builder, specs, rows, requireMappedParentKey: true);
        }

        if (builder.JoinIntos is { Count: > 0 })
        {
            var joined = JoinIntoStitcher.Execute(builder, @params);
            EntityBuilderEagerLoading.Execute(builder, joined);
            return joined;
        }

        var command = builder.ToParentCommand(allowPerParentTopN: true);
        MarkPerParentTopN(builder, command);
        var list = command.ToList(@params);
        EntityBuilderEagerLoading.Execute(builder, list);
        return list;
    }

    /// <summary>Asynchronous counterpart of <see cref="MaterializeList{TEntity}"/>.</summary>
    private static async Task<List<TEntity>> MaterializeListAsync<TEntity>(EntityBuilder<TEntity> builder, CancellationToken cancellationToken, object[] @params)
    {
        if (builder.DataProvider is DataContext { HasEntityAccessPolicy: true } context &&
            builder.LoadSpecs is { Count: > 0 } && !UsesSingleQueryLoading(builder))
        {
            var requirements = new List<EntityAccessRequirements?>();
            var execution = PrepareEntityList(builder, context, requirements, cancellationToken);
            return await execution.ReadAsync(context, context.PreflightAccess(requirements), @params, cancellationToken).ConfigureAwait(false);
        }

        if (UsesSingleQueryLoading(builder))
        {
            cancellationToken.ThrowIfCancellationRequested();
            // Same single-graph validation as the synchronous terminal (see MaterializeList).
            _ = builder.NormalizeEagerLoadGraph(builder.DataProvider);
            var (specs, joins) = builder.BuildSingleQueryJoins();
            var rows = await builder.CreatePairCommand(specs, joins).ToObjectListAsync(@params, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            return JoinIntoStitcher.Stitch(builder, specs, rows, requireMappedParentKey: true);
        }

        if (builder.JoinIntos is { Count: > 0 })
        {
            var joined = await JoinIntoStitcher.ExecuteAsync(builder, @params, cancellationToken).ConfigureAwait(false);
            await EntityBuilderEagerLoading.ExecuteAsync(builder, joined, cancellationToken).ConfigureAwait(false);
            return joined;
        }

        var command = builder.ToParentCommand(allowPerParentTopN: true);
        MarkPerParentTopN(builder, command);
        var list = await command.ToListAsync(cancellationToken, @params).ConfigureAwait(false);
        await EntityBuilderEagerLoading.ExecuteAsync(builder, list, cancellationToken).ConfigureAwait(false);
        return list;
    }

    internal static PreparedEntityList<TEntity> PrepareEntityList<TEntity>(EntityBuilder<TEntity> builder,
        DataContext context, List<EntityAccessRequirements?> requirements, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var singleQuery = UsesSingleQueryLoading(builder);
        if (singleQuery || builder.JoinIntos is { Count: > 0 })
        {
            QueryCommand command;
            IReadOnlyList<IJoinIntoSpec<TEntity>> specs;
            if (singleQuery)
            {
                _ = builder.NormalizeEagerLoadGraph(context);
                var (singleSpecs, joins) = builder.BuildSingleQueryJoins();
                specs = singleSpecs;
                command = builder.CreatePairCommand(specs, joins);
            }
            else
            {
                EntityBuilderEagerLoading.ValidateLoadWithForJoinInto(builder);
                specs = builder.JoinIntos!;
                command = builder.CreateJoinIntoPairCommand();
            }
            var plan = context.GetObjectPreparedQueryCommand(command, false, true, PreparedCommandCache.Connection, cancellationToken);
            requirements.Add(DataContext.DescribePreparedAccess(plan));
            if (!singleQuery)
                EntityBuilderEagerLoading.DescribeSplitChildren(context, builder, requirements, cancellationToken);
            return new(builder, null, plan, specs, singleQuery);
        }

        var parent = builder.ToParentCommand(allowPerParentTopN: true);
        MarkPerParentTopN(builder, parent);
        var parentPlan = context.PrepareTerminal(parent, cancellationToken, null);
        requirements.Add(DataContext.DescribePreparedAccess(parentPlan));
        EntityBuilderEagerLoading.DescribeSplitChildren(context, builder, requirements, cancellationToken);
        return new(builder, parentPlan, null, null, false);
    }

    internal readonly record struct PreparedEntityList<TEntity>(
        EntityBuilder<TEntity> Builder, IPreparedQueryCommand<TEntity>? Parent, IPreparedQueryCommand<object?>? Pairs,
        IReadOnlyList<IJoinIntoSpec<TEntity>>? Specs, bool SingleQuery)
    {
        internal List<TEntity> Read(DataContext context, EntityAccessRequirements.Grant grant, ReadOnlySpan<object?> args)
        {
            var rows = Pairs is { } pairs
                ? JoinIntoStitcher.Stitch(Builder, Specs!, context.ReadAuthorizedList(pairs, args, grant), SingleQuery)
                : context.ReadAuthorizedList(Parent!, args, grant);
            if (!SingleQuery)
                EntityBuilderEagerLoading.ExecuteLoadedChildren(Builder, rows, grant);
            return rows;
        }

        internal async Task<List<TEntity>> ReadAsync(DataContext context, EntityAccessRequirements.Grant grant, object[] args,
            CancellationToken cancellationToken)
        {
            var rows = Pairs is { } pairs
                ? JoinIntoStitcher.Stitch(Builder, Specs!,
                    await context.ReadAuthorizedListAsync(pairs, args, grant, cancellationToken).ConfigureAwait(false), SingleQuery)
                : await context.ReadAuthorizedListAsync(Parent!, args, grant, cancellationToken).ConfigureAwait(false);
            if (!SingleQuery)
                await EntityBuilderEagerLoading.ExecuteLoadedChildrenAsync(Builder, rows, cancellationToken, grant).ConfigureAwait(false);
            return rows;
        }
    }
    /// <summary>
    /// Executes the query and materializes the distinct matching entities into a hash set.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A hash set containing the distinct matching entities.</returns>
    public static HashSet<TEntity> ToHashSet<TEntity>(this EntityBuilder<TEntity> builder, params ReadOnlySpan<object?> @params) => builder.ToParentCommand().ToHashSet(@params);
    /// <summary>
    /// Executes the query and materializes the distinct matching entities into a hash set.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="comparer">The equality comparer to use, or <see langword="null"/> to use the default comparer.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A hash set containing the distinct matching entities.</returns>
    public static HashSet<TEntity> ToHashSet<TEntity>(this EntityBuilder<TEntity> builder, IEqualityComparer<TEntity>? comparer, params ReadOnlySpan<object?> @params) => builder.ToParentCommand().ToHashSet(comparer, @params);
    /// <summary>
    /// Executes the query asynchronously and materializes the distinct matching entities into a hash set.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is a hash set containing the distinct matching entities.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<HashSet<TEntity>> ToHashSetAsync<TEntity>(this EntityBuilder<TEntity> builder, params object[] @params) => ToHashSetAsync(builder, CancellationToken.None, @params);
    /// <summary>
    /// Executes the query asynchronously and materializes the distinct matching entities into a hash set.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="cancellationToken">A token used to cancel the operation.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is a hash set containing the distinct matching entities.</returns>
    public static Task<HashSet<TEntity>> ToHashSetAsync<TEntity>(this EntityBuilder<TEntity> builder, CancellationToken cancellationToken, params object[] @params)
        => builder.ToParentCommand().ToHashSetAsync(cancellationToken, @params);
    /// <summary>
    /// Executes the query asynchronously and materializes the distinct matching entities into a hash set.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="comparer">The equality comparer to use, or <see langword="null"/> to use the default comparer.</param>
    /// <param name="cancellationToken">A token used to cancel the operation.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is a hash set containing the distinct matching entities.</returns>
    public static Task<HashSet<TEntity>> ToHashSetAsync<TEntity>(this EntityBuilder<TEntity> builder, IEqualityComparer<TEntity>? comparer, CancellationToken cancellationToken, params object[] @params)
        => builder.ToParentCommand().ToHashSetAsync(comparer, cancellationToken, @params);
    /// <summary>
    /// Executes the query and materializes the matching entities into a dictionary keyed by the projected values.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <typeparam name="TKey">The type of the dictionary key.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="keySelector">A function that derives the dictionary key from an entity.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A dictionary of matching entities keyed by the selected keys.</returns>
    public static Dictionary<TKey, TEntity> ToDictionary<TEntity, TKey>(this EntityBuilder<TEntity> builder, Func<TEntity, TKey> keySelector, params ReadOnlySpan<object?> @params) where TKey : notnull
        => builder.ToParentCommand().ToDictionary(keySelector, @params);
    /// <summary>
    /// Executes the query and materializes the matching entities into a dictionary keyed by the projected values.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <typeparam name="TKey">The type of the dictionary key.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="keySelector">A function that derives the dictionary key from an entity.</param>
    /// <param name="comparer">The equality comparer to use, or <see langword="null"/> to use the default comparer.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A dictionary of matching entities keyed by the selected keys.</returns>
    public static Dictionary<TKey, TEntity> ToDictionary<TEntity, TKey>(this EntityBuilder<TEntity> builder, Func<TEntity, TKey> keySelector, IEqualityComparer<TKey>? comparer, params ReadOnlySpan<object?> @params) where TKey : notnull
        => builder.ToParentCommand().ToDictionary(keySelector, comparer, @params);
    /// <summary>
    /// Executes the query asynchronously and materializes the matching entities into a dictionary keyed by the projected values.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <typeparam name="TKey">The type of the dictionary key.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="keySelector">A function that derives the dictionary key from an entity.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is a dictionary of matching entities keyed by the selected keys.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<Dictionary<TKey, TEntity>> ToDictionaryAsync<TEntity, TKey>(this EntityBuilder<TEntity> builder, Func<TEntity, TKey> keySelector, params object[] @params) where TKey : notnull
        => ToDictionaryAsync(builder, keySelector, CancellationToken.None, @params);
    /// <summary>
    /// Executes the query asynchronously and materializes the matching entities into a dictionary keyed by the projected values.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <typeparam name="TKey">The type of the dictionary key.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="keySelector">A function that derives the dictionary key from an entity.</param>
    /// <param name="cancellationToken">A token used to cancel the operation.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is a dictionary of matching entities keyed by the selected keys.</returns>
    public static Task<Dictionary<TKey, TEntity>> ToDictionaryAsync<TEntity, TKey>(this EntityBuilder<TEntity> builder, Func<TEntity, TKey> keySelector, CancellationToken cancellationToken, params object[] @params) where TKey : notnull
        => builder.ToParentCommand().ToDictionaryAsync(keySelector, cancellationToken, @params);
    /// <summary>
    /// Executes the query asynchronously and materializes the matching entities into a dictionary keyed by the projected values.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <typeparam name="TKey">The type of the dictionary key.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="keySelector">A function that derives the dictionary key from an entity.</param>
    /// <param name="comparer">The equality comparer to use, or <see langword="null"/> to use the default comparer.</param>
    /// <param name="cancellationToken">A token used to cancel the operation.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is a dictionary of matching entities keyed by the selected keys.</returns>
    public static Task<Dictionary<TKey, TEntity>> ToDictionaryAsync<TEntity, TKey>(this EntityBuilder<TEntity> builder, Func<TEntity, TKey> keySelector, IEqualityComparer<TKey>? comparer, CancellationToken cancellationToken, params object[] @params) where TKey : notnull
        => builder.ToParentCommand().ToDictionaryAsync(keySelector, comparer, cancellationToken, @params);

    /// <summary>
    /// Returns the first matching entity and throws when the query is empty.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <returns>The first matching entity.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static TEntity First<TEntity>(this EntityBuilder<TEntity> builder) => First(builder, ReadOnlySpan<object?>.Empty);
    /// <summary>
    /// Returns the first matching entity and throws when the query is empty.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>The first matching entity.</returns>
    public static TEntity First<TEntity>(this EntityBuilder<TEntity> builder, params ReadOnlySpan<object?> @params)
        => builder.ToParentCommand().First(@params);
    /// <summary>
    /// Returns the first matching entity asynchronously and throws when the query is empty.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the first matching entity.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<TEntity> FirstAsync<TEntity>(this EntityBuilder<TEntity> builder, params object[] @params) => FirstAsync(builder, CancellationToken.None, @params);
    /// <summary>
    /// Returns the first matching entity asynchronously and throws when the query is empty.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="cancellationToken">A token used to cancel the operation.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the first matching entity.</returns>
    public static Task<TEntity> FirstAsync<TEntity>(this EntityBuilder<TEntity> builder, CancellationToken cancellationToken, params object[] @params)
        => builder.ToParentCommand().FirstAsync(cancellationToken, @params);
    /// <summary>
    /// Returns the first matching entity, or the default value when the query is empty.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <returns>The first matching entity, or the default value when the query is empty.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static TEntity? FirstOrDefault<TEntity>(this EntityBuilder<TEntity> builder) => FirstOrDefault(builder, ReadOnlySpan<object?>.Empty);
    /// <summary>
    /// Returns the first matching entity, or the default value when the query is empty.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>The first matching entity, or the default value when the query is empty.</returns>
    public static TEntity? FirstOrDefault<TEntity>(this EntityBuilder<TEntity> builder, params ReadOnlySpan<object?> @params)
        => builder.ToParentCommand().FirstOrDefault(@params);
    /// <summary>
    /// Returns the first matching entity asynchronously, or the default value when the query is empty.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the first matching entity, or the default value when the query is empty.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<TEntity?> FirstOrDefaultAsync<TEntity>(this EntityBuilder<TEntity> builder, params object[] @params) => FirstOrDefaultAsync(builder, CancellationToken.None, @params);
    /// <summary>
    /// Returns the first matching entity asynchronously, or the default value when the query is empty.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="cancellationToken">A token used to cancel the operation.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the first matching entity, or the default value when the query is empty.</returns>
    public static Task<TEntity?> FirstOrDefaultAsync<TEntity>(this EntityBuilder<TEntity> builder, CancellationToken cancellationToken, params object[] @params)
        => builder.ToParentCommand().FirstOrDefaultAsync(cancellationToken, @params);

    /// <summary>
    /// Returns the only matching entity and throws when the query returns zero or more than one row.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <returns>The single matching entity.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static TEntity Single<TEntity>(this EntityBuilder<TEntity> builder) => Single(builder, ReadOnlySpan<object?>.Empty);
    /// <summary>
    /// Returns the only matching entity and throws when the query returns zero or more than one row.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>The single matching entity.</returns>
    public static TEntity Single<TEntity>(this EntityBuilder<TEntity> builder, params ReadOnlySpan<object?> @params)
        => builder.ToParentCommand().Single(@params);
    /// <summary>
    /// Returns the only matching entity asynchronously and throws when the query returns zero or more than one row.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the single matching entity.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<TEntity> SingleAsync<TEntity>(this EntityBuilder<TEntity> builder, params object[] @params) => SingleAsync(builder, CancellationToken.None, @params);
    /// <summary>
    /// Returns the only matching entity asynchronously and throws when the query returns zero or more than one row.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="cancellationToken">A token used to cancel the operation.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the single matching entity.</returns>
    public static Task<TEntity> SingleAsync<TEntity>(this EntityBuilder<TEntity> builder, CancellationToken cancellationToken, params object[] @params)
        => builder.ToParentCommand().SingleAsync(cancellationToken, @params);
    /// <summary>
    /// Returns the only matching entity, or the default value when the query is empty; throws when it returns more than one row.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <returns>The single matching entity, or the default value when the query is empty.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static TEntity? SingleOrDefault<TEntity>(this EntityBuilder<TEntity> builder) => SingleOrDefault(builder, ReadOnlySpan<object?>.Empty);
    /// <summary>
    /// Returns the only matching entity, or the default value when the query is empty; throws when it returns more than one row.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>The single matching entity, or the default value when the query is empty.</returns>
    public static TEntity? SingleOrDefault<TEntity>(this EntityBuilder<TEntity> builder, params ReadOnlySpan<object?> @params)
        => builder.ToParentCommand().SingleOrDefault(@params);
    /// <summary>
    /// Returns the only matching entity asynchronously, or the default value when the query is empty; throws when it returns more than one row.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the single matching entity, or the default value when the query is empty.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<TEntity?> SingleOrDefaultAsync<TEntity>(this EntityBuilder<TEntity> builder, params object[] @params) => SingleOrDefaultAsync(builder, CancellationToken.None, @params);
    /// <summary>
    /// Returns the only matching entity asynchronously, or the default value when the query is empty; throws when it returns more than one row.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="cancellationToken">A token used to cancel the operation.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the single matching entity, or the default value when the query is empty.</returns>
    public static Task<TEntity?> SingleOrDefaultAsync<TEntity>(this EntityBuilder<TEntity> builder, CancellationToken cancellationToken, params object[] @params)
        => builder.ToParentCommand().SingleOrDefaultAsync(cancellationToken, @params);

    /// <summary>
    /// Returns the last matching entity and throws when the query is empty.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <returns>The last matching entity.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static TEntity Last<TEntity>(this EntityBuilder<TEntity> builder) => Last(builder, ReadOnlySpan<object?>.Empty);
    /// <summary>
    /// Returns the last matching entity and throws when the query is empty.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>The last matching entity.</returns>
    public static TEntity Last<TEntity>(this EntityBuilder<TEntity> builder, params ReadOnlySpan<object?> @params)
        => builder.ToParentCommand().Last(@params);
    /// <summary>
    /// Returns the last matching entity asynchronously and throws when the query is empty.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the last matching entity.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<TEntity> LastAsync<TEntity>(this EntityBuilder<TEntity> builder, params object[] @params) => LastAsync(builder, CancellationToken.None, @params);
    /// <summary>
    /// Returns the last matching entity asynchronously and throws when the query is empty.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="cancellationToken">A token used to cancel the operation.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the last matching entity.</returns>
    public static Task<TEntity> LastAsync<TEntity>(this EntityBuilder<TEntity> builder, CancellationToken cancellationToken, params object[] @params)
        => builder.ToParentCommand().LastAsync(cancellationToken, @params);
    /// <summary>
    /// Returns the last matching entity, or the default value when the query is empty.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <returns>The last matching entity, or the default value when the query is empty.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static TEntity? LastOrDefault<TEntity>(this EntityBuilder<TEntity> builder) => LastOrDefault(builder, ReadOnlySpan<object?>.Empty);
    /// <summary>
    /// Returns the last matching entity, or the default value when the query is empty.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>The last matching entity, or the default value when the query is empty.</returns>
    public static TEntity? LastOrDefault<TEntity>(this EntityBuilder<TEntity> builder, params ReadOnlySpan<object?> @params)
        => builder.ToParentCommand().LastOrDefault(@params);
    /// <summary>
    /// Returns the last matching entity asynchronously, or the default value when the query is empty.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the last matching entity, or the default value when the query is empty.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<TEntity?> LastOrDefaultAsync<TEntity>(this EntityBuilder<TEntity> builder, params object[] @params) => LastOrDefaultAsync(builder, CancellationToken.None, @params);
    /// <summary>
    /// Returns the last matching entity asynchronously, or the default value when the query is empty.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="cancellationToken">A token used to cancel the operation.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the last matching entity, or the default value when the query is empty.</returns>
    public static Task<TEntity?> LastOrDefaultAsync<TEntity>(this EntityBuilder<TEntity> builder, CancellationToken cancellationToken, params object[] @params)
        => builder.ToParentCommand().LastOrDefaultAsync(cancellationToken, @params);

    /// <summary>
    /// Prepares the query for repeated execution that materializes results.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="options">
    /// How the prepared command reuses its underlying command. The default is reuse per connection.
    /// </param>
    /// <param name="cancellationToken">A token used to cancel the operation.</param>
    /// <returns>The prepared query command.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="options"/> carries a <see cref="PreparedCommandCache"/> value that is not defined.
    /// </exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static IPreparedBufferedQueryCommand<TEntity> PrepareBuffered<TEntity>(this EntityBuilder<TEntity> builder, PrepareOptions options = default, CancellationToken cancellationToken = default)
    {
        PrepareOptions.Validate(options);
        return builder.ToParentCommand().PrepareBuffered(options, cancellationToken);
    }

    /// <summary>Prepares the query for repeated execution that streams result rows.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="options">How the prepared command reuses its underlying command. The default is reuse per connection.</param>
    /// <param name="cancellationToken">A token used to cancel preparation.</param>
    /// <returns>The prepared streaming command.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="options"/> contains an undefined cache policy.</exception>
    public static IPreparedStreamingQueryCommand<TEntity> PrepareStreaming<TEntity>(this EntityBuilder<TEntity> builder, PrepareOptions options = default, CancellationToken cancellationToken = default)
    {
        PrepareOptions.Validate(options);
        return builder.ToParentCommand().PrepareStreaming(options, cancellationToken);
    }

    /// <summary>
    /// Counts the matching rows; database providers translate this aggregate to <c>COUNT(*)</c>.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <returns>The number of matching rows.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int Count<TEntity>(this EntityBuilder<TEntity> builder) => CountCore(builder, ReadOnlySpan<object?>.Empty);
    /// <summary>
    /// Counts the matching rows; database providers translate this aggregate to <c>COUNT(*)</c>.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>The number of matching rows.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int Count<TEntity>(this EntityBuilder<TEntity> builder, params ReadOnlySpan<object?> @params) => CountCore(builder, @params);
    /// <summary>
    /// Counts the matching rows asynchronously; database providers translate this aggregate to <c>COUNT(*)</c>.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the number of matching rows.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<int> CountAsync<TEntity>(this EntityBuilder<TEntity> builder, params object[] @params) => CountAsync(builder, CancellationToken.None, @params);
    /// <summary>
    /// Counts the matching rows asynchronously; database providers translate this aggregate to <c>COUNT(*)</c>.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="cancellationToken">A token used to cancel the operation.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the number of matching rows.</returns>
    public static Task<int> CountAsync<TEntity>(this EntityBuilder<TEntity> builder, CancellationToken cancellationToken, params object[] @params)
    {
        var cmd = builder.SelectParent(e => SqlFunctions.Sql.count());
        cmd.SingleRow = true;
        return cmd.ExecuteScalarAsync(cancellationToken, @params);
    }

    /// <summary>
    /// Counts the matching rows as a 64-bit value. Database providers use <c>COUNT_BIG(*)</c> where
    /// available, and surface <c>COUNT(*)</c> as <see cref="long"/> otherwise.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <returns>The number of matching rows as a 64-bit integer.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static long LongCount<TEntity>(this EntityBuilder<TEntity> builder) => LongCountCore(builder, ReadOnlySpan<object?>.Empty);
    /// <summary>
    /// Counts the matching rows as a 64-bit value. Database providers use <c>COUNT_BIG(*)</c> where
    /// available, and surface <c>COUNT(*)</c> as <see cref="long"/> otherwise.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>The number of matching rows as a 64-bit integer.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static long LongCount<TEntity>(this EntityBuilder<TEntity> builder, params ReadOnlySpan<object?> @params) => LongCountCore(builder, @params);
    /// <summary>
    /// Counts the matching rows asynchronously as a 64-bit value. Database providers use
    /// <c>COUNT_BIG(*)</c> where available, and surface <c>COUNT(*)</c> as <see cref="long"/> otherwise.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the number of matching rows as a 64-bit integer.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<long> LongCountAsync<TEntity>(this EntityBuilder<TEntity> builder, params object[] @params) => LongCountAsync(builder, CancellationToken.None, @params);
    /// <summary>
    /// Counts the matching rows asynchronously as a 64-bit value. Database providers use
    /// <c>COUNT_BIG(*)</c> where available, and surface <c>COUNT(*)</c> as <see cref="long"/> otherwise.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="cancellationToken">A token used to cancel the operation.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the number of matching rows as a 64-bit integer.</returns>
    public static Task<long> LongCountAsync<TEntity>(this EntityBuilder<TEntity> builder, CancellationToken cancellationToken, params object[] @params)
    {
        var cmd = builder.SelectParent(e => SqlFunctions.Sql.count_big());
        cmd.SingleRow = true;
        return cmd.ExecuteScalarAsync(cancellationToken, @params);
    }

    // The eight aggregate families differ only in the CommonFunctions method they wrap, so every public
    // member is a one-line forwarder and the body lives once in AggregateCore/AggregateAsyncCore.
    /// <summary>
    /// Computes the minimum of the projected values. Rows whose projection is <see langword="null"/> are ignored, matching SQL aggregate semantics.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <typeparam name="TResult">The type produced by the projection expression.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <returns>The minimum of the projected values, or <see langword="null"/> when the query has no non-null values.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static TResult? Min<TEntity, TResult>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, TResult>> exp) => AggregateCore(builder, CommonFunctions.MinMI, exp, ReadOnlySpan<object?>.Empty);
    /// <summary>
    /// Computes the minimum of the projected values. Rows whose projection is <see langword="null"/> are ignored, matching SQL aggregate semantics.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <typeparam name="TResult">The type produced by the projection expression.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>The minimum of the projected values, or <see langword="null"/> when the query has no non-null values.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static TResult? Min<TEntity, TResult>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, TResult>> exp, params ReadOnlySpan<object?> @params) => AggregateCore(builder, CommonFunctions.MinMI, exp, @params);
    /// <summary>
    /// Computes the minimum of the projected values asynchronously. Rows whose projection is <see langword="null"/> are ignored, matching SQL aggregate semantics.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <typeparam name="TResult">The type produced by the projection expression.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the minimum of the projected values, or <see langword="null"/> when the query has no non-null values.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<TResult?> MinAsync<TEntity, TResult>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, TResult>> exp, params object[] @params) => MinAsync(builder, exp, CancellationToken.None, @params);
    /// <summary>
    /// Computes the minimum of the projected values asynchronously. Rows whose projection is <see langword="null"/> are ignored, matching SQL aggregate semantics.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <typeparam name="TResult">The type produced by the projection expression.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="cancellationToken">A token used to cancel the operation.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the minimum of the projected values, or <see langword="null"/> when the query has no non-null values.</returns>
    public static Task<TResult?> MinAsync<TEntity, TResult>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, TResult>> exp, CancellationToken cancellationToken, params object[] @params) => AggregateAsyncCore(builder, CommonFunctions.MinMI, exp, cancellationToken, @params);
    /// <summary>
    /// Computes the maximum of the projected values. Rows whose projection is <see langword="null"/> are ignored, matching SQL aggregate semantics.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <typeparam name="TResult">The type produced by the projection expression.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <returns>The maximum of the projected values, or <see langword="null"/> when the query has no non-null values.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static TResult? Max<TEntity, TResult>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, TResult>> exp) => AggregateCore(builder, CommonFunctions.MaxMI, exp, ReadOnlySpan<object?>.Empty);
    /// <summary>
    /// Computes the maximum of the projected values. Rows whose projection is <see langword="null"/> are ignored, matching SQL aggregate semantics.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <typeparam name="TResult">The type produced by the projection expression.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>The maximum of the projected values, or <see langword="null"/> when the query has no non-null values.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static TResult? Max<TEntity, TResult>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, TResult>> exp, params ReadOnlySpan<object?> @params) => AggregateCore(builder, CommonFunctions.MaxMI, exp, @params);
    /// <summary>
    /// Computes the maximum of the projected values asynchronously. Rows whose projection is <see langword="null"/> are ignored, matching SQL aggregate semantics.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <typeparam name="TResult">The type produced by the projection expression.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the maximum of the projected values, or <see langword="null"/> when the query has no non-null values.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<TResult?> MaxAsync<TEntity, TResult>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, TResult>> exp, params object[] @params) => MaxAsync(builder, exp, CancellationToken.None, @params);
    /// <summary>
    /// Computes the maximum of the projected values asynchronously. Rows whose projection is <see langword="null"/> are ignored, matching SQL aggregate semantics.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <typeparam name="TResult">The type produced by the projection expression.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="cancellationToken">A token used to cancel the operation.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the maximum of the projected values, or <see langword="null"/> when the query has no non-null values.</returns>
    public static Task<TResult?> MaxAsync<TEntity, TResult>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, TResult>> exp, CancellationToken cancellationToken, params object[] @params) => AggregateAsyncCore(builder, CommonFunctions.MaxMI, exp, cancellationToken, @params);
    /// <summary>Computes the average of the projected <c>byte</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <returns>The average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double? Avg<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, byte>> exp)
        => AverageCore<TEntity, byte, double>(builder, exp, ReadOnlySpan<object?>.Empty);
    /// <summary>Computes the average of the projected <c>byte</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>The average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double? Avg<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, byte>> exp, params ReadOnlySpan<object?> @params)
        => AverageCore<TEntity, byte, double>(builder, exp, @params);
    /// <summary>Computes the average of the projected <c>byte</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<double?> AvgAsync<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, byte>> exp, params object[] @params)
        => AvgAsync(builder, exp, CancellationToken.None, @params);
    /// <summary>Computes the average of the projected <c>byte</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="cancellationToken">A token used to cancel the operation.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    public static Task<double?> AvgAsync<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, byte>> exp, CancellationToken cancellationToken, params object[] @params)
        => AverageAsyncCore<TEntity, byte, double>(builder, exp, cancellationToken, @params);

    /// <summary>Computes the average of the projected nullable <c>byte</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <returns>The average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double? Avg<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, byte?>> exp)
        => AverageCore<TEntity, byte?, double>(builder, exp, ReadOnlySpan<object?>.Empty);
    /// <summary>Computes the average of the projected nullable <c>byte</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>The average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double? Avg<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, byte?>> exp, params ReadOnlySpan<object?> @params)
        => AverageCore<TEntity, byte?, double>(builder, exp, @params);
    /// <summary>Computes the average of the projected nullable <c>byte</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<double?> AvgAsync<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, byte?>> exp, params object[] @params)
        => AvgAsync(builder, exp, CancellationToken.None, @params);
    /// <summary>Computes the average of the projected nullable <c>byte</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="cancellationToken">A token used to cancel the operation.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    public static Task<double?> AvgAsync<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, byte?>> exp, CancellationToken cancellationToken, params object[] @params)
        => AverageAsyncCore<TEntity, byte?, double>(builder, exp, cancellationToken, @params);

    /// <summary>Computes the average of the projected <c>sbyte</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <returns>The average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double? Avg<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, sbyte>> exp)
        => AverageCore<TEntity, sbyte, double>(builder, exp, ReadOnlySpan<object?>.Empty);
    /// <summary>Computes the average of the projected <c>sbyte</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>The average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double? Avg<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, sbyte>> exp, params ReadOnlySpan<object?> @params)
        => AverageCore<TEntity, sbyte, double>(builder, exp, @params);
    /// <summary>Computes the average of the projected <c>sbyte</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<double?> AvgAsync<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, sbyte>> exp, params object[] @params)
        => AvgAsync(builder, exp, CancellationToken.None, @params);
    /// <summary>Computes the average of the projected <c>sbyte</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="cancellationToken">A token used to cancel the operation.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    public static Task<double?> AvgAsync<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, sbyte>> exp, CancellationToken cancellationToken, params object[] @params)
        => AverageAsyncCore<TEntity, sbyte, double>(builder, exp, cancellationToken, @params);

    /// <summary>Computes the average of the projected nullable <c>sbyte</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <returns>The average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double? Avg<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, sbyte?>> exp)
        => AverageCore<TEntity, sbyte?, double>(builder, exp, ReadOnlySpan<object?>.Empty);
    /// <summary>Computes the average of the projected nullable <c>sbyte</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>The average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double? Avg<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, sbyte?>> exp, params ReadOnlySpan<object?> @params)
        => AverageCore<TEntity, sbyte?, double>(builder, exp, @params);
    /// <summary>Computes the average of the projected nullable <c>sbyte</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<double?> AvgAsync<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, sbyte?>> exp, params object[] @params)
        => AvgAsync(builder, exp, CancellationToken.None, @params);
    /// <summary>Computes the average of the projected nullable <c>sbyte</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="cancellationToken">A token used to cancel the operation.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    public static Task<double?> AvgAsync<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, sbyte?>> exp, CancellationToken cancellationToken, params object[] @params)
        => AverageAsyncCore<TEntity, sbyte?, double>(builder, exp, cancellationToken, @params);

    /// <summary>Computes the average of the projected <c>short</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <returns>The average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double? Avg<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, short>> exp)
        => AverageCore<TEntity, short, double>(builder, exp, ReadOnlySpan<object?>.Empty);
    /// <summary>Computes the average of the projected <c>short</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>The average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double? Avg<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, short>> exp, params ReadOnlySpan<object?> @params)
        => AverageCore<TEntity, short, double>(builder, exp, @params);
    /// <summary>Computes the average of the projected <c>short</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<double?> AvgAsync<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, short>> exp, params object[] @params)
        => AvgAsync(builder, exp, CancellationToken.None, @params);
    /// <summary>Computes the average of the projected <c>short</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="cancellationToken">A token used to cancel the operation.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    public static Task<double?> AvgAsync<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, short>> exp, CancellationToken cancellationToken, params object[] @params)
        => AverageAsyncCore<TEntity, short, double>(builder, exp, cancellationToken, @params);

    /// <summary>Computes the average of the projected nullable <c>short</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <returns>The average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double? Avg<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, short?>> exp)
        => AverageCore<TEntity, short?, double>(builder, exp, ReadOnlySpan<object?>.Empty);
    /// <summary>Computes the average of the projected nullable <c>short</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>The average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double? Avg<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, short?>> exp, params ReadOnlySpan<object?> @params)
        => AverageCore<TEntity, short?, double>(builder, exp, @params);
    /// <summary>Computes the average of the projected nullable <c>short</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<double?> AvgAsync<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, short?>> exp, params object[] @params)
        => AvgAsync(builder, exp, CancellationToken.None, @params);
    /// <summary>Computes the average of the projected nullable <c>short</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="cancellationToken">A token used to cancel the operation.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    public static Task<double?> AvgAsync<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, short?>> exp, CancellationToken cancellationToken, params object[] @params)
        => AverageAsyncCore<TEntity, short?, double>(builder, exp, cancellationToken, @params);

    /// <summary>Computes the average of the projected <c>ushort</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <returns>The average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double? Avg<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, ushort>> exp)
        => AverageCore<TEntity, ushort, double>(builder, exp, ReadOnlySpan<object?>.Empty);
    /// <summary>Computes the average of the projected <c>ushort</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>The average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double? Avg<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, ushort>> exp, params ReadOnlySpan<object?> @params)
        => AverageCore<TEntity, ushort, double>(builder, exp, @params);
    /// <summary>Computes the average of the projected <c>ushort</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<double?> AvgAsync<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, ushort>> exp, params object[] @params)
        => AvgAsync(builder, exp, CancellationToken.None, @params);
    /// <summary>Computes the average of the projected <c>ushort</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="cancellationToken">A token used to cancel the operation.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    public static Task<double?> AvgAsync<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, ushort>> exp, CancellationToken cancellationToken, params object[] @params)
        => AverageAsyncCore<TEntity, ushort, double>(builder, exp, cancellationToken, @params);

    /// <summary>Computes the average of the projected nullable <c>ushort</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <returns>The average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double? Avg<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, ushort?>> exp)
        => AverageCore<TEntity, ushort?, double>(builder, exp, ReadOnlySpan<object?>.Empty);
    /// <summary>Computes the average of the projected nullable <c>ushort</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>The average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double? Avg<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, ushort?>> exp, params ReadOnlySpan<object?> @params)
        => AverageCore<TEntity, ushort?, double>(builder, exp, @params);
    /// <summary>Computes the average of the projected nullable <c>ushort</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<double?> AvgAsync<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, ushort?>> exp, params object[] @params)
        => AvgAsync(builder, exp, CancellationToken.None, @params);
    /// <summary>Computes the average of the projected nullable <c>ushort</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="cancellationToken">A token used to cancel the operation.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    public static Task<double?> AvgAsync<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, ushort?>> exp, CancellationToken cancellationToken, params object[] @params)
        => AverageAsyncCore<TEntity, ushort?, double>(builder, exp, cancellationToken, @params);

    /// <summary>Computes the average of the projected <c>int</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <returns>The average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double? Avg<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, int>> exp)
        => AverageCore<TEntity, int, double>(builder, exp, ReadOnlySpan<object?>.Empty);
    /// <summary>Computes the average of the projected <c>int</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>The average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double? Avg<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, int>> exp, params ReadOnlySpan<object?> @params)
        => AverageCore<TEntity, int, double>(builder, exp, @params);
    /// <summary>Computes the average of the projected <c>int</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<double?> AvgAsync<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, int>> exp, params object[] @params)
        => AvgAsync(builder, exp, CancellationToken.None, @params);
    /// <summary>Computes the average of the projected <c>int</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="cancellationToken">A token used to cancel the operation.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    public static Task<double?> AvgAsync<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, int>> exp, CancellationToken cancellationToken, params object[] @params)
        => AverageAsyncCore<TEntity, int, double>(builder, exp, cancellationToken, @params);

    /// <summary>Computes the average of the projected nullable <c>int</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <returns>The average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double? Avg<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, int?>> exp)
        => AverageCore<TEntity, int?, double>(builder, exp, ReadOnlySpan<object?>.Empty);
    /// <summary>Computes the average of the projected nullable <c>int</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>The average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double? Avg<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, int?>> exp, params ReadOnlySpan<object?> @params)
        => AverageCore<TEntity, int?, double>(builder, exp, @params);
    /// <summary>Computes the average of the projected nullable <c>int</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<double?> AvgAsync<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, int?>> exp, params object[] @params)
        => AvgAsync(builder, exp, CancellationToken.None, @params);
    /// <summary>Computes the average of the projected nullable <c>int</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="cancellationToken">A token used to cancel the operation.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    public static Task<double?> AvgAsync<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, int?>> exp, CancellationToken cancellationToken, params object[] @params)
        => AverageAsyncCore<TEntity, int?, double>(builder, exp, cancellationToken, @params);

    /// <summary>Computes the average of the projected <c>uint</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <returns>The average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double? Avg<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, uint>> exp)
        => AverageCore<TEntity, uint, double>(builder, exp, ReadOnlySpan<object?>.Empty);
    /// <summary>Computes the average of the projected <c>uint</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>The average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double? Avg<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, uint>> exp, params ReadOnlySpan<object?> @params)
        => AverageCore<TEntity, uint, double>(builder, exp, @params);
    /// <summary>Computes the average of the projected <c>uint</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<double?> AvgAsync<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, uint>> exp, params object[] @params)
        => AvgAsync(builder, exp, CancellationToken.None, @params);
    /// <summary>Computes the average of the projected <c>uint</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="cancellationToken">A token used to cancel the operation.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    public static Task<double?> AvgAsync<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, uint>> exp, CancellationToken cancellationToken, params object[] @params)
        => AverageAsyncCore<TEntity, uint, double>(builder, exp, cancellationToken, @params);

    /// <summary>Computes the average of the projected nullable <c>uint</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <returns>The average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double? Avg<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, uint?>> exp)
        => AverageCore<TEntity, uint?, double>(builder, exp, ReadOnlySpan<object?>.Empty);
    /// <summary>Computes the average of the projected nullable <c>uint</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>The average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double? Avg<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, uint?>> exp, params ReadOnlySpan<object?> @params)
        => AverageCore<TEntity, uint?, double>(builder, exp, @params);
    /// <summary>Computes the average of the projected nullable <c>uint</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<double?> AvgAsync<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, uint?>> exp, params object[] @params)
        => AvgAsync(builder, exp, CancellationToken.None, @params);
    /// <summary>Computes the average of the projected nullable <c>uint</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="cancellationToken">A token used to cancel the operation.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    public static Task<double?> AvgAsync<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, uint?>> exp, CancellationToken cancellationToken, params object[] @params)
        => AverageAsyncCore<TEntity, uint?, double>(builder, exp, cancellationToken, @params);

    /// <summary>Computes the average of the projected <c>long</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <returns>The average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double? Avg<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, long>> exp)
        => AverageCore<TEntity, long, double>(builder, exp, ReadOnlySpan<object?>.Empty);
    /// <summary>Computes the average of the projected <c>long</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>The average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double? Avg<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, long>> exp, params ReadOnlySpan<object?> @params)
        => AverageCore<TEntity, long, double>(builder, exp, @params);
    /// <summary>Computes the average of the projected <c>long</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<double?> AvgAsync<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, long>> exp, params object[] @params)
        => AvgAsync(builder, exp, CancellationToken.None, @params);
    /// <summary>Computes the average of the projected <c>long</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="cancellationToken">A token used to cancel the operation.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    public static Task<double?> AvgAsync<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, long>> exp, CancellationToken cancellationToken, params object[] @params)
        => AverageAsyncCore<TEntity, long, double>(builder, exp, cancellationToken, @params);

    /// <summary>Computes the average of the projected nullable <c>long</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <returns>The average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double? Avg<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, long?>> exp)
        => AverageCore<TEntity, long?, double>(builder, exp, ReadOnlySpan<object?>.Empty);
    /// <summary>Computes the average of the projected nullable <c>long</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>The average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double? Avg<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, long?>> exp, params ReadOnlySpan<object?> @params)
        => AverageCore<TEntity, long?, double>(builder, exp, @params);
    /// <summary>Computes the average of the projected nullable <c>long</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<double?> AvgAsync<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, long?>> exp, params object[] @params)
        => AvgAsync(builder, exp, CancellationToken.None, @params);
    /// <summary>Computes the average of the projected nullable <c>long</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="cancellationToken">A token used to cancel the operation.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    public static Task<double?> AvgAsync<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, long?>> exp, CancellationToken cancellationToken, params object[] @params)
        => AverageAsyncCore<TEntity, long?, double>(builder, exp, cancellationToken, @params);

    /// <summary>Computes the average of the projected <c>ulong</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <returns>The average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double? Avg<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, ulong>> exp)
        => AverageCore<TEntity, ulong, double>(builder, exp, ReadOnlySpan<object?>.Empty);
    /// <summary>Computes the average of the projected <c>ulong</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>The average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double? Avg<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, ulong>> exp, params ReadOnlySpan<object?> @params)
        => AverageCore<TEntity, ulong, double>(builder, exp, @params);
    /// <summary>Computes the average of the projected <c>ulong</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<double?> AvgAsync<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, ulong>> exp, params object[] @params)
        => AvgAsync(builder, exp, CancellationToken.None, @params);
    /// <summary>Computes the average of the projected <c>ulong</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="cancellationToken">A token used to cancel the operation.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    public static Task<double?> AvgAsync<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, ulong>> exp, CancellationToken cancellationToken, params object[] @params)
        => AverageAsyncCore<TEntity, ulong, double>(builder, exp, cancellationToken, @params);

    /// <summary>Computes the average of the projected nullable <c>ulong</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <returns>The average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double? Avg<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, ulong?>> exp)
        => AverageCore<TEntity, ulong?, double>(builder, exp, ReadOnlySpan<object?>.Empty);
    /// <summary>Computes the average of the projected nullable <c>ulong</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>The average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double? Avg<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, ulong?>> exp, params ReadOnlySpan<object?> @params)
        => AverageCore<TEntity, ulong?, double>(builder, exp, @params);
    /// <summary>Computes the average of the projected nullable <c>ulong</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<double?> AvgAsync<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, ulong?>> exp, params object[] @params)
        => AvgAsync(builder, exp, CancellationToken.None, @params);
    /// <summary>Computes the average of the projected nullable <c>ulong</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="cancellationToken">A token used to cancel the operation.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    public static Task<double?> AvgAsync<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, ulong?>> exp, CancellationToken cancellationToken, params object[] @params)
        => AverageAsyncCore<TEntity, ulong?, double>(builder, exp, cancellationToken, @params);

    /// <summary>Computes the average of the projected <c>float</c> values as a fractional <see cref="float"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <returns>The average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float? Avg<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, float>> exp)
        => AverageCore<TEntity, float, float>(builder, exp, ReadOnlySpan<object?>.Empty);
    /// <summary>Computes the average of the projected <c>float</c> values as a fractional <see cref="float"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>The average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float? Avg<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, float>> exp, params ReadOnlySpan<object?> @params)
        => AverageCore<TEntity, float, float>(builder, exp, @params);
    /// <summary>Computes the average of the projected <c>float</c> values as a fractional <see cref="float"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<float?> AvgAsync<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, float>> exp, params object[] @params)
        => AvgAsync(builder, exp, CancellationToken.None, @params);
    /// <summary>Computes the average of the projected <c>float</c> values as a fractional <see cref="float"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="cancellationToken">A token used to cancel the operation.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    public static Task<float?> AvgAsync<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, float>> exp, CancellationToken cancellationToken, params object[] @params)
        => AverageAsyncCore<TEntity, float, float>(builder, exp, cancellationToken, @params);

    /// <summary>Computes the average of the projected nullable <c>float</c> values as a fractional <see cref="float"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <returns>The average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float? Avg<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, float?>> exp)
        => AverageCore<TEntity, float?, float>(builder, exp, ReadOnlySpan<object?>.Empty);
    /// <summary>Computes the average of the projected nullable <c>float</c> values as a fractional <see cref="float"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>The average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float? Avg<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, float?>> exp, params ReadOnlySpan<object?> @params)
        => AverageCore<TEntity, float?, float>(builder, exp, @params);
    /// <summary>Computes the average of the projected nullable <c>float</c> values as a fractional <see cref="float"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<float?> AvgAsync<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, float?>> exp, params object[] @params)
        => AvgAsync(builder, exp, CancellationToken.None, @params);
    /// <summary>Computes the average of the projected nullable <c>float</c> values as a fractional <see cref="float"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="cancellationToken">A token used to cancel the operation.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    public static Task<float?> AvgAsync<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, float?>> exp, CancellationToken cancellationToken, params object[] @params)
        => AverageAsyncCore<TEntity, float?, float>(builder, exp, cancellationToken, @params);

    /// <summary>Computes the average of the projected <c>double</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <returns>The average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double? Avg<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, double>> exp)
        => AverageCore<TEntity, double, double>(builder, exp, ReadOnlySpan<object?>.Empty);
    /// <summary>Computes the average of the projected <c>double</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>The average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double? Avg<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, double>> exp, params ReadOnlySpan<object?> @params)
        => AverageCore<TEntity, double, double>(builder, exp, @params);
    /// <summary>Computes the average of the projected <c>double</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<double?> AvgAsync<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, double>> exp, params object[] @params)
        => AvgAsync(builder, exp, CancellationToken.None, @params);
    /// <summary>Computes the average of the projected <c>double</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="cancellationToken">A token used to cancel the operation.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    public static Task<double?> AvgAsync<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, double>> exp, CancellationToken cancellationToken, params object[] @params)
        => AverageAsyncCore<TEntity, double, double>(builder, exp, cancellationToken, @params);

    /// <summary>Computes the average of the projected nullable <c>double</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <returns>The average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double? Avg<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, double?>> exp)
        => AverageCore<TEntity, double?, double>(builder, exp, ReadOnlySpan<object?>.Empty);
    /// <summary>Computes the average of the projected nullable <c>double</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>The average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double? Avg<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, double?>> exp, params ReadOnlySpan<object?> @params)
        => AverageCore<TEntity, double?, double>(builder, exp, @params);
    /// <summary>Computes the average of the projected nullable <c>double</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<double?> AvgAsync<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, double?>> exp, params object[] @params)
        => AvgAsync(builder, exp, CancellationToken.None, @params);
    /// <summary>Computes the average of the projected nullable <c>double</c> values as a fractional <see cref="double"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="cancellationToken">A token used to cancel the operation.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    public static Task<double?> AvgAsync<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, double?>> exp, CancellationToken cancellationToken, params object[] @params)
        => AverageAsyncCore<TEntity, double?, double>(builder, exp, cancellationToken, @params);

    /// <summary>Computes the average of the projected <c>decimal</c> values as a fractional <see cref="decimal"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <returns>The average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static decimal? Avg<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, decimal>> exp)
        => AverageCore<TEntity, decimal, decimal>(builder, exp, ReadOnlySpan<object?>.Empty);
    /// <summary>Computes the average of the projected <c>decimal</c> values as a fractional <see cref="decimal"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>The average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static decimal? Avg<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, decimal>> exp, params ReadOnlySpan<object?> @params)
        => AverageCore<TEntity, decimal, decimal>(builder, exp, @params);
    /// <summary>Computes the average of the projected <c>decimal</c> values as a fractional <see cref="decimal"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<decimal?> AvgAsync<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, decimal>> exp, params object[] @params)
        => AvgAsync(builder, exp, CancellationToken.None, @params);
    /// <summary>Computes the average of the projected <c>decimal</c> values as a fractional <see cref="decimal"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="cancellationToken">A token used to cancel the operation.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    public static Task<decimal?> AvgAsync<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, decimal>> exp, CancellationToken cancellationToken, params object[] @params)
        => AverageAsyncCore<TEntity, decimal, decimal>(builder, exp, cancellationToken, @params);

    /// <summary>Computes the average of the projected nullable <c>decimal</c> values as a fractional <see cref="decimal"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <returns>The average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static decimal? Avg<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, decimal?>> exp)
        => AverageCore<TEntity, decimal?, decimal>(builder, exp, ReadOnlySpan<object?>.Empty);
    /// <summary>Computes the average of the projected nullable <c>decimal</c> values as a fractional <see cref="decimal"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>The average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static decimal? Avg<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, decimal?>> exp, params ReadOnlySpan<object?> @params)
        => AverageCore<TEntity, decimal?, decimal>(builder, exp, @params);
    /// <summary>Computes the average of the projected nullable <c>decimal</c> values as a fractional <see cref="decimal"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<decimal?> AvgAsync<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, decimal?>> exp, params object[] @params)
        => AvgAsync(builder, exp, CancellationToken.None, @params);
    /// <summary>Computes the average of the projected nullable <c>decimal</c> values as a fractional <see cref="decimal"/>; <see langword="null"/> values are ignored.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="cancellationToken">A token used to cancel the operation.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    public static Task<decimal?> AvgAsync<TEntity>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, decimal?>> exp, CancellationToken cancellationToken, params object[] @params)
        => AverageAsyncCore<TEntity, decimal?, decimal>(builder, exp, cancellationToken, @params);
    /// <summary>
    /// Computes the sum of the projected values. Rows whose projection is <see langword="null"/> are ignored, matching SQL aggregate semantics.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <typeparam name="TResult">The type produced by the projection expression.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <returns>The sum of the projected values, or <see langword="null"/> when the query has no non-null values.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static TResult? Sum<TEntity, TResult>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, TResult>> exp) => AggregateCore(builder, CommonFunctions.SumMI, exp, ReadOnlySpan<object?>.Empty);
    /// <summary>
    /// Computes the sum of the projected values. Rows whose projection is <see langword="null"/> are ignored, matching SQL aggregate semantics.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <typeparam name="TResult">The type produced by the projection expression.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>The sum of the projected values, or <see langword="null"/> when the query has no non-null values.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static TResult? Sum<TEntity, TResult>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, TResult>> exp, params ReadOnlySpan<object?> @params) => AggregateCore(builder, CommonFunctions.SumMI, exp, @params);
    /// <summary>
    /// Computes the sum of the projected values asynchronously. Rows whose projection is <see langword="null"/> are ignored, matching SQL aggregate semantics.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <typeparam name="TResult">The type produced by the projection expression.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the sum of the projected values, or <see langword="null"/> when the query has no non-null values.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<TResult?> SumAsync<TEntity, TResult>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, TResult>> exp, params object[] @params) => SumAsync(builder, exp, CancellationToken.None, @params);
    /// <summary>
    /// Computes the sum of the projected values asynchronously. Rows whose projection is <see langword="null"/> are ignored, matching SQL aggregate semantics.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <typeparam name="TResult">The type produced by the projection expression.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="cancellationToken">A token used to cancel the operation.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the sum of the projected values, or <see langword="null"/> when the query has no non-null values.</returns>
    public static Task<TResult?> SumAsync<TEntity, TResult>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, TResult>> exp, CancellationToken cancellationToken, params object[] @params) => AggregateAsyncCore(builder, CommonFunctions.SumMI, exp, cancellationToken, @params);
    /// <summary>
    /// Computes the sample standard deviation of the projected values. Rows whose projection is <see langword="null"/> are ignored, matching SQL aggregate semantics.
    /// </summary>
    /// <remarks>
    /// The result is structurally nullable: zero or one contributing row is undefined. The non-nullable-selector and the
    /// <c>TResult?</c>-selector overloads are both supported.
    /// </remarks>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <typeparam name="TResult">The value type produced by the projection expression.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <returns>The sample standard deviation of the projected values, or <see langword="null"/> when it is undefined.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static TResult? Stdev<TEntity, TResult>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, TResult>> exp) where TResult : struct => AggregateNullableCore<TEntity, TResult>(builder, CommonFunctions.StdevMI, exp, ReadOnlySpan<object?>.Empty);
    /// <summary>
    /// Computes the sample standard deviation of the projected values. Rows whose projection is <see langword="null"/> are ignored, matching SQL aggregate semantics.
    /// </summary>
    /// <remarks>
    /// The result is structurally nullable: zero or one contributing row is undefined. The non-nullable-selector and the
    /// <c>TResult?</c>-selector overloads are both supported.
    /// </remarks>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <typeparam name="TResult">The value type produced by the projection expression.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate; rows whose projection is <see langword="null"/> are ignored.</param>
    /// <returns>The sample standard deviation of the projected values, or <see langword="null"/> when it is undefined.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static TResult? Stdev<TEntity, TResult>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, TResult?>> exp) where TResult : struct => AggregateNullableCore<TEntity, TResult>(builder, CommonFunctions.StdevMI, exp, ReadOnlySpan<object?>.Empty);
    /// <summary>
    /// Computes the sample standard deviation of the projected values. Rows whose projection is <see langword="null"/> are ignored, matching SQL aggregate semantics.
    /// </summary>
    /// <remarks>
    /// The result is structurally nullable: zero or one contributing row is undefined. The non-nullable-selector and the
    /// <c>TResult?</c>-selector overloads are both supported.
    /// </remarks>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <typeparam name="TResult">The value type produced by the projection expression.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>The sample standard deviation of the projected values, or <see langword="null"/> when it is undefined.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static TResult? Stdev<TEntity, TResult>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, TResult>> exp, params ReadOnlySpan<object?> @params) where TResult : struct => AggregateNullableCore<TEntity, TResult>(builder, CommonFunctions.StdevMI, exp, @params);
    /// <summary>
    /// Computes the sample standard deviation of the projected values. Rows whose projection is <see langword="null"/> are ignored, matching SQL aggregate semantics.
    /// </summary>
    /// <remarks>
    /// The result is structurally nullable: zero or one contributing row is undefined. The non-nullable-selector and the
    /// <c>TResult?</c>-selector overloads are both supported.
    /// </remarks>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <typeparam name="TResult">The value type produced by the projection expression.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate; rows whose projection is <see langword="null"/> are ignored.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>The sample standard deviation of the projected values, or <see langword="null"/> when it is undefined.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static TResult? Stdev<TEntity, TResult>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, TResult?>> exp, params ReadOnlySpan<object?> @params) where TResult : struct => AggregateNullableCore<TEntity, TResult>(builder, CommonFunctions.StdevMI, exp, @params);
    /// <summary>
    /// Computes the sample standard deviation of the projected values asynchronously. Rows whose projection is <see langword="null"/> are ignored, matching SQL aggregate semantics.
    /// </summary>
    /// <remarks>
    /// The result is structurally nullable: zero or one contributing row is undefined. The non-nullable-selector and the
    /// <c>TResult?</c>-selector overloads are both supported.
    /// </remarks>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <typeparam name="TResult">The value type produced by the projection expression.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the sample standard deviation of the projected values, or <see langword="null"/> when it is undefined.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<TResult?> StdevAsync<TEntity, TResult>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, TResult>> exp, params object[] @params) where TResult : struct => StdevAsync(builder, exp, CancellationToken.None, @params);
    /// <summary>
    /// Computes the sample standard deviation of the projected values asynchronously. Rows whose projection is <see langword="null"/> are ignored, matching SQL aggregate semantics.
    /// </summary>
    /// <remarks>
    /// The result is structurally nullable: zero or one contributing row is undefined. The non-nullable-selector and the
    /// <c>TResult?</c>-selector overloads are both supported.
    /// </remarks>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <typeparam name="TResult">The value type produced by the projection expression.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate; rows whose projection is <see langword="null"/> are ignored.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the sample standard deviation of the projected values, or <see langword="null"/> when it is undefined.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<TResult?> StdevAsync<TEntity, TResult>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, TResult?>> exp, params object[] @params) where TResult : struct => StdevAsync(builder, exp, CancellationToken.None, @params);
    /// <summary>
    /// Computes the sample standard deviation of the projected values asynchronously. Rows whose projection is <see langword="null"/> are ignored, matching SQL aggregate semantics.
    /// </summary>
    /// <remarks>
    /// The result is structurally nullable: zero or one contributing row is undefined. The non-nullable-selector and the
    /// <c>TResult?</c>-selector overloads are both supported.
    /// </remarks>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <typeparam name="TResult">The value type produced by the projection expression.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="cancellationToken">A token used to cancel the operation.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the sample standard deviation of the projected values, or <see langword="null"/> when it is undefined.</returns>
    public static Task<TResult?> StdevAsync<TEntity, TResult>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, TResult>> exp, CancellationToken cancellationToken, params object[] @params) where TResult : struct => AggregateNullableAsyncCore<TEntity, TResult>(builder, CommonFunctions.StdevMI, exp, cancellationToken, @params);
    /// <summary>
    /// Computes the sample standard deviation of the projected values asynchronously. Rows whose projection is <see langword="null"/> are ignored, matching SQL aggregate semantics.
    /// </summary>
    /// <remarks>
    /// The result is structurally nullable: zero or one contributing row is undefined. The non-nullable-selector and the
    /// <c>TResult?</c>-selector overloads are both supported.
    /// </remarks>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <typeparam name="TResult">The value type produced by the projection expression.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate; rows whose projection is <see langword="null"/> are ignored.</param>
    /// <param name="cancellationToken">A token used to cancel the operation.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the sample standard deviation of the projected values, or <see langword="null"/> when it is undefined.</returns>
    public static Task<TResult?> StdevAsync<TEntity, TResult>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, TResult?>> exp, CancellationToken cancellationToken, params object[] @params) where TResult : struct => AggregateNullableAsyncCore<TEntity, TResult>(builder, CommonFunctions.StdevMI, exp, cancellationToken, @params);
    /// <summary>
    /// Computes the population standard deviation of the projected values. Rows whose projection is <see langword="null"/> are ignored, matching SQL aggregate semantics.
    /// </summary>
    /// <remarks>
    /// The result is structurally nullable: zero contributing rows is undefined, while a single contributing row is zero. The non-nullable-selector and the
    /// <c>TResult?</c>-selector overloads are both supported.
    /// </remarks>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <typeparam name="TResult">The value type produced by the projection expression.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <returns>The population standard deviation of the projected values, or <see langword="null"/> when it is undefined.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static TResult? Stdevp<TEntity, TResult>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, TResult>> exp) where TResult : struct => AggregateNullableCore<TEntity, TResult>(builder, CommonFunctions.StdevpMI, exp, ReadOnlySpan<object?>.Empty);
    /// <summary>
    /// Computes the population standard deviation of the projected values. Rows whose projection is <see langword="null"/> are ignored, matching SQL aggregate semantics.
    /// </summary>
    /// <remarks>
    /// The result is structurally nullable: zero contributing rows is undefined, while a single contributing row is zero. The non-nullable-selector and the
    /// <c>TResult?</c>-selector overloads are both supported.
    /// </remarks>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <typeparam name="TResult">The value type produced by the projection expression.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate; rows whose projection is <see langword="null"/> are ignored.</param>
    /// <returns>The population standard deviation of the projected values, or <see langword="null"/> when it is undefined.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static TResult? Stdevp<TEntity, TResult>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, TResult?>> exp) where TResult : struct => AggregateNullableCore<TEntity, TResult>(builder, CommonFunctions.StdevpMI, exp, ReadOnlySpan<object?>.Empty);
    /// <summary>
    /// Computes the population standard deviation of the projected values. Rows whose projection is <see langword="null"/> are ignored, matching SQL aggregate semantics.
    /// </summary>
    /// <remarks>
    /// The result is structurally nullable: zero contributing rows is undefined, while a single contributing row is zero. The non-nullable-selector and the
    /// <c>TResult?</c>-selector overloads are both supported.
    /// </remarks>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <typeparam name="TResult">The value type produced by the projection expression.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>The population standard deviation of the projected values, or <see langword="null"/> when it is undefined.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static TResult? Stdevp<TEntity, TResult>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, TResult>> exp, params ReadOnlySpan<object?> @params) where TResult : struct => AggregateNullableCore<TEntity, TResult>(builder, CommonFunctions.StdevpMI, exp, @params);
    /// <summary>
    /// Computes the population standard deviation of the projected values. Rows whose projection is <see langword="null"/> are ignored, matching SQL aggregate semantics.
    /// </summary>
    /// <remarks>
    /// The result is structurally nullable: zero contributing rows is undefined, while a single contributing row is zero. The non-nullable-selector and the
    /// <c>TResult?</c>-selector overloads are both supported.
    /// </remarks>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <typeparam name="TResult">The value type produced by the projection expression.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate; rows whose projection is <see langword="null"/> are ignored.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>The population standard deviation of the projected values, or <see langword="null"/> when it is undefined.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static TResult? Stdevp<TEntity, TResult>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, TResult?>> exp, params ReadOnlySpan<object?> @params) where TResult : struct => AggregateNullableCore<TEntity, TResult>(builder, CommonFunctions.StdevpMI, exp, @params);
    /// <summary>
    /// Computes the population standard deviation of the projected values asynchronously. Rows whose projection is <see langword="null"/> are ignored, matching SQL aggregate semantics.
    /// </summary>
    /// <remarks>
    /// The result is structurally nullable: zero contributing rows is undefined, while a single contributing row is zero. The non-nullable-selector and the
    /// <c>TResult?</c>-selector overloads are both supported.
    /// </remarks>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <typeparam name="TResult">The value type produced by the projection expression.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the population standard deviation of the projected values, or <see langword="null"/> when it is undefined.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<TResult?> StdevpAsync<TEntity, TResult>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, TResult>> exp, params object[] @params) where TResult : struct => StdevpAsync(builder, exp, CancellationToken.None, @params);
    /// <summary>
    /// Computes the population standard deviation of the projected values asynchronously. Rows whose projection is <see langword="null"/> are ignored, matching SQL aggregate semantics.
    /// </summary>
    /// <remarks>
    /// The result is structurally nullable: zero contributing rows is undefined, while a single contributing row is zero. The non-nullable-selector and the
    /// <c>TResult?</c>-selector overloads are both supported.
    /// </remarks>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <typeparam name="TResult">The value type produced by the projection expression.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate; rows whose projection is <see langword="null"/> are ignored.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the population standard deviation of the projected values, or <see langword="null"/> when it is undefined.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<TResult?> StdevpAsync<TEntity, TResult>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, TResult?>> exp, params object[] @params) where TResult : struct => StdevpAsync(builder, exp, CancellationToken.None, @params);
    /// <summary>
    /// Computes the population standard deviation of the projected values asynchronously. Rows whose projection is <see langword="null"/> are ignored, matching SQL aggregate semantics.
    /// </summary>
    /// <remarks>
    /// The result is structurally nullable: zero contributing rows is undefined, while a single contributing row is zero. The non-nullable-selector and the
    /// <c>TResult?</c>-selector overloads are both supported.
    /// </remarks>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <typeparam name="TResult">The value type produced by the projection expression.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="cancellationToken">A token used to cancel the operation.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the population standard deviation of the projected values, or <see langword="null"/> when it is undefined.</returns>
    public static Task<TResult?> StdevpAsync<TEntity, TResult>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, TResult>> exp, CancellationToken cancellationToken, params object[] @params) where TResult : struct => AggregateNullableAsyncCore<TEntity, TResult>(builder, CommonFunctions.StdevpMI, exp, cancellationToken, @params);
    /// <summary>
    /// Computes the population standard deviation of the projected values asynchronously. Rows whose projection is <see langword="null"/> are ignored, matching SQL aggregate semantics.
    /// </summary>
    /// <remarks>
    /// The result is structurally nullable: zero contributing rows is undefined, while a single contributing row is zero. The non-nullable-selector and the
    /// <c>TResult?</c>-selector overloads are both supported.
    /// </remarks>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <typeparam name="TResult">The value type produced by the projection expression.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate; rows whose projection is <see langword="null"/> are ignored.</param>
    /// <param name="cancellationToken">A token used to cancel the operation.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the population standard deviation of the projected values, or <see langword="null"/> when it is undefined.</returns>
    public static Task<TResult?> StdevpAsync<TEntity, TResult>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, TResult?>> exp, CancellationToken cancellationToken, params object[] @params) where TResult : struct => AggregateNullableAsyncCore<TEntity, TResult>(builder, CommonFunctions.StdevpMI, exp, cancellationToken, @params);
    /// <summary>
    /// Computes the sample variance of the projected values. Rows whose projection is <see langword="null"/> are ignored, matching SQL aggregate semantics.
    /// </summary>
    /// <remarks>
    /// The result is structurally nullable: zero or one contributing row is undefined. The non-nullable-selector and the
    /// <c>TResult?</c>-selector overloads are both supported.
    /// </remarks>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <typeparam name="TResult">The value type produced by the projection expression.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <returns>The sample variance of the projected values, or <see langword="null"/> when it is undefined.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static TResult? Var<TEntity, TResult>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, TResult>> exp) where TResult : struct => AggregateNullableCore<TEntity, TResult>(builder, CommonFunctions.VarMI, exp, ReadOnlySpan<object?>.Empty);
    /// <summary>
    /// Computes the sample variance of the projected values. Rows whose projection is <see langword="null"/> are ignored, matching SQL aggregate semantics.
    /// </summary>
    /// <remarks>
    /// The result is structurally nullable: zero or one contributing row is undefined. The non-nullable-selector and the
    /// <c>TResult?</c>-selector overloads are both supported.
    /// </remarks>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <typeparam name="TResult">The value type produced by the projection expression.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate; rows whose projection is <see langword="null"/> are ignored.</param>
    /// <returns>The sample variance of the projected values, or <see langword="null"/> when it is undefined.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static TResult? Var<TEntity, TResult>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, TResult?>> exp) where TResult : struct => AggregateNullableCore<TEntity, TResult>(builder, CommonFunctions.VarMI, exp, ReadOnlySpan<object?>.Empty);
    /// <summary>
    /// Computes the sample variance of the projected values. Rows whose projection is <see langword="null"/> are ignored, matching SQL aggregate semantics.
    /// </summary>
    /// <remarks>
    /// The result is structurally nullable: zero or one contributing row is undefined. The non-nullable-selector and the
    /// <c>TResult?</c>-selector overloads are both supported.
    /// </remarks>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <typeparam name="TResult">The value type produced by the projection expression.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>The sample variance of the projected values, or <see langword="null"/> when it is undefined.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static TResult? Var<TEntity, TResult>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, TResult>> exp, params ReadOnlySpan<object?> @params) where TResult : struct => AggregateNullableCore<TEntity, TResult>(builder, CommonFunctions.VarMI, exp, @params);
    /// <summary>
    /// Computes the sample variance of the projected values. Rows whose projection is <see langword="null"/> are ignored, matching SQL aggregate semantics.
    /// </summary>
    /// <remarks>
    /// The result is structurally nullable: zero or one contributing row is undefined. The non-nullable-selector and the
    /// <c>TResult?</c>-selector overloads are both supported.
    /// </remarks>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <typeparam name="TResult">The value type produced by the projection expression.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate; rows whose projection is <see langword="null"/> are ignored.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>The sample variance of the projected values, or <see langword="null"/> when it is undefined.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static TResult? Var<TEntity, TResult>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, TResult?>> exp, params ReadOnlySpan<object?> @params) where TResult : struct => AggregateNullableCore<TEntity, TResult>(builder, CommonFunctions.VarMI, exp, @params);
    /// <summary>
    /// Computes the sample variance of the projected values asynchronously. Rows whose projection is <see langword="null"/> are ignored, matching SQL aggregate semantics.
    /// </summary>
    /// <remarks>
    /// The result is structurally nullable: zero or one contributing row is undefined. The non-nullable-selector and the
    /// <c>TResult?</c>-selector overloads are both supported.
    /// </remarks>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <typeparam name="TResult">The value type produced by the projection expression.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the sample variance of the projected values, or <see langword="null"/> when it is undefined.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<TResult?> VarAsync<TEntity, TResult>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, TResult>> exp, params object[] @params) where TResult : struct => VarAsync(builder, exp, CancellationToken.None, @params);
    /// <summary>
    /// Computes the sample variance of the projected values asynchronously. Rows whose projection is <see langword="null"/> are ignored, matching SQL aggregate semantics.
    /// </summary>
    /// <remarks>
    /// The result is structurally nullable: zero or one contributing row is undefined. The non-nullable-selector and the
    /// <c>TResult?</c>-selector overloads are both supported.
    /// </remarks>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <typeparam name="TResult">The value type produced by the projection expression.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate; rows whose projection is <see langword="null"/> are ignored.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the sample variance of the projected values, or <see langword="null"/> when it is undefined.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<TResult?> VarAsync<TEntity, TResult>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, TResult?>> exp, params object[] @params) where TResult : struct => VarAsync(builder, exp, CancellationToken.None, @params);
    /// <summary>
    /// Computes the sample variance of the projected values asynchronously. Rows whose projection is <see langword="null"/> are ignored, matching SQL aggregate semantics.
    /// </summary>
    /// <remarks>
    /// The result is structurally nullable: zero or one contributing row is undefined. The non-nullable-selector and the
    /// <c>TResult?</c>-selector overloads are both supported.
    /// </remarks>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <typeparam name="TResult">The value type produced by the projection expression.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="cancellationToken">A token used to cancel the operation.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the sample variance of the projected values, or <see langword="null"/> when it is undefined.</returns>
    public static Task<TResult?> VarAsync<TEntity, TResult>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, TResult>> exp, CancellationToken cancellationToken, params object[] @params) where TResult : struct => AggregateNullableAsyncCore<TEntity, TResult>(builder, CommonFunctions.VarMI, exp, cancellationToken, @params);
    /// <summary>
    /// Computes the sample variance of the projected values asynchronously. Rows whose projection is <see langword="null"/> are ignored, matching SQL aggregate semantics.
    /// </summary>
    /// <remarks>
    /// The result is structurally nullable: zero or one contributing row is undefined. The non-nullable-selector and the
    /// <c>TResult?</c>-selector overloads are both supported.
    /// </remarks>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <typeparam name="TResult">The value type produced by the projection expression.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate; rows whose projection is <see langword="null"/> are ignored.</param>
    /// <param name="cancellationToken">A token used to cancel the operation.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the sample variance of the projected values, or <see langword="null"/> when it is undefined.</returns>
    public static Task<TResult?> VarAsync<TEntity, TResult>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, TResult?>> exp, CancellationToken cancellationToken, params object[] @params) where TResult : struct => AggregateNullableAsyncCore<TEntity, TResult>(builder, CommonFunctions.VarMI, exp, cancellationToken, @params);
    /// <summary>
    /// Computes the population variance of the projected values. Rows whose projection is <see langword="null"/> are ignored, matching SQL aggregate semantics.
    /// </summary>
    /// <remarks>
    /// The result is structurally nullable: zero contributing rows is undefined, while a single contributing row is zero. The non-nullable-selector and the
    /// <c>TResult?</c>-selector overloads are both supported.
    /// </remarks>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <typeparam name="TResult">The value type produced by the projection expression.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <returns>The population variance of the projected values, or <see langword="null"/> when it is undefined.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static TResult? Varp<TEntity, TResult>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, TResult>> exp) where TResult : struct => AggregateNullableCore<TEntity, TResult>(builder, CommonFunctions.VarpMI, exp, ReadOnlySpan<object?>.Empty);
    /// <summary>
    /// Computes the population variance of the projected values. Rows whose projection is <see langword="null"/> are ignored, matching SQL aggregate semantics.
    /// </summary>
    /// <remarks>
    /// The result is structurally nullable: zero contributing rows is undefined, while a single contributing row is zero. The non-nullable-selector and the
    /// <c>TResult?</c>-selector overloads are both supported.
    /// </remarks>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <typeparam name="TResult">The value type produced by the projection expression.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate; rows whose projection is <see langword="null"/> are ignored.</param>
    /// <returns>The population variance of the projected values, or <see langword="null"/> when it is undefined.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static TResult? Varp<TEntity, TResult>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, TResult?>> exp) where TResult : struct => AggregateNullableCore<TEntity, TResult>(builder, CommonFunctions.VarpMI, exp, ReadOnlySpan<object?>.Empty);
    /// <summary>
    /// Computes the population variance of the projected values. Rows whose projection is <see langword="null"/> are ignored, matching SQL aggregate semantics.
    /// </summary>
    /// <remarks>
    /// The result is structurally nullable: zero contributing rows is undefined, while a single contributing row is zero. The non-nullable-selector and the
    /// <c>TResult?</c>-selector overloads are both supported.
    /// </remarks>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <typeparam name="TResult">The value type produced by the projection expression.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>The population variance of the projected values, or <see langword="null"/> when it is undefined.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static TResult? Varp<TEntity, TResult>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, TResult>> exp, params ReadOnlySpan<object?> @params) where TResult : struct => AggregateNullableCore<TEntity, TResult>(builder, CommonFunctions.VarpMI, exp, @params);
    /// <summary>
    /// Computes the population variance of the projected values. Rows whose projection is <see langword="null"/> are ignored, matching SQL aggregate semantics.
    /// </summary>
    /// <remarks>
    /// The result is structurally nullable: zero contributing rows is undefined, while a single contributing row is zero. The non-nullable-selector and the
    /// <c>TResult?</c>-selector overloads are both supported.
    /// </remarks>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <typeparam name="TResult">The value type produced by the projection expression.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate; rows whose projection is <see langword="null"/> are ignored.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>The population variance of the projected values, or <see langword="null"/> when it is undefined.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static TResult? Varp<TEntity, TResult>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, TResult?>> exp, params ReadOnlySpan<object?> @params) where TResult : struct => AggregateNullableCore<TEntity, TResult>(builder, CommonFunctions.VarpMI, exp, @params);
    /// <summary>
    /// Computes the population variance of the projected values asynchronously. Rows whose projection is <see langword="null"/> are ignored, matching SQL aggregate semantics.
    /// </summary>
    /// <remarks>
    /// The result is structurally nullable: zero contributing rows is undefined, while a single contributing row is zero. The non-nullable-selector and the
    /// <c>TResult?</c>-selector overloads are both supported.
    /// </remarks>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <typeparam name="TResult">The value type produced by the projection expression.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the population variance of the projected values, or <see langword="null"/> when it is undefined.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<TResult?> VarpAsync<TEntity, TResult>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, TResult>> exp, params object[] @params) where TResult : struct => VarpAsync(builder, exp, CancellationToken.None, @params);
    /// <summary>
    /// Computes the population variance of the projected values asynchronously. Rows whose projection is <see langword="null"/> are ignored, matching SQL aggregate semantics.
    /// </summary>
    /// <remarks>
    /// The result is structurally nullable: zero contributing rows is undefined, while a single contributing row is zero. The non-nullable-selector and the
    /// <c>TResult?</c>-selector overloads are both supported.
    /// </remarks>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <typeparam name="TResult">The value type produced by the projection expression.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate; rows whose projection is <see langword="null"/> are ignored.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the population variance of the projected values, or <see langword="null"/> when it is undefined.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<TResult?> VarpAsync<TEntity, TResult>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, TResult?>> exp, params object[] @params) where TResult : struct => VarpAsync(builder, exp, CancellationToken.None, @params);
    /// <summary>
    /// Computes the population variance of the projected values asynchronously. Rows whose projection is <see langword="null"/> are ignored, matching SQL aggregate semantics.
    /// </summary>
    /// <remarks>
    /// The result is structurally nullable: zero contributing rows is undefined, while a single contributing row is zero. The non-nullable-selector and the
    /// <c>TResult?</c>-selector overloads are both supported.
    /// </remarks>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <typeparam name="TResult">The value type produced by the projection expression.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate.</param>
    /// <param name="cancellationToken">A token used to cancel the operation.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the population variance of the projected values, or <see langword="null"/> when it is undefined.</returns>
    public static Task<TResult?> VarpAsync<TEntity, TResult>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, TResult>> exp, CancellationToken cancellationToken, params object[] @params) where TResult : struct => AggregateNullableAsyncCore<TEntity, TResult>(builder, CommonFunctions.VarpMI, exp, cancellationToken, @params);
    /// <summary>
    /// Computes the population variance of the projected values asynchronously. Rows whose projection is <see langword="null"/> are ignored, matching SQL aggregate semantics.
    /// </summary>
    /// <remarks>
    /// The result is structurally nullable: zero contributing rows is undefined, while a single contributing row is zero. The non-nullable-selector and the
    /// <c>TResult?</c>-selector overloads are both supported.
    /// </remarks>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <typeparam name="TResult">The value type produced by the projection expression.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">An expression selecting the values to aggregate; rows whose projection is <see langword="null"/> are ignored.</param>
    /// <param name="cancellationToken">A token used to cancel the operation.</param>
    /// <param name="params">The query parameters, in the order their placeholders appear.</param>
    /// <returns>A task whose result is the population variance of the projected values, or <see langword="null"/> when it is undefined.</returns>
    public static Task<TResult?> VarpAsync<TEntity, TResult>(this EntityBuilder<TEntity> builder, Expression<Func<TEntity, TResult?>> exp, CancellationToken cancellationToken, params object[] @params) where TResult : struct => AggregateNullableAsyncCore<TEntity, TResult>(builder, CommonFunctions.VarpMI, exp, cancellationToken, @params);

    /// <summary>
    /// Adapts a declared collection navigation to a full <see cref="EntityBuilder{T}"/> so it can be
    /// composed like any other query, for example
    /// <c>e.Children.AsEntityBuilder().Where(c =&gt; c.IsActive).Any()</c>.
    /// </summary>
    /// <remarks>
    /// This is an expression-only marker: it must appear inside a query expression tree, where the
    /// translator resolves the receiver to the declared navigation path rooted in the surrounding
    /// query. Calling it as an ordinary method (outside an expression tree) always throws
    /// <see cref="NotSupportedException"/>; it never returns a default or a null marker. Captured
    /// receivers and undeclared navigations are not supported.
    /// </remarks>
    /// <typeparam name="T">The related entity type; must be a reference type.</typeparam>
    /// <param name="source">The declared collection navigation to adapt.</param>
    /// <returns>Never returns; the call is only valid inside a query expression.</returns>
    /// <exception cref="NotSupportedException">Always, when called outside a query expression tree.</exception>
    public static EntityBuilder<T> AsEntityBuilder<T>(this IEnumerable<T> source) where T : class
        => throw new NotSupportedException(
            "AsEntityBuilder can only be used inside a query expression; a navigation collection or reference cannot be read outside the query.");

    /// <summary>
    /// Adapts a declared reference navigation to a full <see cref="EntityBuilder{T}"/> so it can be
    /// composed like any other query, for example
    /// <c>e.Parent!.AsEntityBuilder&lt;Parent&gt;().Where(p =&gt; p.IsActive).Any()</c>.
    /// </summary>
    /// <remarks>
    /// This is the reference-navigation counterpart of the collection overload. The generic argument
    /// must be supplied explicitly because the receiver is typed as <see cref="object"/>; the
    /// collection overload wins when the receiver is a collection, so this form never steals
    /// collection calls. Like the collection form it is an expression-only marker and always throws
    /// <see cref="NotSupportedException"/> outside a query expression tree.
    /// </remarks>
    /// <typeparam name="T">The related entity type; must be a reference type.</typeparam>
    /// <param name="navigation">The declared reference navigation to adapt.</param>
    /// <returns>Never returns; the call is only valid inside a query expression.</returns>
    /// <exception cref="NotSupportedException">Always, when called outside a query expression tree.</exception>
    public static EntityBuilder<T> AsEntityBuilder<T>(this object? navigation) where T : class
        => throw new NotSupportedException(
            "AsEntityBuilder can only be used inside a query expression; a navigation collection or reference cannot be read outside the query.");

    internal static QueryCommand<bool> GetAnyCommand(IDataContext dataProvider, QueryCommand cmd)
    {
        var created = false;
        if (dataProvider.AnyCommand is not Lazy<QueryCommand<bool>> anyCommand)
        {
            anyCommand = new Lazy<QueryCommand<bool>>(() =>
            {
                created = true;
                var queryCommand = dataProvider.CreateCommand<bool>(new QueryDefinition
                {
                    Exp = (TableAlias _) => SqlFunctions.Sql.exists(cmd),
                    Logger = cmd.Logger,
                });
                queryCommand.IsAnyTerminalArtifact = true;
                queryCommand.SingleRow = true;
                queryCommand.PrepareCommand(false, CancellationToken.None);
                return queryCommand;
            });
            dataProvider.AnyCommand = anyCommand;
        }

        var queryCommand = anyCommand.Value;
        if (!created)
        {
            if (!cmd.IsPrepared) cmd.PrepareCommand(false, CancellationToken.None);
            queryCommand.ReplaceCommand(cmd, 0);
        }

        return queryCommand;
    }

    private static long LongCountCore<TEntity>(EntityBuilder<TEntity> builder, ReadOnlySpan<object?> @params)
        => ExecuteScalarArtifactTerminal<TEntity, long, bool>(builder, ScalarTerminal.LongCount, null, @params, false,
            static (source, _) => source.SelectParent(e => SqlFunctions.Sql.count_big()));

    private static int CountCore<TEntity>(EntityBuilder<TEntity> builder, ReadOnlySpan<object?> @params)
        => ExecuteScalarArtifactTerminal<TEntity, int, bool>(builder, ScalarTerminal.Count, null, @params, false,
            static (source, _) => source.SelectParent(e => SqlFunctions.Sql.count()));

    private static TResult? ExecuteScalarArtifactTerminal<TEntity, TResult, TState>(
        EntityBuilder<TEntity> builder, ScalarTerminal terminal, MemberInfo? member, ReadOnlySpan<object?> args,
        TState state, Func<EntityBuilder<TEntity>, TState, QueryCommand<TResult>> createCommand)
    {
        var provider = builder.DataProvider;
        var context = provider as DataContext;
        IPreparedQueryCommand<TResult> prepared;
        ScalarArtifactKey key;
        QueryCommand<TResult>? publish = null;
        using (context is null ? null : QueryActivities.Source.StartActivity(QueryActivities.QueryPrepare))
        using (var metrics = context?.BeginPreparationMetrics())
        {
            bool eligible;
            using (context is null ? null : QueryActivities.Source.StartActivity(QueryActivities.CacheKey))
            using (new PreparationMetrics.Stage(metrics, QueryPreparationEvents.CacheKey))
                eligible = TryGetScalarArtifactKey<TEntity, TResult>(builder, terminal, member, args, out key, out _);
            if (eligible && context!.ProbeScalarArtifact<TResult>(key, metrics) is { } cached)
                prepared = cached;
            else
            {
                var cmd = createCommand(builder, state);
                cmd.SingleRow = true;
                prepared = context is null
                    ? provider.GetPreparedQueryCommand(cmd, false, true, CancellationToken.None)
                    : context.PrepareTerminal(cmd, CancellationToken.None, metrics);
                if (eligible)
                    publish = cmd;
            }
        }

        var result = provider.ExecuteScalar<TResult>(prepared, args, false);
        if (publish is not null)
            context!.PublishScalarArtifact(key, publish);
        return result;
    }

    private static TResult? AggregateCore<TEntity, TResult>(EntityBuilder<TEntity> builder, MethodInfo sqlMethod, Expression<Func<TEntity, TResult>> exp, ReadOnlySpan<object?> @params)
    {
        // Only the plain member Sum is normalized; Avg/Min/Max and the statistical aggregates always
        // take the ordinary path. A fresh inline lambda and an equivalent cached lambda produce the same
        // member identity, so both normalize to one artifact.
        if (ReferenceEquals(sqlMethod, CommonFunctions.SumMI) && TryGetScalarMember(exp, out var member))
            return ExecuteScalarArtifactTerminal<TEntity, TResult, (MethodInfo Method, Expression<Func<TEntity, TResult>> Selector)>(
                builder, ScalarTerminal.Sum, member, @params, (sqlMethod, exp),
                static (source, input) => source.SelectParent(Expression.Lambda<Func<TEntity, TResult>>(
                    Expression.Call(CommonFunctions.SQLExpression, input.Method.MakeGenericMethod(typeof(TResult)), input.Selector.Body), input.Selector.Parameters)));

        var cmd = builder.SelectParent(Expression.Lambda<Func<TEntity, TResult>>(Expression.Call(CommonFunctions.SQLExpression, sqlMethod.MakeGenericMethod(typeof(TResult)), exp.Body), exp.Parameters));
        cmd.SingleRow = true;
        return cmd.ExecuteScalar(@params);
    }

    /// <summary>
    /// Recognizes the one <c>Sum</c> selector shape the scalar fast path supports: a single
    /// <see cref="MemberExpression"/> whose instance expression is exactly the lambda parameter. A
    /// captured closure, a nested member chain, a conversion, a conditional or any other composite body
    /// is not proved and keeps the ordinary path.
    /// </summary>
    /// <typeparam name="TEntity">The entity type the selector reads.</typeparam>
    /// <typeparam name="TResult">The selector's result type.</typeparam>
    /// <param name="selector">The selector supplied to the terminal.</param>
    /// <param name="member">The normalized member identity, or <see langword="null"/> when the shape is not supported.</param>
    /// <returns><see langword="true"/> when the selector is a single parameter-rooted member read.</returns>
    private static bool TryGetScalarMember<TEntity, TResult>(Expression<Func<TEntity, TResult>> selector, out MemberInfo? member)
    {
        member = null;
        if (selector.Parameters.Count != 1)
            return false;

        if (selector.Body is not MemberExpression { Expression: { } instance } memberExpression)
            return false;

        if (!ReferenceEquals(instance, selector.Parameters[0]))
            return false;

        member = memberExpression.Member;
        return true;
    }

    /// <summary>
    /// Computes the normalized key of a supported scalar terminal, or reports that the invocation must
    /// use the ordinary path. Everything here is a metadata check on the current builder/context — no
    /// user filter function runs, no command is built and no value is read.
    /// </summary>
    /// <typeparam name="TEntity">The aggregated entity type.</typeparam>
    /// <typeparam name="TResult">The terminal's result type.</typeparam>
    /// <param name="builder">The receiving builder; it must carry no SQL-affecting modifier.</param>
    /// <param name="terminal">The terminal being executed.</param>
    /// <param name="member">The normalized <c>Sum</c> member, or <see langword="null"/> for the count terminals.</param>
    /// <param name="params">The positional arguments of the invocation; any argument keeps the ordinary path.</param>
    /// <param name="key">The normalized key when the invocation is supported.</param>
    /// <param name="context">The SQL context that owns the artifact cache when the invocation is supported.</param>
    /// <returns><see langword="true"/> when the invocation is a proved plain scalar shape.</returns>
    private static bool TryGetScalarArtifactKey<TEntity, TResult>(
        EntityBuilder<TEntity> builder,
        ScalarTerminal terminal,
        MemberInfo? member,
        ReadOnlySpan<object?> @params,
        out ScalarArtifactKey key,
        out DataContext? context)
    {
        key = default;
        context = null;

        // Explicit arguments are never part of the static artifact: the ordinary path binds them.
        if (!@params.IsEmpty)
            return false;

        // In-memory and any non-SQL context stay on their own executor; the SQL contexts own the cache.
        if (builder.DataProvider is not DataContext sqlContext || sqlContext is SourceDataContext || !sqlContext.QueryCacheEnabled)
            return false;

        // The builder must prove that nothing besides the entity source and the terminal projection can
        // shape the statement.
        if (!builder.IsPlainScalarScope)
            return false;

        // A shard-scoped builder aggregates one bucket: its artifact would render that bucket's table names
        // and run on that bucket's connection. The key holds no scope, so a second bucket would replay the
        // first bucket's prepared statement; scoped terminals take the ordinary per-call path instead.
        if (builder.IsShardScoped)
            return false;

        // Metadata-only applicability probe: a global/builder filter injects a predicate during
        // preparation, so a filtered entity must never reuse the plain scalar plan. GetFilters never
        // invokes a user filter function and mirrors the injection's own resolver.
        if (QueryFilterResolver.GetFilters(typeof(TEntity), builder.FilterScope, sqlContext).Count != 0)
            return false;

        // The sum member must be one mapped scalar column (nullable included); a navigation, a
        // range-column pair or an unmapped member keeps the ordinary path and its diagnostics.
        if (member is not null && !IsMappedScalarMember(sqlContext, typeof(TEntity), member))
            return false;

        key = new ScalarArtifactKey(typeof(TEntity), typeof(TResult), terminal, member);
        context = sqlContext;
        return true;
    }

    /// <summary>
    /// Whether <paramref name="member"/> is mapped to exactly one scalar column of <paramref name="entityType"/>.
    /// </summary>
    /// <param name="context">The executing context (resolves a configured mapping).</param>
    /// <param name="entityType">The mapped entity type.</param>
    /// <param name="member">The member the selector reads.</param>
    /// <returns><see langword="true"/> when the member is a mapped single-column property.</returns>
    private static bool IsMappedScalarMember(IDataContext context, Type entityType, MemberInfo member)
    {
        var properties = DataContextExtensions.ResolveMetadata(context, entityType).Properties;
        for (var i = 0; i < properties.Count; i++)
        {
            var property = properties[i];
            if (member.Equals(property.PropertyInfo))
                return property.RangeColumns is null;
        }

        return false;
    }

    private static Task<TResult?> AggregateAsyncCore<TEntity, TResult>(EntityBuilder<TEntity> builder, MethodInfo sqlMethod, Expression<Func<TEntity, TResult>> exp, CancellationToken cancellationToken, object[] @params)
    {
        var cmd = builder.SelectParent(Expression.Lambda<Func<TEntity, TResult>>(Expression.Call(CommonFunctions.SQLExpression, sqlMethod.MakeGenericMethod(typeof(TResult)), exp.Body), exp.Parameters));
        cmd.SingleRow = true;
        return cmd.ExecuteScalarAsync(cancellationToken, @params);
    }

    /// <summary>
    /// Builds the AVG scalar projection. The result type comes from the selected
    /// <see cref="CommonFunctions"/> <c>avg</c> declaration for the selector's input type, never
    /// from the selector itself: an integral selector yields a fractional nullable result.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <typeparam name="TInput">The selector's value type, its nullable form included.</typeparam>
    /// <typeparam name="TResult">The mapped non-nullable result type (<c>double</c>, <c>float</c> or <c>decimal</c>).</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">The value selector.</param>
    /// <param name="params">The positional query parameters.</param>
    /// <returns>The average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    private static TResult? AverageCore<TEntity, TInput, TResult>(EntityBuilder<TEntity> builder, Expression<Func<TEntity, TInput>> exp, ReadOnlySpan<object?> @params) where TResult : struct
    {
        var cmd = builder.SelectParent(AverageProjection<TEntity, TInput, TResult>(exp));
        cmd.SingleRow = true;
        return cmd.ExecuteScalar(@params);
    }

    /// <summary>Asynchronous twin of <c>AverageCore</c>.</summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <typeparam name="TInput">The selector's value type, its nullable form included.</typeparam>
    /// <typeparam name="TResult">The mapped non-nullable result type (<c>double</c>, <c>float</c> or <c>decimal</c>).</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="exp">The value selector.</param>
    /// <param name="cancellationToken">A token used to cancel the operation.</param>
    /// <param name="params">The positional query parameters.</param>
    /// <returns>A task whose result is the average of the projected values, or <see langword="null"/> when there is no non-null value.</returns>
    private static Task<TResult?> AverageAsyncCore<TEntity, TInput, TResult>(EntityBuilder<TEntity> builder, Expression<Func<TEntity, TInput>> exp, CancellationToken cancellationToken, object[] @params) where TResult : struct
    {
        var cmd = builder.SelectParent(AverageProjection<TEntity, TInput, TResult>(exp));
        cmd.SingleRow = true;
        return cmd.ExecuteScalarAsync(cancellationToken, @params);
    }

    /// <summary>
    /// Builds <c>avg(selector)</c> closed over the numeric input type whose declaration fixes the
    /// nullable result type.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <typeparam name="TInput">The selector's value type, its nullable form included.</typeparam>
    /// <typeparam name="TResult">The mapped non-nullable result type.</typeparam>
    /// <param name="exp">The value selector.</param>
    /// <returns>The aggregate projection.</returns>
    private static Expression<Func<TEntity, TResult?>> AverageProjection<TEntity, TInput, TResult>(Expression<Func<TEntity, TInput>> exp) where TResult : struct
        => Expression.Lambda<Func<TEntity, TResult?>>(
            Expression.Call(CommonFunctions.SQLExpression, CommonFunctions.AverageMethodFor(typeof(TInput)), exp.Body),
            exp.Parameters);
    /// <summary>
    /// Projects one variability aggregate (<c>stdev</c>, <c>stdevp</c>, <c>var</c>, <c>varp</c>) as a
    /// structurally nullable scalar: the projection value is <see cref="Nullable{T}"/> of
    /// <typeparamref name="TResult"/>, so a SQL NULL reaches the guarded row mapper and the
    /// <c>default</c>-on-NULL scalar path as <see langword="null"/> instead of an unguarded
    /// <c>GetDouble</c> read.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <typeparam name="TResult">The value type the aggregate returns.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="sqlMethod">The <see cref="CommonFunctions"/> translation marker, closed over <typeparamref name="TResult"/>.</param>
    /// <param name="exp">The value selector; its body may be <typeparamref name="TResult"/> or <c>TResult?</c>.</param>
    /// <param name="params">The positional query parameters.</param>
    /// <returns>The aggregate result, or <see langword="null"/> when it is undefined.</returns>
    private static TResult? AggregateNullableCore<TEntity, TResult>(EntityBuilder<TEntity> builder, MethodInfo sqlMethod, LambdaExpression exp, ReadOnlySpan<object?> @params) where TResult : struct
    {
        var cmd = builder.SelectParent(NullableProjection<TEntity, TResult>(sqlMethod, exp));
        cmd.SingleRow = true;
        return cmd.ExecuteScalar(@params);
    }

    /// <summary>
    /// Asynchronous twin of <c>AggregateNullableCore</c>.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <typeparam name="TResult">The value type the aggregate returns.</typeparam>
    /// <param name="builder">The query builder being extended.</param>
    /// <param name="sqlMethod">The <see cref="CommonFunctions"/> translation marker, closed over <typeparamref name="TResult"/>.</param>
    /// <param name="exp">The value selector; its body may be <typeparamref name="TResult"/> or <c>TResult?</c>.</param>
    /// <param name="cancellationToken">A token used to cancel the operation.</param>
    /// <param name="params">The positional query parameters.</param>
    /// <returns>A task whose result is the aggregate result, or <see langword="null"/> when it is undefined.</returns>
    private static Task<TResult?> AggregateNullableAsyncCore<TEntity, TResult>(EntityBuilder<TEntity> builder, MethodInfo sqlMethod, LambdaExpression exp, CancellationToken cancellationToken, object[] @params) where TResult : struct
    {
        var cmd = builder.SelectParent(NullableProjection<TEntity, TResult>(sqlMethod, exp));
        cmd.SingleRow = true;
        return cmd.ExecuteScalarAsync(cancellationToken, @params);
    }

    /// <summary>
    /// Builds the single-column aggregate projection with a <c>TResult?</c> result type, converting the
    /// selector body when it is the non-nullable <typeparamref name="TResult"/> form.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <typeparam name="TResult">The value type the aggregate returns.</typeparam>
    /// <param name="sqlMethod">The translation marker for the aggregate, closed over <typeparamref name="TResult"/>.</param>
    /// <param name="exp">The value selector.</param>
    /// <returns>The nullable aggregate projection.</returns>
    private static Expression<Func<TEntity, TResult?>> NullableProjection<TEntity, TResult>(MethodInfo sqlMethod, LambdaExpression exp) where TResult : struct
    {
        var nullable = typeof(TResult?);
        var value = exp.Body.Type == nullable ? exp.Body : Expression.Convert(exp.Body, nullable);
        var aggregate = Expression.Call(CommonFunctions.SQLExpression, sqlMethod.MakeGenericMethod(typeof(TResult)), value);
        return Expression.Lambda<Func<TEntity, TResult?>>(aggregate, exp.Parameters);
    }

}
