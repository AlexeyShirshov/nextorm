using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace NextORM.Core;

/// <summary>
/// Provider-independent helpers and convenience overloads for <see cref="IDataContext"/> and its roles.
/// These used to be default interface methods; keeping them outside the interface leaves the
/// provider-implemented contract (the role interfaces) free of engine-independent behavior.
/// </summary>
public static class DataContextExtensions
{
    /// <summary>
    /// Creates a typed query command from a <see cref="QueryDefinition"/>. This is the single factory
    /// the builders use; it replaces the previous overloads that took the whole query shape as a long
    /// parameter list.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static QueryCommand<T> CreateCommand<T>(this IDataContext dataContext, QueryDefinition definition)
        => new(dataContext, definition);

    /// <summary>
    /// Creates a typed query command from a builder-owned <see cref="QueryDefinition"/> and optionally
    /// takes ownership of its <see cref="QueryDefinition.Joins"/> array. Used by the fluent builders,
    /// whose <c>_joins?.ToArray()</c> produces a fresh array no other command can reach; installing it
    /// directly avoids the defensive clone the public factory performs for caller-supplied shapes.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static QueryCommand<T> CreateCommand<T>(this IDataContext dataContext, QueryDefinition definition, bool ownJoins)
        => new(dataContext, definition, ownJoins);

    /// <summary>
    /// Creates a typed query command from a stack-only <see cref="QueryShape"/>. Used by the
    /// fluent builders so a builder-to-command step allocates the command but no <see cref="QueryDefinition"/>
    /// record; the public definition overload is unchanged for external callers.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static QueryCommand<T> CreateCommand<T>(this IDataContext dataContext, QueryShape shape, bool ownJoins)
        => new(dataContext, shape, ownJoins);

    /// <summary>
    /// Creates an untyped query command whose result type is supplied at runtime, used by
    /// <c>JoinInto</c> to materialize a dynamically-built join projection.
    /// </summary>
    /// <param name="dataContext">The context that executes the command.</param>
    /// <param name="resultType">The runtime result/projection type.</param>
    /// <param name="definition">The query shape.</param>
    /// <returns>The untyped command.</returns>
    internal static QueryCommand CreateCommand(this IDataContext dataContext, Type resultType, QueryDefinition definition)
        => new QueryCommand(dataContext, definition, resultType);

    /// <summary>
    /// Asynchronously executes a raw command text without parameters. Convenience overload of
    /// <see cref="IRawCommandExecutor.ExecuteRawAsync(string, IReadOnlyList{ProcedureParameter}, CancellationToken)"/>.
    /// </summary>
    /// <param name="dataContext">The context to execute against.</param>
    /// <param name="sql">The command text to execute.</param>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>A task producing the result, which must be disposed to release the reader and command.</returns>
    /// <exception cref="NotSupportedException">The context does not support raw SQL execution.</exception>
    public static Task<ProcedureResult> ExecuteRawAsync(this IDataContext dataContext, string sql, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dataContext);
        return dataContext.ExecuteRawAsync(sql, Array.Empty<ProcedureParameter>(), cancellationToken);
    }

    /// <summary>Asynchronously executes raw SQL without parameters or reading the result.</summary>
    /// <param name="executor">The raw command executor.</param>
    /// <param name="sql">The trusted SQL text to execute verbatim.</param>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>A task that completes after the result is disposed asynchronously.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="executor"/> is <see langword="null"/>.</exception>
    /// <exception cref="NotSupportedException">The executor does not support raw SQL execution.</exception>
    /// <remarks>
    /// Execution and disposal errors propagate to the caller. To bind parameters or inspect the result, use
    /// <see cref="IRawCommandExecutor.ExecuteRawAsync(string, IReadOnlyList{ProcedureParameter}, CancellationToken)"/>.
    /// </remarks>
    public static async Task ExecuteSql(this IRawCommandExecutor executor, string sql, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(executor);
        var result = await executor.ExecuteRawAsync(sql, Array.Empty<ProcedureParameter>(), cancellationToken).ConfigureAwait(false);
        await result.DisposeAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// Asynchronously executes a stored procedure without parameters. Convenience overload of
    /// <see cref="IRawCommandExecutor.ExecuteProcedureAsync(string, IReadOnlyList{ProcedureParameter}, CancellationToken)"/>.
    /// </summary>
    /// <param name="dataContext">The context to execute against.</param>
    /// <param name="name">The procedure name, passed to the provider as-is.</param>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>A task producing the result, which must be disposed to release the reader and command.</returns>
    /// <exception cref="NotSupportedException">The context does not support stored procedures.</exception>
    public static Task<ProcedureResult> ExecuteProcedureAsync(this IDataContext dataContext, string name, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dataContext);
        return dataContext.ExecuteProcedureAsync(name, Array.Empty<ProcedureParameter>(), cancellationToken);
    }

    /// <summary>
    /// Starts an <c>INSERT</c> over the mapping of <typeparamref name="TEntity"/> and returns its fluent
    /// builder. The type's metadata is resolved lazily and cached per process, exactly like
    /// <c>From&lt;T&gt;()</c>; <paramref name="configEntity"/> therefore runs only on the first call for
    /// <typeparamref name="TEntity"/> (declare keys/identity/computed columns there or with attributes).
    /// </summary>
    /// <typeparam name="TEntity">The mapped entity type to insert.</typeparam>
    /// <param name="dataContext">The context to execute against.</param>
    /// <param name="configEntity">Optional mapping configuration, run only when the type is first mapped.</param>
    /// <param name="variant">The target mapping variant, or <see langword="null"/> for normal variant resolution.</param>
    /// <returns>A builder for the insert.</returns>
    public static InsertBuilder<TEntity> CreateInsertBuilder<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TEntity>(this IDataContext dataContext, Action<EntityMetadataBuilder<TEntity>>? configEntity = null, MappingVariant? variant = null)
    {
        ArgumentNullException.ThrowIfNull(dataContext);

        return new(dataContext, ResolveMetadata(dataContext, configEntity), variant);
    }

    /// <inheritdoc cref="CreateInsertBuilder{TEntity}(IDataContext, Action{EntityMetadataBuilder{TEntity}}?, MappingVariant?)"/>
    // Preserve the original factory signature for compiled callers.
    public static InsertBuilder<TEntity> CreateInsertBuilder<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TEntity>(this IDataContext dataContext, Action<EntityMetadataBuilder<TEntity>>? configEntity)
        => dataContext.CreateInsertBuilder(configEntity, variant: null);

    /// <inheritdoc cref="CreateInsertBuilder{TEntity}(IDataContext, Action{EntityMetadataBuilder{TEntity}}?, MappingVariant?)"/>
    [OverloadResolutionPriority(-1)]
    public static InsertBuilder<TEntity> CreateInsertBuilder<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TEntity>(this IDataContext dataContext, MappingVariant variant)
        => dataContext.CreateInsertBuilder<TEntity>(configEntity: null, variant: variant);

    /// <summary>
    /// Starts a bulk insert over the mapping of <typeparamref name="TEntity"/> and returns its fluent
    /// builder. The type's metadata is resolved lazily and cached per process, exactly like
    /// a regular insert; <paramref name="configEntity"/> therefore runs only on the first
    /// call for <typeparamref name="TEntity"/>. The write uses the provider's native bulk API where one
    /// exists and a chunked parameterised <c>INSERT ... VALUES</c> otherwise.
    /// </summary>
    /// <typeparam name="TEntity">The mapped entity type to write.</typeparam>
    /// <param name="dataContext">The context to execute against.</param>
    /// <param name="configEntity">Optional mapping configuration, run only when the type is first mapped.</param>
    /// <returns>A builder for the bulk insert.</returns>
    public static BulkInsertBuilder<TEntity> CreateBulkInsertBuilder<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TEntity>(this IDataContext dataContext, Action<EntityMetadataBuilder<TEntity>>? configEntity = null)
    {
        ArgumentNullException.ThrowIfNull(dataContext);

        return new(dataContext, ResolveMetadata(dataContext, configEntity), new BulkInsertOptions());
    }

    /// <summary>
    /// Starts a bulk insert with explicit <see cref="BulkInsertOptions"/>. The type's metadata is resolved
    /// lazily and cached per process; the write uses the
    /// provider's native bulk API where one exists and a chunked parameterised <c>INSERT ... VALUES</c>
    /// otherwise. The options shape the statement (batch limits, identity, conflict handling, timeout and
    /// progress).
    /// </summary>
    /// <typeparam name="TEntity">The mapped entity type to write.</typeparam>
    /// <param name="dataContext">The context to execute against.</param>
    /// <param name="options">The write options.</param>
    /// <param name="configEntity">Optional mapping configuration, run only when the type is first mapped.</param>
    /// <returns>A builder for the bulk insert.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An option value is not positive.</exception>
    public static BulkInsertBuilder<TEntity> CreateBulkInsertBuilder<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TEntity>(this IDataContext dataContext, BulkInsertOptions options, Action<EntityMetadataBuilder<TEntity>>? configEntity = null)
    {
        ArgumentNullException.ThrowIfNull(dataContext);
        ArgumentNullException.ThrowIfNull(options);

        return new(dataContext, ResolveMetadata(dataContext, configEntity), options);
    }

    /// <summary>
    /// Starts a bulk insert configured with the fluent <see cref="BulkInsertOptionsBuilder"/>. The type's
    /// metadata is resolved lazily and cached per process.
    /// The callback must be an expression lambda that returns the builder (for example
    /// <c>o =&gt; o.MaxBatchSize(1_000)</c>), which keeps it distinct from the
    /// <see cref="EntityMetadataBuilder{TEntity}"/> overload.
    /// </summary>
    /// <typeparam name="TEntity">The mapped entity type to write.</typeparam>
    /// <param name="dataContext">The context to execute against.</param>
    /// <param name="configure">Configures the write options; the returned builder is ignored.</param>
    /// <param name="configEntity">Optional mapping configuration, run only when the type is first mapped.</param>
    /// <returns>A builder for the bulk insert.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is <see langword="null"/>.</exception>
    public static BulkInsertBuilder<TEntity> CreateBulkInsertBuilder<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TEntity>(this IDataContext dataContext, Func<BulkInsertOptionsBuilder, BulkInsertOptionsBuilder> configure, Action<EntityMetadataBuilder<TEntity>>? configEntity = null)
    {
        ArgumentNullException.ThrowIfNull(dataContext);
        ArgumentNullException.ThrowIfNull(configure);

        var options = new BulkInsertOptionsBuilder();
        configure(options);

        return new(dataContext, ResolveMetadata(dataContext, configEntity), options.Build());
    }

    /// <summary>
    /// Starts a key upsert over the mapping of <typeparamref name="TEntity"/> and returns its fluent
    /// builder. The source row set is supplied with <c>Using</c> and the match key with <c>OnKeys</c>;
    /// the statement is rendered as <c>INSERT ... ON CONFLICT ... DO UPDATE</c>,
    /// <c>INSERT ... ON DUPLICATE KEY UPDATE</c> or <c>MERGE</c> depending on the provider. Like
    /// an insert, the type's metadata is resolved lazily and cached per process,
    /// so <paramref name="configEntity"/> runs only on the first call for <typeparamref name="TEntity"/>.
    /// </summary>
    /// <typeparam name="TEntity">The mapped entity type upserted.</typeparam>
    /// <param name="dataContext">The context to execute against.</param>
    /// <param name="configEntity">Optional mapping configuration, run only when the type is first mapped.</param>
    /// <param name="variant">The target mapping variant for this merge only, or <see langword="null"/> to use the context resolver.</param>
    /// <returns>A builder for the key upsert.</returns>
    public static MergeBuilder<TEntity> CreateMergeBuilder<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TEntity>(this IDataContext dataContext, Action<EntityMetadataBuilder<TEntity>>? configEntity = null, MappingVariant? variant = null)
    {
        ArgumentNullException.ThrowIfNull(dataContext);

        var metadata = ResolveMetadata(dataContext, configEntity);
        var scope = ResolveMutationVariant<TEntity>(dataContext, variant);
        return new(dataContext, metadata, scope);
    }

    /// <inheritdoc cref="CreateMergeBuilder{TEntity}(IDataContext, Action{EntityMetadataBuilder{TEntity}}?, MappingVariant?)"/>
    // 1.0.11 compatibility overload: preserve the original factory signature for compiled callers.
    public static MergeBuilder<TEntity> CreateMergeBuilder<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TEntity>(this IDataContext dataContext, Action<EntityMetadataBuilder<TEntity>>? configEntity)
        => dataContext.CreateMergeBuilder(configEntity, variant: null);

    /// <summary>Starts a merge into the mapping of <typeparamref name="TEntity"/> for the supplied variant.</summary>
    /// <typeparam name="TEntity">The mapped entity type upserted.</typeparam>
    /// <param name="dataContext">The context to execute against.</param>
    /// <param name="variant">The target mapping variant for this merge only.</param>
    /// <returns>A builder for the merge.</returns>
    [OverloadResolutionPriority(-1)] // Keep CreateMergeBuilder<TEntity>(default) bound to the configuration overload.
    public static MergeBuilder<TEntity> CreateMergeBuilder<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TEntity>(this IDataContext dataContext, MappingVariant variant)
        => dataContext.CreateMergeBuilder<TEntity>(configEntity: null, variant: variant);

    /// <summary>
    /// Starts an <c>UPDATE</c> over the mapping of <typeparamref name="TEntity"/> and returns its fluent
    /// builder. Add the written columns with <c>Set</c> and the row filter with <c>Where</c>; omitting
    /// <c>Where</c> updates every row. Like an insert, the type's metadata is
    /// resolved lazily and cached per process, so <paramref name="configEntity"/> runs only on the first
    /// call for <typeparamref name="TEntity"/>.
    /// </summary>
    /// <typeparam name="TEntity">The mapped entity type to update.</typeparam>
    /// <param name="dataContext">The context to execute against.</param>
    /// <param name="configEntity">Optional mapping configuration, run only when the type is first mapped.</param>
    /// <param name="variant">The target mapping variant, or <see langword="null"/> for normal variant resolution.</param>
    /// <returns>A builder for the update.</returns>
    public static UpdateBuilder<TEntity> CreateUpdateBuilder<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TEntity>(this IDataContext dataContext, Action<EntityMetadataBuilder<TEntity>>? configEntity = null, MappingVariant? variant = null)
    {
        ArgumentNullException.ThrowIfNull(dataContext);

        var metadata = ResolveMetadata(dataContext, configEntity);
        var scope = ResolveMutationVariant<TEntity>(dataContext, variant);
        var targetMetadata = scope != MappingVariant.Default && dataContext is DataContext scopedDataContext
            ? scopedDataContext.EntityMetadataProvider.GetMetadata(typeof(TEntity), scope)
            : metadata;
        return new(dataContext, metadata, scope, targetMetadata);
    }

    /// <inheritdoc cref="CreateUpdateBuilder{TEntity}(IDataContext, Action{EntityMetadataBuilder{TEntity}}?, MappingVariant?)"/>
    // Preserve the original factory signature for compiled callers.
    public static UpdateBuilder<TEntity> CreateUpdateBuilder<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TEntity>(this IDataContext dataContext, Action<EntityMetadataBuilder<TEntity>>? configEntity)
        => dataContext.CreateUpdateBuilder(configEntity, variant: null);

    /// <inheritdoc cref="CreateUpdateBuilder{TEntity}(IDataContext, Action{EntityMetadataBuilder{TEntity}}?, MappingVariant?)"/>
    [OverloadResolutionPriority(-1)]
    public static UpdateBuilder<TEntity> CreateUpdateBuilder<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TEntity>(this IDataContext dataContext, MappingVariant variant)
        => dataContext.CreateUpdateBuilder<TEntity>(configEntity: null, variant: variant);

    /// <summary>
    /// Updates the row identified by the declared key of <paramref name="entity"/> in one command
    /// (<c>UPDATE ... SET ... WHERE &lt;pk&gt; = @p</c>), writing every non-key, non-identity,
    /// non-computed column. Uses the mapping's <c>[Key]</c>/<c>.Key()</c>.
    /// </summary>
    /// <typeparam name="TEntity">The mapped entity type.</typeparam>
    /// <param name="dataContext">The context to execute against.</param>
    /// <param name="entity">The entity whose key identifies the row and whose values are written.</param>
    /// <returns>The number of updated rows (0 or 1).</returns>
    /// <exception cref="InvalidOperationException">The entity type declares no key.</exception>
    /// <exception cref="NotSupportedException">The context does not support data modification (the in-memory provider), or the provider cannot express <c>UPDATE</c> (ClickHouse).</exception>
    public static int Update<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TEntity>(this IDataContext dataContext, TEntity entity)
    {
        ArgumentNullException.ThrowIfNull(dataContext);
        ArgumentNullException.ThrowIfNull(entity);

        var metadata = ResolveMetadata<TEntity>(dataContext, null);
        var scope = dataContext is DataContext scopedContext
            ? scopedContext.EntityVariantResolver.Resolve(typeof(TEntity), entity!)
            : MappingVariant.Default;
        var targetMetadata = scope != MappingVariant.Default && dataContext is DataContext scopedDataContext
            ? scopedDataContext.EntityMetadataProvider.GetMetadata(typeof(TEntity), scope)
            : metadata;
        return new UpdateBuilder<TEntity>(dataContext, metadata, scope, targetMetadata).UpdateEntity(entity);
    }

    /// <summary>
    /// Asynchronously updates the row identified by the declared key of <paramref name="entity"/> in one
    /// command, using the mapping's <c>[Key]</c>/<c>.Key()</c>.
    /// </summary>
    /// <typeparam name="TEntity">The mapped entity type.</typeparam>
    /// <param name="dataContext">The context to execute against.</param>
    /// <param name="entity">The entity whose key identifies the row and whose values are written.</param>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>A task producing the number of updated rows (0 or 1).</returns>
    /// <exception cref="InvalidOperationException">The entity type declares no key.</exception>
    /// <exception cref="NotSupportedException">The context does not support data modification (the in-memory provider), or the provider cannot express <c>UPDATE</c> (ClickHouse).</exception>
    public static Task<int> UpdateAsync<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TEntity>(this IDataContext dataContext, TEntity entity, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dataContext);
        ArgumentNullException.ThrowIfNull(entity);

        var metadata = ResolveMetadata<TEntity>(dataContext, null);
        var scope = dataContext is DataContext scopedContext
            ? scopedContext.EntityVariantResolver.Resolve(typeof(TEntity), entity!)
            : MappingVariant.Default;
        var targetMetadata = scope != MappingVariant.Default && dataContext is DataContext scopedDataContext
            ? scopedDataContext.EntityMetadataProvider.GetMetadata(typeof(TEntity), scope)
            : metadata;
        return new UpdateBuilder<TEntity>(dataContext, metadata, scope, targetMetadata).UpdateEntityAsync(entity, cancellationToken);
    }

    internal static IEntityMetadata ResolveMetadata<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TEntity>(IDataContext? dataContext, Action<EntityMetadataBuilder<TEntity>>? configEntity)
    {
        EntityMetadataStartup.NoteResolution(typeof(TEntity));
        // Serialize the check-build-configure-publish sequence per entity type (the same lock key
        // the default provider uses), so a fresh mapping is configured exactly once before it is
        // visible and a cache hit never reruns a startup delegate.
        using var publicationLock = EntityMetadataStartup.AcquirePublicationLock(typeof(TEntity), "metadata", MappingVariant.Default);

        if (dataContext is IContextEntityMetadata local)
        {
            var localMetadata = local.FindMetadata(typeof(TEntity));
            if (localMetadata is null && configEntity is not null)
                localMetadata = local.ConfigureMetadata(configEntity);
            if (localMetadata is not null)
            {
                EnsureExpectedFiltersPresent(dataContext, typeof(TEntity), localMetadata);
                return localMetadata;
            }
        }

        // A configured mapping must win over an auto-published junction mapping: the many-to-many
        // resolver publishes the auto-built junction into Metadata so the derived link source can read
        // its columns, but that entry must not shadow an explicit From<TJunction>(cfg).
        if (configEntity is not null && DataContextCache.AutoPublishedJunctionMetadata.ContainsKey(typeof(TEntity)))
        {
            // Build outside the registration gate: the configuration callback is user code and must
            // never run while the process-wide metadata gate is held.
            var configuredBuilder = new EntityMetadataBuilder<TEntity>();
            configEntity(configuredBuilder);
            var configured = EntityMetadataStartup.ApplyToCandidate(configuredBuilder.Build(), typeof(TEntity));

            EnsureExpectedFiltersPresent(dataContext, typeof(TEntity), configured);

            lock (DataContextCache.MetadataRegistrationGate)
            {
                // Revalidate against the current entry: a concurrent writer may have replaced the
                // auto-published junction entry while this thread built its mapping. If so, its
                // mapping wins and the configured build is discarded.
                if (!DataContextCache.AutoPublishedJunctionMetadata.ContainsKey(typeof(TEntity))
                    && DataContextCache.Metadata.TryGetValue(typeof(TEntity), out var raced)
                    && !string.IsNullOrEmpty(raced.TableName))
                {
                    EnsureExpectedFiltersPresent(dataContext, typeof(TEntity), raced);
                    return raced;
                }

                DataContextCache.Metadata[typeof(TEntity)] = configured;
                DataContextCache.AutoPublishedJunctionMetadata.Remove(typeof(TEntity));
            }

            // The auto-published mapping may already have seeded the per-property column-name cache;
            // drop those names so the configured columns are resolved from now on.
            MemberInfoExtensions.ClearColumnNames(typeof(TEntity));
            return configured;
        }

        if (!DataContextCache.Metadata.TryGetValue(typeof(TEntity), out var metadata) || string.IsNullOrEmpty(metadata.TableName))
        {
            // Build outside the registration gate (no user code is invoked under it). A fluent mapping is
            // user code and always runs the builder; a configless resolve uses the generated description
            // when the generator covered the type, falling back to the reflective auto-build otherwise.
            IEntityMetadata built;
            if (configEntity is null && GeneratedEntityMetadata.TryGet(typeof(TEntity), out var generated))
            {
                built = generated();
            }
            else
            {
                var eb = new EntityMetadataBuilder<TEntity>();
                configEntity?.Invoke(eb);
                built = eb.Build();
            }

            // Startup configuration edits the actual candidate after the mapping source built it
            // and before any cache publication, so the first applicable query already sees it.
            built = EntityMetadataStartup.ApplyToCandidate(built, typeof(TEntity));

            EnsureExpectedFiltersPresent(dataContext, typeof(TEntity), built);

            lock (DataContextCache.MetadataRegistrationGate)
            {
                // Revalidate against the current entry: the EF Core bridge (or another thread) may have
                // published a non-empty mapping while this thread built its own. The published entry
                // wins, so a bridged import is not clobbered by an auto-built mapping.
                if (DataContextCache.Metadata.TryGetValue(typeof(TEntity), out var current) && !string.IsNullOrEmpty(current.TableName))
                {
                    EnsureExpectedFiltersPresent(dataContext, typeof(TEntity), current);
                    return current;
                }

                DataContextCache.Metadata[typeof(TEntity)] = built;

                // A configured rebuild is no longer an auto-published junction entry.
                if (configEntity is not null)
                    DataContextCache.AutoPublishedJunctionMetadata.Remove(typeof(TEntity));
            }

            metadata = built;
        }

        EnsureExpectedFiltersPresent(dataContext, typeof(TEntity), metadata);
        return metadata;
    }

    private static void EnsureExpectedFiltersPresent(IDataContext? dataContext, Type entityType, IEntityMetadata metadata)
        => QueryFilterExpectations.EnsureFiltersPresent(dataContext, entityType, metadata.Filters);

    /// <summary>
    /// Resolves the mapping of an entity type known only at run time (used by the table-valued
    /// parameter binder, where the row type is carried as <see cref="Type"/>). A configured mapping
    /// (registered through <c>From&lt;T&gt;(cfg)</c> or any other mapping entry point, and held in
    /// <see cref="DataContextCache.Metadata"/>) is reused; otherwise the metadata is auto-built from
    /// the CLR type and cached in the separate <see cref="DataContextCache.TvpMetadata"/> cache.
    /// <para>
    /// The auto-built result is deliberately <b>not</b> written to the configured metadata cache: a
    /// later fluent registration for the same type must still be able to register, and the next bind
    /// must pick it up.
    /// </para>
    /// </summary>
    /// <param name="dataContext">
    /// The executing context, used to enforce the bridge fail-closed expectation. <see langword="null"/>
    /// (no context known) keeps the existing behavior.
    /// </param>
    /// <param name="entityType">The entity type to resolve.</param>
    /// <returns>The resolved entity metadata.</returns>
    /// <exception cref="InvalidOperationException">The metadata builder for the type could not be created or produced no metadata, a mapping declares a decimal precision/scale whose bound provider type is not decimal or as a partial pair, or the context expects imported filters the resolved metadata no longer carries.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A mapping declares a decimal precision/scale outside the allowed range (precision 1..38, scale 0..precision); propagated unwrapped from the reflected auto-build.</exception>
    internal static IEntityMetadata ResolveMetadata(IDataContext? dataContext, Type entityType)
    {
        ArgumentNullException.ThrowIfNull(entityType);
        EntityMetadataStartup.NoteResolution(entityType);
        using var publicationLock = EntityMetadataStartup.AcquirePublicationLock(entityType, "tvp", MappingVariant.Default);

        if (dataContext is IContextEntityMetadata local && local.FindMetadata(entityType) is { } localMetadata)
        {
            QueryFilterExpectations.EnsureFiltersPresent(dataContext, entityType, localMetadata.Filters);
            return localMetadata;
        }

        // A configured mapping always wins, whether it was registered before or after an auto bind.
        if (DataContextCache.Metadata.TryGetValue(entityType, out var metadata) && !string.IsNullOrEmpty(metadata.TableName))
        {
            QueryFilterExpectations.EnsureFiltersPresent(dataContext, entityType, metadata.Filters);
            return metadata;
        }

        // The auto path keeps a private cache so it never shadows a later configured registration.
        if (DataContextCache.TvpMetadata.TryGetValue(entityType, out var autoMetadata))
        {
            QueryFilterExpectations.EnsureFiltersPresent(dataContext, entityType, autoMetadata.Filters);
            return autoMetadata;
        }

        if (GeneratedEntityMetadata.TryGet(entityType, out var generated))
        {
            var generatedMetadata = EntityMetadataStartup.ApplyToCandidate(generated(), entityType);
            QueryFilterExpectations.EnsureFiltersPresent(dataContext, entityType, generatedMetadata.Filters);
            DataContextCache.TvpMetadata[entityType] = generatedMetadata;
            return generatedMetadata;
        }

        var builderType = typeof(EntityMetadataBuilder<>).MakeGenericType(entityType);
        var builder = Activator.CreateInstance(builderType)
            ?? throw new InvalidOperationException($"Cannot create an entity metadata builder for {entityType.Name}.");
        var build = builderType.GetMethod(nameof(EntityMetadataBuilder<object>.Build), Type.EmptyTypes)
            ?? throw new InvalidOperationException($"The entity metadata builder for {entityType.Name} has no parameterless Build method.");

        // DoNotWrapExceptions keeps a mapping error (for example an out-of-range decimal precision)
        // observable as its own type instead of a TargetInvocationException, so the reflected auto-build
        // path reports exactly the same failure as the strongly typed one.
        metadata = build.Invoke(builder, BindingFlags.DoNotWrapExceptions, null, null, null) as IEntityMetadata
            ?? throw new InvalidOperationException($"Building entity metadata for {entityType.Name} returned no metadata.");

        metadata = EntityMetadataStartup.ApplyToCandidate(metadata, entityType);

        // Fail closed before the auto-built (filterless) metadata is cached or returned.
        QueryFilterExpectations.EnsureFiltersPresent(dataContext, entityType, metadata.Filters);

        DataContextCache.TvpMetadata[entityType] = metadata;
        return metadata;
    }

    /// <summary>
    /// Starts a <c>DELETE</c> over the mapping of <typeparamref name="TEntity"/> and returns its fluent
    /// builder. The type's metadata is resolved lazily and cached per process, exactly like
    /// <c>From&lt;T&gt;()</c>; <paramref name="configEntity"/> therefore runs only on the first call for
    /// <typeparamref name="TEntity"/>.
    /// </summary>
    /// <typeparam name="TEntity">The mapped entity type whose rows are deleted.</typeparam>
    /// <param name="dataContext">The context to execute against.</param>
    /// <param name="configEntity">Optional mapping configuration, run only when the type is first mapped.</param>
    /// <param name="variant">The target mapping variant, or <see langword="null"/> for normal variant resolution.</param>
    /// <returns>A builder for the delete.</returns>
    public static DeleteBuilder<TEntity> CreateDeleteBuilder<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TEntity>(this IDataContext dataContext, Action<EntityMetadataBuilder<TEntity>>? configEntity = null, MappingVariant? variant = null)
    {
        ArgumentNullException.ThrowIfNull(dataContext);
        var metadata = ResolveMetadata(dataContext, configEntity);
        var scope = ResolveMutationVariant<TEntity>(dataContext, variant);
        var targetMetadata = scope != MappingVariant.Default && dataContext is DataContext scopedDataContext
            ? scopedDataContext.EntityMetadataProvider.GetMetadata(typeof(TEntity), scope)
            : metadata;
        return new(dataContext, metadata, scope, targetMetadata);
    }

    /// <inheritdoc cref="CreateDeleteBuilder{TEntity}(IDataContext, Action{EntityMetadataBuilder{TEntity}}?, MappingVariant?)"/>
    // Preserve the original factory signature for compiled callers.
    public static DeleteBuilder<TEntity> CreateDeleteBuilder<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TEntity>(this IDataContext dataContext, Action<EntityMetadataBuilder<TEntity>>? configEntity)
        => dataContext.CreateDeleteBuilder(configEntity, variant: null);

    /// <inheritdoc cref="CreateDeleteBuilder{TEntity}(IDataContext, Action{EntityMetadataBuilder{TEntity}}?, MappingVariant?)"/>
    [OverloadResolutionPriority(-1)]
    public static DeleteBuilder<TEntity> CreateDeleteBuilder<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TEntity>(this IDataContext dataContext, MappingVariant variant)
        => dataContext.CreateDeleteBuilder<TEntity>(configEntity: null, variant: variant);

    /// <summary>
    /// Deletes the row identified by the declared key of <paramref name="entity"/> in one command
    /// (<c>DELETE FROM ... WHERE &lt;pk&gt; = @p</c>), using the mapping's <c>[Key]</c>/<c>.Key()</c>.
    /// </summary>
    /// <typeparam name="TEntity">The mapped entity type.</typeparam>
    /// <param name="dataContext">The context to execute against.</param>
    /// <param name="entity">The entity whose key identifies the row to delete.</param>
    /// <returns>The number of deleted rows (0 or 1).</returns>
    /// <exception cref="InvalidOperationException">The entity type declares no key.</exception>
    public static int Delete<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TEntity>(this IDataContext dataContext, TEntity entity)
    {
        ArgumentNullException.ThrowIfNull(dataContext);
        ArgumentNullException.ThrowIfNull(entity);

        var metadata = ResolveMetadata<TEntity>(dataContext, null);
        var scope = dataContext is DataContext scopedContext
            ? scopedContext.EntityVariantResolver.Resolve(typeof(TEntity), entity!)
            : MappingVariant.Default;
        var targetMetadata = scope != MappingVariant.Default && dataContext is DataContext scopedDataContext
            ? scopedDataContext.EntityMetadataProvider.GetMetadata(typeof(TEntity), scope)
            : metadata;
        return new DeleteBuilder<TEntity>(dataContext, metadata, scope, targetMetadata).DeleteEntity(entity);
    }

    /// <summary>
    /// Asynchronously deletes the row identified by the declared key of <paramref name="entity"/> in one
    /// command, using the mapping's <c>[Key]</c>/<c>.Key()</c>.
    /// </summary>
    /// <typeparam name="TEntity">The mapped entity type.</typeparam>
    /// <param name="dataContext">The context to execute against.</param>
    /// <param name="entity">The entity whose key identifies the row to delete.</param>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>A task producing the number of deleted rows (0 or 1).</returns>
    /// <exception cref="InvalidOperationException">The entity type declares no key.</exception>
    public static Task<int> DeleteAsync<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TEntity>(this IDataContext dataContext, TEntity entity, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dataContext);
        ArgumentNullException.ThrowIfNull(entity);

        var metadata = ResolveMetadata<TEntity>(dataContext, null);
        var scope = dataContext is DataContext scopedContext
            ? scopedContext.EntityVariantResolver.Resolve(typeof(TEntity), entity!)
            : MappingVariant.Default;
        var targetMetadata = scope != MappingVariant.Default && dataContext is DataContext scopedDataContext
            ? scopedDataContext.EntityMetadataProvider.GetMetadata(typeof(TEntity), scope)
            : metadata;
        return new DeleteBuilder<TEntity>(dataContext, metadata, scope, targetMetadata).DeleteEntityAsync(entity, cancellationToken);
    }

    /// <summary>
    /// Deletes every row of the first table of a join that matches the join — a native multi-table
    /// <c>DELETE</c>. The join condition (and any <c>Where</c> added to the joined builder) selects the
    /// rows to remove. Only INNER <c>Join</c> joins are supported; outer/cross joins are rejected because
    /// they change which rows are deleted. PostgreSQL renders <c>DELETE ... USING</c>; SQL Server, MySQL
    /// and MariaDB render <c>DELETE &lt;alias&gt; FROM ... JOIN</c>. SQLite, ClickHouse and the in-memory
    /// provider throw <see cref="NotSupportedException"/>.
    /// </summary>
    /// <typeparam name="T1">The target entity type whose rows are deleted (the first table).</typeparam>
    /// <typeparam name="T2">The joined entity type.</typeparam>
    /// <param name="query">The joined query selecting the rows to delete.</param>
    /// <returns>The number of deleted rows, as reported by the provider.</returns>
    /// <exception cref="NotSupportedException">The provider has no native multi-table <c>DELETE</c> (SQLite, ClickHouse, in-memory), or a join is not an INNER <c>Join</c>.</exception>
    public static int Delete<T1, T2>(this JoinedEntityBuilder<T1, T2> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return ExecuteDeleteJoin(query.DataProvider, new DeleteJoinCommand(typeof(T1), PrepareDeleteJoinSource(query)));
    }

    /// <summary>Asynchronously deletes the rows of the first table matching the join. See <see cref="Delete{T1, T2}(JoinedEntityBuilder{T1, T2})"/> for the full contract.</summary>
    /// <typeparam name="T1">The target entity type whose rows are deleted.</typeparam>
    /// <typeparam name="T2">The joined entity type.</typeparam>
    /// <param name="query">The joined query selecting the rows to delete.</param>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>A task producing the number of deleted rows.</returns>
    /// <exception cref="NotSupportedException">The provider has no native multi-table <c>DELETE</c>, or a join is not an INNER <c>Join</c>.</exception>
    public static Task<int> DeleteAsync<T1, T2>(this JoinedEntityBuilder<T1, T2> query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        return ExecuteDeleteJoinAsync(query.DataProvider, new DeleteJoinCommand(typeof(T1), PrepareDeleteJoinSource(query)), cancellationToken);
    }

    /// <summary>Renders the multi-table <c>DELETE</c> the joined query would execute, without executing it. See <see cref="Delete{T1, T2}(JoinedEntityBuilder{T1, T2})"/> for the full contract.</summary>
    /// <typeparam name="T1">The target entity type whose rows are deleted.</typeparam>
    /// <typeparam name="T2">The joined entity type.</typeparam>
    /// <param name="query">The joined query selecting the rows to delete.</param>
    /// <returns>The rendered SQL text.</returns>
    /// <exception cref="NotSupportedException">The provider has no native multi-table <c>DELETE</c>, or a join is not an INNER <c>Join</c>.</exception>
    public static string ToSql<T1, T2>(this JoinedEntityBuilder<T1, T2> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return RenderDeleteJoin(query.DataProvider, new DeleteJoinCommand(typeof(T1), PrepareDeleteJoinSource(query)));
    }

    /// <summary>Deletes every row of the first table of a three-table join that matches the join. See <see cref="Delete{T1, T2}(JoinedEntityBuilder{T1, T2})"/> for the full contract.</summary>
    /// <typeparam name="T1">The target entity type whose rows are deleted.</typeparam>
    /// <typeparam name="T2">The second joined entity type.</typeparam>
    /// <typeparam name="T3">The third joined entity type.</typeparam>
    /// <param name="query">The joined query selecting the rows to delete.</param>
    /// <returns>The number of deleted rows.</returns>
    /// <exception cref="NotSupportedException">The provider has no native multi-table <c>DELETE</c>, or a join is not an INNER <c>Join</c>.</exception>
    public static int Delete<T1, T2, T3>(this JoinedEntityBuilder<T1, T2, T3> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return ExecuteDeleteJoin(query.DataProvider, new DeleteJoinCommand(typeof(T1), PrepareDeleteJoinSource(query)));
    }

    /// <summary>Asynchronously deletes the rows of the first table of a three-table join that matches the join. See <see cref="Delete{T1, T2}(JoinedEntityBuilder{T1, T2})"/> for the full contract.</summary>
    /// <typeparam name="T1">The target entity type whose rows are deleted.</typeparam>
    /// <typeparam name="T2">The second joined entity type.</typeparam>
    /// <typeparam name="T3">The third joined entity type.</typeparam>
    /// <param name="query">The joined query selecting the rows to delete.</param>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>A task producing the number of deleted rows.</returns>
    /// <exception cref="NotSupportedException">The provider has no native multi-table <c>DELETE</c>, or a join is not an INNER <c>Join</c>.</exception>
    public static Task<int> DeleteAsync<T1, T2, T3>(this JoinedEntityBuilder<T1, T2, T3> query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        return ExecuteDeleteJoinAsync(query.DataProvider, new DeleteJoinCommand(typeof(T1), PrepareDeleteJoinSource(query)), cancellationToken);
    }

    /// <summary>Renders the multi-table <c>DELETE</c> a three-table join would execute. See <see cref="Delete{T1, T2}(JoinedEntityBuilder{T1, T2})"/> for the full contract.</summary>
    /// <typeparam name="T1">The target entity type whose rows are deleted.</typeparam>
    /// <typeparam name="T2">The second joined entity type.</typeparam>
    /// <typeparam name="T3">The third joined entity type.</typeparam>
    /// <param name="query">The joined query selecting the rows to delete.</param>
    /// <returns>The rendered SQL text.</returns>
    /// <exception cref="NotSupportedException">The provider has no native multi-table <c>DELETE</c>, or a join is not an INNER <c>Join</c>.</exception>
    public static string ToSql<T1, T2, T3>(this JoinedEntityBuilder<T1, T2, T3> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return RenderDeleteJoin(query.DataProvider, new DeleteJoinCommand(typeof(T1), PrepareDeleteJoinSource(query)));
    }

    /// <summary>Deletes every row of the first table of a four-table join that matches the join. See <see cref="Delete{T1, T2}(JoinedEntityBuilder{T1, T2})"/> for the full contract.</summary>
    /// <typeparam name="T1">The target entity type whose rows are deleted.</typeparam>
    /// <typeparam name="T2">The second joined entity type.</typeparam>
    /// <typeparam name="T3">The third joined entity type.</typeparam>
    /// <typeparam name="T4">The fourth joined entity type.</typeparam>
    /// <param name="query">The joined query selecting the rows to delete.</param>
    /// <returns>The number of deleted rows.</returns>
    /// <exception cref="NotSupportedException">The provider has no native multi-table <c>DELETE</c>, or a join is not an INNER <c>Join</c>.</exception>
    public static int Delete<T1, T2, T3, T4>(this JoinedEntityBuilder<T1, T2, T3, T4> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return ExecuteDeleteJoin(query.DataProvider, new DeleteJoinCommand(typeof(T1), PrepareDeleteJoinSource(query)));
    }

    /// <summary>Asynchronously deletes the rows of the first table of a four-table join that matches the join. See <see cref="Delete{T1, T2}(JoinedEntityBuilder{T1, T2})"/> for the full contract.</summary>
    /// <typeparam name="T1">The target entity type whose rows are deleted.</typeparam>
    /// <typeparam name="T2">The second joined entity type.</typeparam>
    /// <typeparam name="T3">The third joined entity type.</typeparam>
    /// <typeparam name="T4">The fourth joined entity type.</typeparam>
    /// <param name="query">The joined query selecting the rows to delete.</param>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>A task producing the number of deleted rows.</returns>
    /// <exception cref="NotSupportedException">The provider has no native multi-table <c>DELETE</c>, or a join is not an INNER <c>Join</c>.</exception>
    public static Task<int> DeleteAsync<T1, T2, T3, T4>(this JoinedEntityBuilder<T1, T2, T3, T4> query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        return ExecuteDeleteJoinAsync(query.DataProvider, new DeleteJoinCommand(typeof(T1), PrepareDeleteJoinSource(query)), cancellationToken);
    }

    /// <summary>Renders the multi-table <c>DELETE</c> a four-table join would execute. See <see cref="Delete{T1, T2}(JoinedEntityBuilder{T1, T2})"/> for the full contract.</summary>
    /// <typeparam name="T1">The target entity type whose rows are deleted.</typeparam>
    /// <typeparam name="T2">The second joined entity type.</typeparam>
    /// <typeparam name="T3">The third joined entity type.</typeparam>
    /// <typeparam name="T4">The fourth joined entity type.</typeparam>
    /// <param name="query">The joined query selecting the rows to delete.</param>
    /// <returns>The rendered SQL text.</returns>
    /// <exception cref="NotSupportedException">The provider has no native multi-table <c>DELETE</c>, or a join is not an INNER <c>Join</c>.</exception>
    public static string ToSql<T1, T2, T3, T4>(this JoinedEntityBuilder<T1, T2, T3, T4> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return RenderDeleteJoin(query.DataProvider, new DeleteJoinCommand(typeof(T1), PrepareDeleteJoinSource(query)));
    }

    /// <summary>Deletes every row of the first table of a five-table join that matches the join. See <see cref="Delete{T1, T2}(JoinedEntityBuilder{T1, T2})"/> for the full contract.</summary>
    /// <typeparam name="T1">The target entity type whose rows are deleted.</typeparam>
    /// <typeparam name="T2">The second joined entity type.</typeparam>
    /// <typeparam name="T3">The third joined entity type.</typeparam>
    /// <typeparam name="T4">The fourth joined entity type.</typeparam>
    /// <typeparam name="T5">The fifth joined entity type.</typeparam>
    /// <param name="query">The joined query selecting the rows to delete.</param>
    /// <returns>The number of deleted rows.</returns>
    /// <exception cref="NotSupportedException">The provider has no native multi-table <c>DELETE</c>, or a join is not an INNER <c>Join</c>.</exception>
    public static int Delete<T1, T2, T3, T4, T5>(this JoinedEntityBuilder<T1, T2, T3, T4, T5> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return ExecuteDeleteJoin(query.DataProvider, new DeleteJoinCommand(typeof(T1), PrepareDeleteJoinSource(query)));
    }

    /// <summary>Asynchronously deletes the rows of the first table of a five-table join that matches the join. See <see cref="Delete{T1, T2}(JoinedEntityBuilder{T1, T2})"/> for the full contract.</summary>
    /// <typeparam name="T1">The target entity type whose rows are deleted.</typeparam>
    /// <typeparam name="T2">The second joined entity type.</typeparam>
    /// <typeparam name="T3">The third joined entity type.</typeparam>
    /// <typeparam name="T4">The fourth joined entity type.</typeparam>
    /// <typeparam name="T5">The fifth joined entity type.</typeparam>
    /// <param name="query">The joined query selecting the rows to delete.</param>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>A task producing the number of deleted rows.</returns>
    /// <exception cref="NotSupportedException">The provider has no native multi-table <c>DELETE</c>, or a join is not an INNER <c>Join</c>.</exception>
    public static Task<int> DeleteAsync<T1, T2, T3, T4, T5>(this JoinedEntityBuilder<T1, T2, T3, T4, T5> query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        return ExecuteDeleteJoinAsync(query.DataProvider, new DeleteJoinCommand(typeof(T1), PrepareDeleteJoinSource(query)), cancellationToken);
    }

    /// <summary>Renders the multi-table <c>DELETE</c> a five-table join would execute. See <see cref="Delete{T1, T2}(JoinedEntityBuilder{T1, T2})"/> for the full contract.</summary>
    /// <typeparam name="T1">The target entity type whose rows are deleted.</typeparam>
    /// <typeparam name="T2">The second joined entity type.</typeparam>
    /// <typeparam name="T3">The third joined entity type.</typeparam>
    /// <typeparam name="T4">The fourth joined entity type.</typeparam>
    /// <typeparam name="T5">The fifth joined entity type.</typeparam>
    /// <param name="query">The joined query selecting the rows to delete.</param>
    /// <returns>The rendered SQL text.</returns>
    /// <exception cref="NotSupportedException">The provider has no native multi-table <c>DELETE</c>, or a join is not an INNER <c>Join</c>.</exception>
    public static string ToSql<T1, T2, T3, T4, T5>(this JoinedEntityBuilder<T1, T2, T3, T4, T5> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return RenderDeleteJoin(query.DataProvider, new DeleteJoinCommand(typeof(T1), PrepareDeleteJoinSource(query)));
    }

    /// <summary>Deletes every row of the first table of a six-table join that matches the join. See <see cref="Delete{T1, T2}(JoinedEntityBuilder{T1, T2})"/> for the full contract.</summary>
    /// <typeparam name="T1">The target entity type whose rows are deleted.</typeparam>
    /// <typeparam name="T2">The second joined entity type.</typeparam>
    /// <typeparam name="T3">The third joined entity type.</typeparam>
    /// <typeparam name="T4">The fourth joined entity type.</typeparam>
    /// <typeparam name="T5">The fifth joined entity type.</typeparam>
    /// <typeparam name="T6">The sixth joined entity type.</typeparam>
    /// <param name="query">The joined query selecting the rows to delete.</param>
    /// <returns>The number of deleted rows.</returns>
    /// <exception cref="NotSupportedException">The provider has no native multi-table <c>DELETE</c>, or a join is not an INNER <c>Join</c>.</exception>
    public static int Delete<T1, T2, T3, T4, T5, T6>(this JoinedEntityBuilder<T1, T2, T3, T4, T5, T6> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return ExecuteDeleteJoin(query.DataProvider, new DeleteJoinCommand(typeof(T1), PrepareDeleteJoinSource(query)));
    }

    /// <summary>Asynchronously deletes the rows of the first table of a six-table join that matches the join. See <see cref="Delete{T1, T2}(JoinedEntityBuilder{T1, T2})"/> for the full contract.</summary>
    /// <typeparam name="T1">The target entity type whose rows are deleted.</typeparam>
    /// <typeparam name="T2">The second joined entity type.</typeparam>
    /// <typeparam name="T3">The third joined entity type.</typeparam>
    /// <typeparam name="T4">The fourth joined entity type.</typeparam>
    /// <typeparam name="T5">The fifth joined entity type.</typeparam>
    /// <typeparam name="T6">The sixth joined entity type.</typeparam>
    /// <param name="query">The joined query selecting the rows to delete.</param>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>A task producing the number of deleted rows.</returns>
    /// <exception cref="NotSupportedException">The provider has no native multi-table <c>DELETE</c>, or a join is not an INNER <c>Join</c>.</exception>
    public static Task<int> DeleteAsync<T1, T2, T3, T4, T5, T6>(this JoinedEntityBuilder<T1, T2, T3, T4, T5, T6> query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        return ExecuteDeleteJoinAsync(query.DataProvider, new DeleteJoinCommand(typeof(T1), PrepareDeleteJoinSource(query)), cancellationToken);
    }

    /// <summary>Renders the multi-table <c>DELETE</c> a six-table join would execute. See <see cref="Delete{T1, T2}(JoinedEntityBuilder{T1, T2})"/> for the full contract.</summary>
    /// <typeparam name="T1">The target entity type whose rows are deleted.</typeparam>
    /// <typeparam name="T2">The second joined entity type.</typeparam>
    /// <typeparam name="T3">The third joined entity type.</typeparam>
    /// <typeparam name="T4">The fourth joined entity type.</typeparam>
    /// <typeparam name="T5">The fifth joined entity type.</typeparam>
    /// <typeparam name="T6">The sixth joined entity type.</typeparam>
    /// <param name="query">The joined query selecting the rows to delete.</param>
    /// <returns>The rendered SQL text.</returns>
    /// <exception cref="NotSupportedException">The provider has no native multi-table <c>DELETE</c>, or a join is not an INNER <c>Join</c>.</exception>
    public static string ToSql<T1, T2, T3, T4, T5, T6>(this JoinedEntityBuilder<T1, T2, T3, T4, T5, T6> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return RenderDeleteJoin(query.DataProvider, new DeleteJoinCommand(typeof(T1), PrepareDeleteJoinSource(query)));
    }

    /// <summary>Deletes every row of the first table of a seven-table join that matches the join. See <see cref="Delete{T1, T2}(JoinedEntityBuilder{T1, T2})"/> for the full contract.</summary>
    /// <typeparam name="T1">The target entity type whose rows are deleted.</typeparam>
    /// <typeparam name="T2">The second joined entity type.</typeparam>
    /// <typeparam name="T3">The third joined entity type.</typeparam>
    /// <typeparam name="T4">The fourth joined entity type.</typeparam>
    /// <typeparam name="T5">The fifth joined entity type.</typeparam>
    /// <typeparam name="T6">The sixth joined entity type.</typeparam>
    /// <typeparam name="T7">The seventh joined entity type.</typeparam>
    /// <param name="query">The joined query selecting the rows to delete.</param>
    /// <returns>The number of deleted rows.</returns>
    /// <exception cref="NotSupportedException">The provider has no native multi-table <c>DELETE</c>, or a join is not an INNER <c>Join</c>.</exception>
    public static int Delete<T1, T2, T3, T4, T5, T6, T7>(this JoinedEntityBuilder<T1, T2, T3, T4, T5, T6, T7> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return ExecuteDeleteJoin(query.DataProvider, new DeleteJoinCommand(typeof(T1), PrepareDeleteJoinSource(query)));
    }

    /// <summary>Asynchronously deletes the rows of the first table of a seven-table join that matches the join. See <see cref="Delete{T1, T2}(JoinedEntityBuilder{T1, T2})"/> for the full contract.</summary>
    /// <typeparam name="T1">The target entity type whose rows are deleted.</typeparam>
    /// <typeparam name="T2">The second joined entity type.</typeparam>
    /// <typeparam name="T3">The third joined entity type.</typeparam>
    /// <typeparam name="T4">The fourth joined entity type.</typeparam>
    /// <typeparam name="T5">The fifth joined entity type.</typeparam>
    /// <typeparam name="T6">The sixth joined entity type.</typeparam>
    /// <typeparam name="T7">The seventh joined entity type.</typeparam>
    /// <param name="query">The joined query selecting the rows to delete.</param>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>A task producing the number of deleted rows.</returns>
    /// <exception cref="NotSupportedException">The provider has no native multi-table <c>DELETE</c>, or a join is not an INNER <c>Join</c>.</exception>
    public static Task<int> DeleteAsync<T1, T2, T3, T4, T5, T6, T7>(this JoinedEntityBuilder<T1, T2, T3, T4, T5, T6, T7> query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        return ExecuteDeleteJoinAsync(query.DataProvider, new DeleteJoinCommand(typeof(T1), PrepareDeleteJoinSource(query)), cancellationToken);
    }

    /// <summary>Renders the multi-table <c>DELETE</c> a seven-table join would execute. See <see cref="Delete{T1, T2}(JoinedEntityBuilder{T1, T2})"/> for the full contract.</summary>
    /// <typeparam name="T1">The target entity type whose rows are deleted.</typeparam>
    /// <typeparam name="T2">The second joined entity type.</typeparam>
    /// <typeparam name="T3">The third joined entity type.</typeparam>
    /// <typeparam name="T4">The fourth joined entity type.</typeparam>
    /// <typeparam name="T5">The fifth joined entity type.</typeparam>
    /// <typeparam name="T6">The sixth joined entity type.</typeparam>
    /// <typeparam name="T7">The seventh joined entity type.</typeparam>
    /// <param name="query">The joined query selecting the rows to delete.</param>
    /// <returns>The rendered SQL text.</returns>
    /// <exception cref="NotSupportedException">The provider has no native multi-table <c>DELETE</c>, or a join is not an INNER <c>Join</c>.</exception>
    public static string ToSql<T1, T2, T3, T4, T5, T6, T7>(this JoinedEntityBuilder<T1, T2, T3, T4, T5, T6, T7> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return RenderDeleteJoin(query.DataProvider, new DeleteJoinCommand(typeof(T1), PrepareDeleteJoinSource(query)));
    }

    /// <summary>Deletes every row of the first table of an eight-table join that matches the join. See <see cref="Delete{T1, T2}(JoinedEntityBuilder{T1, T2})"/> for the full contract.</summary>
    /// <typeparam name="T1">The target entity type whose rows are deleted.</typeparam>
    /// <typeparam name="T2">The second joined entity type.</typeparam>
    /// <typeparam name="T3">The third joined entity type.</typeparam>
    /// <typeparam name="T4">The fourth joined entity type.</typeparam>
    /// <typeparam name="T5">The fifth joined entity type.</typeparam>
    /// <typeparam name="T6">The sixth joined entity type.</typeparam>
    /// <typeparam name="T7">The seventh joined entity type.</typeparam>
    /// <typeparam name="T8">The eighth joined entity type.</typeparam>
    /// <param name="query">The joined query selecting the rows to delete.</param>
    /// <returns>The number of deleted rows.</returns>
    /// <exception cref="NotSupportedException">The provider has no native multi-table <c>DELETE</c>, or a join is not an INNER <c>Join</c>.</exception>
    public static int Delete<T1, T2, T3, T4, T5, T6, T7, T8>(this JoinedEntityBuilder<T1, T2, T3, T4, T5, T6, T7, T8> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return ExecuteDeleteJoin(query.DataProvider, new DeleteJoinCommand(typeof(T1), PrepareDeleteJoinSource(query)));
    }

    /// <summary>Asynchronously deletes the rows of the first table of an eight-table join that matches the join. See <see cref="Delete{T1, T2}(JoinedEntityBuilder{T1, T2})"/> for the full contract.</summary>
    /// <typeparam name="T1">The target entity type whose rows are deleted.</typeparam>
    /// <typeparam name="T2">The second joined entity type.</typeparam>
    /// <typeparam name="T3">The third joined entity type.</typeparam>
    /// <typeparam name="T4">The fourth joined entity type.</typeparam>
    /// <typeparam name="T5">The fifth joined entity type.</typeparam>
    /// <typeparam name="T6">The sixth joined entity type.</typeparam>
    /// <typeparam name="T7">The seventh joined entity type.</typeparam>
    /// <typeparam name="T8">The eighth joined entity type.</typeparam>
    /// <param name="query">The joined query selecting the rows to delete.</param>
    /// <param name="cancellationToken">Cancels execution.</param>
    /// <returns>A task producing the number of deleted rows.</returns>
    /// <exception cref="NotSupportedException">The provider has no native multi-table <c>DELETE</c>, or a join is not an INNER <c>Join</c>.</exception>
    public static Task<int> DeleteAsync<T1, T2, T3, T4, T5, T6, T7, T8>(this JoinedEntityBuilder<T1, T2, T3, T4, T5, T6, T7, T8> query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        return ExecuteDeleteJoinAsync(query.DataProvider, new DeleteJoinCommand(typeof(T1), PrepareDeleteJoinSource(query)), cancellationToken);
    }

    /// <summary>Renders the multi-table <c>DELETE</c> an eight-table join would execute. See <see cref="Delete{T1, T2}(JoinedEntityBuilder{T1, T2})"/> for the full contract.</summary>
    /// <typeparam name="T1">The target entity type whose rows are deleted.</typeparam>
    /// <typeparam name="T2">The second joined entity type.</typeparam>
    /// <typeparam name="T3">The third joined entity type.</typeparam>
    /// <typeparam name="T4">The fourth joined entity type.</typeparam>
    /// <typeparam name="T5">The fifth joined entity type.</typeparam>
    /// <typeparam name="T6">The sixth joined entity type.</typeparam>
    /// <typeparam name="T7">The seventh joined entity type.</typeparam>
    /// <typeparam name="T8">The eighth joined entity type.</typeparam>
    /// <param name="query">The joined query selecting the rows to delete.</param>
    /// <returns>The rendered SQL text.</returns>
    /// <exception cref="NotSupportedException">The provider has no native multi-table <c>DELETE</c>, or a join is not an INNER <c>Join</c>.</exception>
    public static string ToSql<T1, T2, T3, T4, T5, T6, T7, T8>(this JoinedEntityBuilder<T1, T2, T3, T4, T5, T6, T7, T8> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return RenderDeleteJoin(query.DataProvider, new DeleteJoinCommand(typeof(T1), PrepareDeleteJoinSource(query)));
    }

    /// <summary>
    /// Starts a multi-table <c>UPDATE</c> over the join of <paramref name="query"/>: the target is the
    /// first table of the chain and the <c>SET</c> values may read the joined tables. Only INNER
    /// <c>Join</c> joins are supported; outer/cross joins are rejected because folding the join conditions
    /// into the filter would change which rows are updated. PostgreSQL and SQLite render
    /// <c>UPDATE ... FROM</c>; SQL Server renders <c>UPDATE &lt;alias&gt; ... FROM ... JOIN</c>;
    /// MySQL/MariaDB render <c>UPDATE ... JOIN ... SET</c>. ClickHouse and the in-memory provider reject it.
    /// </summary>
    /// <typeparam name="T1">The target entity type whose rows are updated (the first table).</typeparam>
    /// <typeparam name="T2">The joined entity type.</typeparam>
    /// <param name="query">The joined query selecting the rows to update.</param>
    /// <returns>A builder for the assignments and the filter.</returns>
    public static UpdateJoinBuilder<Projection<T1, T2>> CreateUpdateJoinBuilder<T1, T2>(this JoinedEntityBuilder<T1, T2> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return new UpdateJoinBuilder<Projection<T1, T2>>(query, typeof(T1));
    }

    /// <summary>Starts a multi-table <c>UPDATE</c> over a three-table join. See <see cref="CreateUpdateJoinBuilder{T1, T2}(JoinedEntityBuilder{T1, T2})"/> for the full contract.</summary>
    /// <typeparam name="T1">The target entity type whose rows are updated.</typeparam>
    /// <typeparam name="T2">The second joined entity type.</typeparam>
    /// <typeparam name="T3">The third joined entity type.</typeparam>
    /// <param name="query">The joined query selecting the rows to update.</param>
    /// <returns>A builder for the assignments and the filter.</returns>
    public static UpdateJoinBuilder<Projection<T1, T2, T3>> CreateUpdateJoinBuilder<T1, T2, T3>(this JoinedEntityBuilder<T1, T2, T3> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return new UpdateJoinBuilder<Projection<T1, T2, T3>>(query, typeof(T1));
    }

    /// <summary>Starts a multi-table <c>UPDATE</c> over a four-table join. See <see cref="CreateUpdateJoinBuilder{T1, T2}(JoinedEntityBuilder{T1, T2})"/> for the full contract.</summary>
    /// <typeparam name="T1">The target entity type whose rows are updated.</typeparam>
    /// <typeparam name="T2">The second joined entity type.</typeparam>
    /// <typeparam name="T3">The third joined entity type.</typeparam>
    /// <typeparam name="T4">The fourth joined entity type.</typeparam>
    /// <param name="query">The joined query selecting the rows to update.</param>
    /// <returns>A builder for the assignments and the filter.</returns>
    public static UpdateJoinBuilder<Projection<T1, T2, T3, T4>> CreateUpdateJoinBuilder<T1, T2, T3, T4>(this JoinedEntityBuilder<T1, T2, T3, T4> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return new UpdateJoinBuilder<Projection<T1, T2, T3, T4>>(query, typeof(T1));
    }

    /// <summary>Starts a multi-table <c>UPDATE</c> over a five-table join. See <see cref="CreateUpdateJoinBuilder{T1, T2}(JoinedEntityBuilder{T1, T2})"/> for the full contract.</summary>
    /// <typeparam name="T1">The target entity type whose rows are updated.</typeparam>
    /// <typeparam name="T2">The second joined entity type.</typeparam>
    /// <typeparam name="T3">The third joined entity type.</typeparam>
    /// <typeparam name="T4">The fourth joined entity type.</typeparam>
    /// <typeparam name="T5">The fifth joined entity type.</typeparam>
    /// <param name="query">The joined query selecting the rows to update.</param>
    /// <returns>A builder for the assignments and the filter.</returns>
    public static UpdateJoinBuilder<Projection<T1, T2, T3, T4, T5>> CreateUpdateJoinBuilder<T1, T2, T3, T4, T5>(this JoinedEntityBuilder<T1, T2, T3, T4, T5> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return new UpdateJoinBuilder<Projection<T1, T2, T3, T4, T5>>(query, typeof(T1));
    }

    /// <summary>Starts a multi-table <c>UPDATE</c> over a six-table join. See <see cref="CreateUpdateJoinBuilder{T1, T2}(JoinedEntityBuilder{T1, T2})"/> for the full contract.</summary>
    /// <typeparam name="T1">The target entity type whose rows are updated.</typeparam>
    /// <typeparam name="T2">The second joined entity type.</typeparam>
    /// <typeparam name="T3">The third joined entity type.</typeparam>
    /// <typeparam name="T4">The fourth joined entity type.</typeparam>
    /// <typeparam name="T5">The fifth joined entity type.</typeparam>
    /// <typeparam name="T6">The sixth joined entity type.</typeparam>
    /// <param name="query">The joined query selecting the rows to update.</param>
    /// <returns>A builder for the assignments and the filter.</returns>
    public static UpdateJoinBuilder<Projection<T1, T2, T3, T4, T5, T6>> CreateUpdateJoinBuilder<T1, T2, T3, T4, T5, T6>(this JoinedEntityBuilder<T1, T2, T3, T4, T5, T6> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return new UpdateJoinBuilder<Projection<T1, T2, T3, T4, T5, T6>>(query, typeof(T1));
    }

    /// <summary>Starts a multi-table <c>UPDATE</c> over a seven-table join. See <see cref="CreateUpdateJoinBuilder{T1, T2}(JoinedEntityBuilder{T1, T2})"/> for the full contract.</summary>
    /// <typeparam name="T1">The target entity type whose rows are updated.</typeparam>
    /// <typeparam name="T2">The second joined entity type.</typeparam>
    /// <typeparam name="T3">The third joined entity type.</typeparam>
    /// <typeparam name="T4">The fourth joined entity type.</typeparam>
    /// <typeparam name="T5">The fifth joined entity type.</typeparam>
    /// <typeparam name="T6">The sixth joined entity type.</typeparam>
    /// <typeparam name="T7">The seventh joined entity type.</typeparam>
    /// <param name="query">The joined query selecting the rows to update.</param>
    /// <returns>A builder for the assignments and the filter.</returns>
    public static UpdateJoinBuilder<Projection<T1, T2, T3, T4, T5, T6, T7>> CreateUpdateJoinBuilder<T1, T2, T3, T4, T5, T6, T7>(this JoinedEntityBuilder<T1, T2, T3, T4, T5, T6, T7> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return new UpdateJoinBuilder<Projection<T1, T2, T3, T4, T5, T6, T7>>(query, typeof(T1));
    }

    /// <summary>Starts a multi-table <c>UPDATE</c> over an eight-table join. See <see cref="CreateUpdateJoinBuilder{T1, T2}(JoinedEntityBuilder{T1, T2})"/> for the full contract.</summary>
    /// <typeparam name="T1">The target entity type whose rows are updated.</typeparam>
    /// <typeparam name="T2">The second joined entity type.</typeparam>
    /// <typeparam name="T3">The third joined entity type.</typeparam>
    /// <typeparam name="T4">The fourth joined entity type.</typeparam>
    /// <typeparam name="T5">The fifth joined entity type.</typeparam>
    /// <typeparam name="T6">The sixth joined entity type.</typeparam>
    /// <typeparam name="T7">The seventh joined entity type.</typeparam>
    /// <typeparam name="T8">The eighth joined entity type.</typeparam>
    /// <param name="query">The joined query selecting the rows to update.</param>
    /// <returns>A builder for the assignments and the filter.</returns>
    public static UpdateJoinBuilder<Projection<T1, T2, T3, T4, T5, T6, T7, T8>> CreateUpdateJoinBuilder<T1, T2, T3, T4, T5, T6, T7, T8>(this JoinedEntityBuilder<T1, T2, T3, T4, T5, T6, T7, T8> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return new UpdateJoinBuilder<Projection<T1, T2, T3, T4, T5, T6, T7, T8>>(query, typeof(T1));
    }

    /// <summary>
    /// Starts the row-returning multi-table <c>DELETE</c> over the join of <paramref name="query"/>: the
    /// target is the first table of the chain and the returned values may read the joined tables. Only
    /// INNER <c>Join</c> joins are supported; outer/cross joins are rejected. PostgreSQL renders
    /// <c>DELETE ... USING ... RETURNING</c>; every other provider rejects the returning form. The
    /// whole-projection (identity) form returns every returnable mapped property of every item slot, in
    /// slot order. Consumed through <see cref="DeleteJoinBuilder{TProjection}.Returning()"/> or
    /// <see cref="DeleteJoinBuilder{TProjection}.Returning{TResult}(Expression{Func{TProjection, TResult}})"/>.
    /// </summary>
    /// <typeparam name="T1">The target entity type whose rows are deleted (the first table).</typeparam>
    /// <typeparam name="T2">The joined entity type.</typeparam>
    /// <param name="query">The joined query selecting the rows to delete.</param>
    /// <returns>A builder for the returned-row selector.</returns>
    public static DeleteJoinBuilder<Projection<T1, T2>> CreateDeleteJoinBuilder<T1, T2>(this JoinedEntityBuilder<T1, T2> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return new DeleteJoinBuilder<Projection<T1, T2>>(query, typeof(T1));
    }

    /// <summary>Starts the row-returning multi-table <c>DELETE</c> over a three-table join. See <see cref="CreateDeleteJoinBuilder{T1, T2}(JoinedEntityBuilder{T1, T2})"/> for the full contract.</summary>
    /// <typeparam name="T1">The target entity type whose rows are deleted.</typeparam>
    /// <typeparam name="T2">The second joined entity type.</typeparam>
    /// <typeparam name="T3">The third joined entity type.</typeparam>
    /// <param name="query">The joined query selecting the rows to delete.</param>
    /// <returns>A builder for the returned-row selector.</returns>
    public static DeleteJoinBuilder<Projection<T1, T2, T3>> CreateDeleteJoinBuilder<T1, T2, T3>(this JoinedEntityBuilder<T1, T2, T3> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return new DeleteJoinBuilder<Projection<T1, T2, T3>>(query, typeof(T1));
    }

    /// <summary>Starts the row-returning multi-table <c>DELETE</c> over a four-table join. See <see cref="CreateDeleteJoinBuilder{T1, T2}(JoinedEntityBuilder{T1, T2})"/> for the full contract.</summary>
    /// <typeparam name="T1">The target entity type whose rows are deleted.</typeparam>
    /// <typeparam name="T2">The second joined entity type.</typeparam>
    /// <typeparam name="T3">The third joined entity type.</typeparam>
    /// <typeparam name="T4">The fourth joined entity type.</typeparam>
    /// <param name="query">The joined query selecting the rows to delete.</param>
    /// <returns>A builder for the returned-row selector.</returns>
    public static DeleteJoinBuilder<Projection<T1, T2, T3, T4>> CreateDeleteJoinBuilder<T1, T2, T3, T4>(this JoinedEntityBuilder<T1, T2, T3, T4> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return new DeleteJoinBuilder<Projection<T1, T2, T3, T4>>(query, typeof(T1));
    }

    /// <summary>Starts the row-returning multi-table <c>DELETE</c> over a five-table join. See <see cref="CreateDeleteJoinBuilder{T1, T2}(JoinedEntityBuilder{T1, T2})"/> for the full contract.</summary>
    /// <typeparam name="T1">The target entity type whose rows are deleted.</typeparam>
    /// <typeparam name="T2">The second joined entity type.</typeparam>
    /// <typeparam name="T3">The third joined entity type.</typeparam>
    /// <typeparam name="T4">The fourth joined entity type.</typeparam>
    /// <typeparam name="T5">The fifth joined entity type.</typeparam>
    /// <param name="query">The joined query selecting the rows to delete.</param>
    /// <returns>A builder for the returned-row selector.</returns>
    public static DeleteJoinBuilder<Projection<T1, T2, T3, T4, T5>> CreateDeleteJoinBuilder<T1, T2, T3, T4, T5>(this JoinedEntityBuilder<T1, T2, T3, T4, T5> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return new DeleteJoinBuilder<Projection<T1, T2, T3, T4, T5>>(query, typeof(T1));
    }

    /// <summary>Starts the row-returning multi-table <c>DELETE</c> over a six-table join. See <see cref="CreateDeleteJoinBuilder{T1, T2}(JoinedEntityBuilder{T1, T2})"/> for the full contract.</summary>
    /// <typeparam name="T1">The target entity type whose rows are deleted.</typeparam>
    /// <typeparam name="T2">The second joined entity type.</typeparam>
    /// <typeparam name="T3">The third joined entity type.</typeparam>
    /// <typeparam name="T4">The fourth joined entity type.</typeparam>
    /// <typeparam name="T5">The fifth joined entity type.</typeparam>
    /// <typeparam name="T6">The sixth joined entity type.</typeparam>
    /// <param name="query">The joined query selecting the rows to delete.</param>
    /// <returns>A builder for the returned-row selector.</returns>
    public static DeleteJoinBuilder<Projection<T1, T2, T3, T4, T5, T6>> CreateDeleteJoinBuilder<T1, T2, T3, T4, T5, T6>(this JoinedEntityBuilder<T1, T2, T3, T4, T5, T6> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return new DeleteJoinBuilder<Projection<T1, T2, T3, T4, T5, T6>>(query, typeof(T1));
    }

    /// <summary>Starts the row-returning multi-table <c>DELETE</c> over a seven-table join. See <see cref="CreateDeleteJoinBuilder{T1, T2}(JoinedEntityBuilder{T1, T2})"/> for the full contract.</summary>
    /// <typeparam name="T1">The target entity type whose rows are deleted.</typeparam>
    /// <typeparam name="T2">The second joined entity type.</typeparam>
    /// <typeparam name="T3">The third joined entity type.</typeparam>
    /// <typeparam name="T4">The fourth joined entity type.</typeparam>
    /// <typeparam name="T5">The fifth joined entity type.</typeparam>
    /// <typeparam name="T6">The sixth joined entity type.</typeparam>
    /// <typeparam name="T7">The seventh joined entity type.</typeparam>
    /// <param name="query">The joined query selecting the rows to delete.</param>
    /// <returns>A builder for the returned-row selector.</returns>
    public static DeleteJoinBuilder<Projection<T1, T2, T3, T4, T5, T6, T7>> CreateDeleteJoinBuilder<T1, T2, T3, T4, T5, T6, T7>(this JoinedEntityBuilder<T1, T2, T3, T4, T5, T6, T7> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return new DeleteJoinBuilder<Projection<T1, T2, T3, T4, T5, T6, T7>>(query, typeof(T1));
    }

    /// <summary>Starts the row-returning multi-table <c>DELETE</c> over an eight-table join. See <see cref="CreateDeleteJoinBuilder{T1, T2}(JoinedEntityBuilder{T1, T2})"/> for the full contract.</summary>
    /// <typeparam name="T1">The target entity type whose rows are deleted.</typeparam>
    /// <typeparam name="T2">The second joined entity type.</typeparam>
    /// <typeparam name="T3">The third joined entity type.</typeparam>
    /// <typeparam name="T4">The fourth joined entity type.</typeparam>
    /// <typeparam name="T5">The fifth joined entity type.</typeparam>
    /// <typeparam name="T6">The sixth joined entity type.</typeparam>
    /// <typeparam name="T7">The seventh joined entity type.</typeparam>
    /// <typeparam name="T8">The eighth joined entity type.</typeparam>
    /// <param name="query">The joined query selecting the rows to delete.</param>
    /// <returns>A builder for the returned-row selector.</returns>
    public static DeleteJoinBuilder<Projection<T1, T2, T3, T4, T5, T6, T7, T8>> CreateDeleteJoinBuilder<T1, T2, T3, T4, T5, T6, T7, T8>(this JoinedEntityBuilder<T1, T2, T3, T4, T5, T6, T7, T8> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return new DeleteJoinBuilder<Projection<T1, T2, T3, T4, T5, T6, T7, T8>>(query, typeof(T1));
    }

    private static QueryCommand PrepareDeleteJoinSource<TProjection>(EntityBuilder<TProjection> query)
        => JoinedMutationSource.Prepare(query, "DELETE");

    private static int ExecuteDeleteJoin(IDataContext dataContext, DeleteJoinCommand command)
    {
        if (dataContext is IMutationExecutor executor)
            return executor.Execute(command);

        throw UnsupportedDeleteJoin(dataContext);
    }

    private static Task<int> ExecuteDeleteJoinAsync(IDataContext dataContext, DeleteJoinCommand command, CancellationToken cancellationToken)
    {
        if (dataContext is IMutationExecutor executor)
            return executor.Execute(command, cancellationToken);

        throw UnsupportedDeleteJoin(dataContext);
    }

    private static string RenderDeleteJoin(IDataContext dataContext, DeleteJoinCommand command)
    {
        if (dataContext is IMutationExecutor executor)
            return executor.Render(command);

        throw UnsupportedDeleteJoin(dataContext);
    }

    private static NotSupportedException UnsupportedDeleteJoin(IDataContext dataContext)
        => new(
            $"{dataContext.GetType().Name} does not support deleting from a joined table. Use PostgreSQL, SQL Server, MySQL or MariaDB, or delete the rows through a correlated subquery (Where with EXISTS/IN).");

    /// <summary>
    /// Starts a <c>TRUNCATE TABLE</c> over the mapping of <typeparamref name="TEntity"/> and returns its
    /// terminal. Resets the table faster than <c>CreateDeleteBuilder&lt;T&gt;().All()</c>; providers without a
    /// native <c>TRUNCATE</c> (SQLite) reject it.
    /// </summary>
    /// <typeparam name="TEntity">The mapped entity type whose table is truncated.</typeparam>
    /// <param name="dataContext">The context to execute against.</param>
    /// <param name="configEntity">Optional mapping configuration, run only when the type is first mapped.</param>
    /// <param name="variant">The target mapping variant, or <see langword="null"/> for normal variant resolution.</param>
    /// <returns>A builder for the truncate.</returns>
    public static TruncateBuilder<TEntity> CreateTruncateBuilder<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TEntity>(this IDataContext dataContext, Action<EntityMetadataBuilder<TEntity>>? configEntity = null, MappingVariant? variant = null)
    {
        ArgumentNullException.ThrowIfNull(dataContext);

        var metadata = ResolveMetadata(dataContext, configEntity);
        var scope = ResolveMutationVariant<TEntity>(dataContext, variant);
        if (scope != MappingVariant.Default && dataContext is DataContext scopedDataContext)
            metadata = scopedDataContext.EntityMetadataProvider.GetMetadata(typeof(TEntity), scope);
        return new(dataContext, metadata, scope);
    }

    /// <inheritdoc cref="CreateTruncateBuilder{TEntity}(IDataContext, Action{EntityMetadataBuilder{TEntity}}?, MappingVariant?)"/>
    // Preserve the original factory signature for compiled callers.
    public static TruncateBuilder<TEntity> CreateTruncateBuilder<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TEntity>(this IDataContext dataContext, Action<EntityMetadataBuilder<TEntity>>? configEntity)
        => dataContext.CreateTruncateBuilder(configEntity, variant: null);

    /// <inheritdoc cref="CreateTruncateBuilder{TEntity}(IDataContext, Action{EntityMetadataBuilder{TEntity}}?, MappingVariant?)"/>
    [OverloadResolutionPriority(-1)]
    public static TruncateBuilder<TEntity> CreateTruncateBuilder<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TEntity>(this IDataContext dataContext, MappingVariant variant)
        => dataContext.CreateTruncateBuilder<TEntity>(configEntity: null, variant: variant);

    internal static MappingVariant ResolveMutationVariant<TEntity>(IDataContext dataContext, MappingVariant? variant)
        => variant ?? (dataContext is DataContext scopedContext
            ? scopedContext.EntityVariantResolver.Resolve(typeof(TEntity))
            : MappingVariant.Default);

    /// <summary>
    /// Starts a SQLite FTS5 maintenance/control command over a raw FTS5 table name. The returned builder
    /// selects one operation (<c>automerge</c>, <c>crisismerge</c>, <c>merge</c>, <c>optimize</c>,
    /// <c>rebuild</c> or <c>integrity-check</c>) and then renders or executes it through the FTS5 control
    /// interface; providers without FTS5 reject it with <see cref="NotSupportedException"/>. The table name
    /// is preserved verbatim (no trimming or splitting; a dot is a literal character).
    /// </summary>
    /// <param name="dataContext">The context to execute against.</param>
    /// <param name="tableName">The raw FTS5 table name; must be non-null and not empty/whitespace, and must not contain a NUL character.</param>
    /// <returns>A builder for the FTS5 maintenance command.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="dataContext"/> or <paramref name="tableName"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="tableName"/> is empty, all whitespace, or contains a NUL character.</exception>
    public static SqliteFts5CommandBuilder CreateSqliteFts5CommandBuilder(this IDataContext dataContext, string tableName)
    {
        ArgumentNullException.ThrowIfNull(dataContext);
        ArgumentNullException.ThrowIfNull(tableName);

        if (string.IsNullOrWhiteSpace(tableName) || tableName.Contains('\0'))
            throw new ArgumentException("The FTS5 table name must be a non-empty identifier without NUL characters.", nameof(tableName));

        return new SqliteFts5CommandBuilder(dataContext, tableName);
    }

    /// <summary>
    /// Starts a query over the mapping of <typeparamref name="T"/> and returns its fluent builder.
    /// The type's metadata is resolved lazily. <paramref name="configEntity"/> applies when the
    /// mapping is first configured, in the process-wide cache or on the context for a provider
    /// that keeps its own mappings.
    /// </summary>
    public static EntityBuilder<T> From<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>(this IDataContext dataContext, Action<EntityMetadataBuilder<T>>? configEntity = null)
    {
        _ = ResolveMetadata(dataContext, configEntity);

        return new(dataContext) { Logger = dataContext.CommandLogger };
    }

    /// <summary>
    /// Starts a query over the mapping of <typeparamref name="T"/> with per-query source options. The
    /// values set on <paramref name="options"/> (a <c>TABLESAMPLE</c> percentage, a ClickHouse
    /// <c>SAMPLE</c> ratio, per-source table/index hints, or a mapping variant) are copied into the returned builder; the
    /// options object is not retained.
    /// The type's metadata is resolved exactly like <see cref="From{T}(IDataContext, Action{EntityMetadataBuilder{T}}?)"/>.
    /// </summary>
    /// <typeparam name="T">The mapped entity type.</typeparam>
    /// <param name="dataContext">The context to execute against.</param>
    /// <param name="options">Configures the primary source, for example <c>o =&gt; o.TableSample(10)</c> or <c>o =&gt; o.WithTableHint("nolock")</c>.</param>
    /// <param name="configEntity">Optional mapping configuration, run only when the type is first mapped.</param>
    /// <returns>A builder for composing the query.</returns>
    public static EntityBuilder<T> From<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>(this IDataContext dataContext, Action<FromOptions> options, Action<EntityMetadataBuilder<T>>? configEntity = null)
    {
        ArgumentNullException.ThrowIfNull(dataContext);
        ArgumentNullException.ThrowIfNull(options);

        var fromOptions = new FromOptions();
        options(fromOptions);

        _ = ResolveMetadata(dataContext, configEntity);

        return new(dataContext)
        {
            Logger = dataContext.CommandLogger,
            TableSampleClause = fromOptions.TableSampleClause,
            SampleRatio = fromOptions.SampleRatio,
            SampleOffset = fromOptions.SampleOffset,
            TableHints = fromOptions.TableHints,
            IndexHints = fromOptions.IndexHints,
            IndexHintKind = fromOptions.IndexHintKind,
            SourceLockClause = fromOptions.SourceLock,
            MappingVariant = fromOptions.Variant.GetValueOrDefault(),
        };
    }

    /// <summary>
    /// Asynchronously determines whether the query produces at least one row. Stops after the first
    /// matching row rather than materializing the full result.
    /// </summary>
    /// <param name="dataContext">The context to execute against.</param>
    /// <param name="preparedQueryCommand">The prepared query to evaluate.</param>
    /// <param name="params">Positional parameter values, in the order the SQL references them.</param>
    /// <param name="cancellationToken">Token used to cancel the operation.</param>
    /// <returns><see langword="true"/> when at least one row matches; otherwise <see langword="false"/>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<bool> AnyAsync(this IDataContext dataContext, IPreparedQueryCommand<bool> preparedQueryCommand, object[]? @params, CancellationToken cancellationToken)
        => dataContext.ExecuteScalar<bool>(preparedQueryCommand, @params, true, cancellationToken);

    /// <summary>
    /// Asynchronously determines whether the query produces at least one row, using no parameters.
    /// </summary>
    /// <param name="dataContext">The context to execute against.</param>
    /// <param name="preparedQueryCommand">The prepared query to evaluate.</param>
    /// <param name="cancellationToken">Token used to cancel the operation.</param>
    /// <returns><see langword="true"/> when at least one row matches; otherwise <see langword="false"/>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<bool> AnyAsync(this IDataContext dataContext, IPreparedQueryCommand<bool> preparedQueryCommand, CancellationToken cancellationToken)
        => dataContext.ExecuteScalar<bool>(preparedQueryCommand, null, true, cancellationToken);

    /// <summary>
    /// Asynchronously determines whether the query produces at least one row.
    /// </summary>
    /// <param name="dataContext">The context to execute against.</param>
    /// <param name="preparedQueryCommand">The prepared query to evaluate.</param>
    /// <param name="params">Positional parameter values, in the order the SQL references them.</param>
    /// <returns><see langword="true"/> when at least one row matches; otherwise <see langword="false"/>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<bool> AnyAsync(this IDataContext dataContext, IPreparedQueryCommand<bool> preparedQueryCommand, params object[]? @params)
        => dataContext.ExecuteScalar<bool>(preparedQueryCommand, @params, true, CancellationToken.None);

    /// <summary>
    /// Synchronously determines whether the query produces at least one row.
    /// </summary>
    /// <param name="dataContext">The context to execute against.</param>
    /// <param name="preparedQueryCommand">The prepared query to evaluate.</param>
    /// <param name="params">Positional parameter values, in the order the SQL references them.</param>
    /// <returns><see langword="true"/> when at least one row matches; otherwise <see langword="false"/>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool Any(this IDataContext dataContext, IPreparedQueryCommand<bool> preparedQueryCommand, params ReadOnlySpan<object?> @params)
        => dataContext.ExecuteScalar<bool>(preparedQueryCommand, @params, true);

    /// <summary>
    /// Asynchronously executes the query and materializes every row into a new list.
    /// </summary>
    /// <typeparam name="TResult">The projected element type.</typeparam>
    /// <param name="dataContext">The context to execute against.</param>
    /// <param name="preparedQueryCommand">The prepared query to execute.</param>
    /// <param name="params">Positional parameter values, in the order the SQL references them.</param>
    /// <returns>A list containing the materialized rows; empty when the query matches nothing.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<List<TResult>> ToListAsync<TResult>(this IDataContext dataContext, IPreparedQueryCommand<TResult> preparedQueryCommand, params object[]? @params)
        => dataContext.ToListAsync(preparedQueryCommand, @params, CancellationToken.None);

    /// <summary>
    /// Synchronously executes the query and materializes every row into a new list, using no parameters.
    /// </summary>
    /// <typeparam name="TResult">The projected element type.</typeparam>
    /// <param name="dataContext">The context to execute against.</param>
    /// <param name="preparedQueryCommand">The prepared query to execute.</param>
    /// <returns>A list containing the materialized rows; empty when the query matches nothing.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static List<TResult> ToList<TResult>(this IDataContext dataContext, IPreparedQueryCommand<TResult> preparedQueryCommand)
        => dataContext.ToList(preparedQueryCommand, ReadOnlySpan<object?>.Empty);

    /// <summary>
    /// Asynchronously returns the first row of the query.
    /// </summary>
    /// <typeparam name="TResult">The projected element type.</typeparam>
    /// <param name="dataContext">The context to execute against.</param>
    /// <param name="preparedQueryCommand">The prepared query to execute.</param>
    /// <param name="params">Positional parameter values, in the order the SQL references them.</param>
    /// <returns>The first materialized row.</returns>
    /// <exception cref="InvalidOperationException">The query returns no rows.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<TResult> FirstAsync<TResult>(this IDataContext dataContext, IPreparedQueryCommand<TResult> preparedQueryCommand, params object[]? @params)
        => dataContext.FirstAsync(preparedQueryCommand, @params, CancellationToken.None);

    /// <summary>
    /// Asynchronously returns the first row of the query, or the default value of
    /// <typeparamref name="TResult"/> when the query returns no rows.
    /// </summary>
    /// <typeparam name="TResult">The projected element type.</typeparam>
    /// <param name="dataContext">The context to execute against.</param>
    /// <param name="preparedQueryCommand">The prepared query to execute.</param>
    /// <param name="params">Positional parameter values, in the order the SQL references them.</param>
    /// <returns>The first materialized row, or <see langword="default"/> when there are none.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<TResult?> FirstOrDefaultAsync<TResult>(this IDataContext dataContext, IPreparedQueryCommand<TResult> preparedQueryCommand, params object[]? @params)
        => dataContext.FirstOrDefaultAsync(preparedQueryCommand, @params, CancellationToken.None);

    /// <summary>
    /// Asynchronously returns the only row of the query.
    /// </summary>
    /// <typeparam name="TResult">The projected element type.</typeparam>
    /// <param name="dataContext">The context to execute against.</param>
    /// <param name="preparedQueryCommand">The prepared query to execute.</param>
    /// <param name="params">Positional parameter values, in the order the SQL references them.</param>
    /// <returns>The single materialized row.</returns>
    /// <exception cref="InvalidOperationException">The query returns no rows or more than one row.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<TResult> SingleAsync<TResult>(this IDataContext dataContext, IPreparedQueryCommand<TResult> preparedQueryCommand, params object[]? @params)
        => dataContext.SingleAsync(preparedQueryCommand, @params, CancellationToken.None);

    /// <summary>
    /// Asynchronously returns the only row of the query, or the default value of
    /// <typeparamref name="TResult"/> when the query returns no rows.
    /// </summary>
    /// <typeparam name="TResult">The projected element type.</typeparam>
    /// <param name="dataContext">The context to execute against.</param>
    /// <param name="preparedQueryCommand">The prepared query to execute.</param>
    /// <param name="params">Positional parameter values, in the order the SQL references them.</param>
    /// <returns>The single materialized row, or <see langword="default"/> when there are none.</returns>
    /// <exception cref="InvalidOperationException">The query returns more than one row.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<TResult?> SingleOrDefaultAsync<TResult>(this IDataContext dataContext, IPreparedQueryCommand<TResult> preparedQueryCommand, params object[]? @params)
        => dataContext.SingleOrDefaultAsync(preparedQueryCommand, @params, CancellationToken.None);

    /// <summary>
    /// Starts a query against a raw table (or CTE) name. Needed when the context is used through
    /// <see cref="IDataContext"/> and therefore has no concrete <c>From(string)</c> instance method.
    /// <para>
    /// Columns are read through <see cref="TableAlias"/> accessors
    /// (<c>t.GetInt64("id")</c> / <c>t["id"].AsInt</c>). The returned builder is generic so that the
    /// full operator set (<c>Where</c>/<c>Join</c>/<c>GroupBy</c>/<c>Having</c>/<c>OrderBy</c>/
    /// <c>Limit</c>/<c>Select</c>) is available, unlike the previous non-generic shape.
    /// </para>
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="table"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="table"/> is empty or consists only of white-space characters.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static EntityBuilder<TableAlias> From(this IDataContext dataContext, string table)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(table);
        return new(dataContext, table) { Logger = dataContext.CommandLogger };
    }

    /// <summary>
    /// Starts a query against a raw table (or CTE) name with per-query source options (a
    /// <c>TABLESAMPLE</c> percentage, a ClickHouse <c>SAMPLE</c> ratio, or per-source table/index
    /// hints). Columns are read through <see cref="TableAlias"/> accessors.
    /// </summary>
    /// <param name="dataContext">The context to execute against.</param>
    /// <param name="table">The table or CTE name.</param>
    /// <param name="options">Configures the primary source, for example <c>o =&gt; o.TableSample(10)</c> or <c>o =&gt; o.WithTableHint("nolock")</c>.</param>
    /// <returns>A builder for composing the query.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="table"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="table"/> is empty or consists only of white-space characters.</exception>
    public static EntityBuilder<TableAlias> From(this IDataContext dataContext, string table, Action<FromOptions> options)
    {
        ArgumentNullException.ThrowIfNull(dataContext);
        ArgumentException.ThrowIfNullOrWhiteSpace(table);
        ArgumentNullException.ThrowIfNull(options);

        var fromOptions = new FromOptions();
        options(fromOptions);

        return new(dataContext, table)
        {
            Logger = dataContext.CommandLogger,
            TableSampleClause = fromOptions.TableSampleClause,
            SampleRatio = fromOptions.SampleRatio,
            SampleOffset = fromOptions.SampleOffset,
            TableHints = fromOptions.TableHints,
            IndexHints = fromOptions.IndexHints,
            IndexHintKind = fromOptions.IndexHintKind,
            SourceLockClause = fromOptions.SourceLock,
            MappingVariant = fromOptions.Variant.GetValueOrDefault(),
        };
    }

    /// <summary>
    /// Starts a query from a raw SQL fragment used as a composable <c>FROM</c> source: it is rendered as
    /// <c>(&lt;sql&gt;) AS alias</c> and can be filtered, joined, projected, grouped and paged further.
    /// Columns are read through <see cref="TableAlias"/> accessors (<c>t["id"].AsInt</c>).
    /// <paramref name="parameters"/> is an object whose public properties become the named parameters
    /// referenced by the SQL (the same convention as <c>WithSql</c>). Requires a provider that supports
    /// a derived-table <c>FROM</c> source (<see cref="ISqlDialect.SupportsRawSqlSource"/>).
    /// </summary>
    /// <exception cref="NotSupportedException">
    /// The active provider reports <see cref="ISqlDialect.SupportsRawSqlSource"/> as <c>false</c>, or the
    /// context is the in-memory provider (which cannot evaluate raw SQL).
    /// </exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static EntityBuilder<TableAlias> FromSql(this IDataContext dataContext, string sql, object? parameters = null)
    {
        ArgumentNullException.ThrowIfNull(dataContext);
        ArgumentException.ThrowIfNullOrEmpty(sql);

        return new EntityBuilder<TableAlias>(dataContext) { Logger = dataContext.CommandLogger, SourceFrom = new FromExpression(new RawSqlSourceExpression(sql, parameters)) };
    }

    /// <summary>
    /// Starts a query from an existing <see cref="QueryCommand{TResult}"/> and returns a fluent
    /// builder over its definition.
    /// </summary>
    /// <typeparam name="TResult">The projected element type.</typeparam>
    /// <param name="dataContext">The context to execute against.</param>
    /// <param name="query">The command whose definition drives the query.</param>
    /// <returns>A builder for composing the query further.</returns>
    /// <remarks>
    /// A single-column scalar source — including a set-operation command such as
    /// <c>left.UnionAll(right)</c> — materialises directly to <c>List&lt;T&gt;</c>. The read builds its own
    /// one-column shape and does not reuse the process-wide select-list cache entry of the result type,
    /// so a preceding scalar read that warmed that entry does not change the result. Before this
    /// behaviour, the warm path reused a cached object-materialisation list and threw
    /// <see cref="QueryPreparationException"/> ("Cannot get ctor from ..."), while the cold path
    /// succeeded. A derived source with more than one column still requires an explicit outer
    /// <c>Select</c>.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static EntityBuilder<TResult> From<TResult>(this IDataContext dataContext, QueryCommand<TResult> query)
        => new(dataContext, query) { Logger = dataContext.CommandLogger };

    /// <summary>
    /// Starts a typed query from an ordinary CTE descriptor. The returned builder's primary source is
    /// the CTE name carrying the descriptor's projection shape, so the CTE is read directly (no derived
    /// <c>SELECT</c> wrapper) and every supported projection form resolves member access to the defining
    /// query's output columns. The declaration and its reachable dependencies are attached to the
    /// command, so a statement built over the source emits the required <c>WITH</c>. The descriptor is a
    /// typed projection source, not a mapped entity. Recursion is not part of this API; ordinary CTEs only.
    /// </summary>
    /// <typeparam name="TResult">The CTE's projection shape.</typeparam>
    /// <param name="dataContext">The context to execute against.</param>
    /// <param name="cte">The descriptor returned by <see cref="QueryCommand{TResult}.AsCte(string)"/>.</param>
    /// <returns>A builder for composing the query over the CTE.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="dataContext"/> or <paramref name="cte"/> is <see langword="null"/>.</exception>
    public static EntityBuilder<TResult> From<TResult>(this IDataContext dataContext, Cte<TResult> cte)
    {
        ArgumentNullException.ThrowIfNull(dataContext);
        ArgumentNullException.ThrowIfNull(cte);

        return new EntityBuilder<TResult>(dataContext)
        {
            Logger = dataContext.CommandLogger,
            SourceFrom = new FromExpression(cte.Name, cte.Query),
            Ctes = cte.Definitions,
        };
    }

    /// <summary>
    /// Starts the self-referencing read of a recursive common table expression inside the step callback
    /// of <c>AsRecursiveCte</c>. The returned builder reads the CTE by its declared name and resolves
    /// member access against the anchor's projection shape. A reference is only valid while its owning
    /// step callback runs; using a captured or foreign reference (owner mismatch, even under the same
    /// name) throws before any database command is built.
    /// </summary>
    /// <typeparam name="TResult">The recursive CTE's projection shape.</typeparam>
    /// <param name="dataContext">The context to execute against.</param>
    /// <param name="reference">The self-reference handed to the step callback.</param>
    /// <returns>A builder reading the recursive CTE from within its own step.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="dataContext"/> or <paramref name="reference"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The reference is used outside its defining step (a captured or foreign reference).</exception>
    public static EntityBuilder<TResult> From<TResult>(this IDataContext dataContext, CteReference<TResult> reference)
    {
        ArgumentNullException.ThrowIfNull(dataContext);
        ArgumentNullException.ThrowIfNull(reference);

        if (!RecursiveCteScope.IsActive(reference.Owner))
            throw new InvalidOperationException(
                $"The recursive common table expression reference '{reference.Name}' is used outside its defining step; a self-reference is only valid inside the AsRecursiveCte callback that receives it.");

        return new EntityBuilder<TResult>(dataContext)
        {
            Logger = dataContext.CommandLogger,
            SourceFrom = FromExpression.ForRecursiveReference(reference),
        };
    }

    /// <summary>
    /// Starts a query from an existing <see cref="QueryCommand{TResult}"/> with per-source options. The
    /// values set on <paramref name="options"/> (such as a derived-table hint or a mapping variant) are
    /// copied into the returned builder; the options object is not retained.
    /// </summary>
    /// <typeparam name="TResult">The projected element type.</typeparam>
    /// <param name="dataContext">The context to execute against.</param>
    /// <param name="query">The command whose definition drives the query.</param>
    /// <param name="options">Configures the derived-table source, for example <c>o =&gt; o.WithSubQueryHint("NestLoop(t1)")</c>.</param>
    /// <returns>A builder for composing the query further.</returns>
    public static EntityBuilder<TResult> From<TResult>(this IDataContext dataContext, QueryCommand<TResult> query, Action<FromOptions> options)
    {
        ArgumentNullException.ThrowIfNull(dataContext);
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(options);

        var fromOptions = new FromOptions();
        options(fromOptions);

        return new(dataContext, query)
        {
            Logger = dataContext.CommandLogger,
            SubQueryHint = fromOptions.SubQueryHint,
            SourceLockClause = fromOptions.SourceLock,
            MappingVariant = fromOptions.Variant.GetValueOrDefault(),
        };
    }

    /// <summary>
    /// Starts a query over a lazy temporary table created by
    /// <see cref="TempTableExtensions.AsTempTable{TResult}(QueryCommand{TResult}, CreateTableOptions?)"/>.
    /// Executing the returned query runs one batch on a single session — it drops and re-creates the
    /// temporary table from the source query, then reads it — so the table is always freshly
    /// materialised and the read never depends on connection pinning. Columns are read through
    /// <see cref="TableAlias"/> accessors (<c>t.GetInt32("id")</c>).
    /// <para>
    /// The form is available on PostgreSQL, SQLite, MySQL and MariaDB, the providers whose dialect can
    /// express a temporary <c>CREATE TABLE ... AS SELECT</c>. SQL Server, ClickHouse and the in-memory
    /// context reject it when the query renders.
    /// </para>
    /// </summary>
    /// <typeparam name="TResult">The source query's projected row type.</typeparam>
    /// <param name="dataContext">The context to execute against.</param>
    /// <param name="tempTable">The lazy source to materialise and read.</param>
    /// <returns>A builder for composing the query over the temporary table.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="dataContext"/> or <paramref name="tempTable"/> is <see langword="null"/>.</exception>
    /// <exception cref="NotSupportedException">The context cannot execute a batch and therefore cannot materialise a temporary table (the in-memory provider).</exception>
    public static EntityBuilder<TableAlias> From<TResult>(this IDataContext dataContext, TempTableSource<TResult> tempTable)
    {
        ArgumentNullException.ThrowIfNull(dataContext);
        ArgumentNullException.ThrowIfNull(tempTable);

        if (dataContext is not IBatchExecutor)
            throw new NotSupportedException(
                $"{dataContext.GetType().Name} cannot materialise a temporary table; use a database-backed context (PostgreSQL, SQLite, MySQL or MariaDB).");

        return new EntityBuilder<TableAlias>(dataContext) { Logger = dataContext.CommandLogger, SourceFrom = new FromExpression(tempTable) };
    }

    /// <summary>
    /// Starts a new query builder that shares the source and definition of an existing builder.
    /// </summary>
    /// <typeparam name="TResult">The projected element type.</typeparam>
    /// <param name="dataContext">The context to execute against.</param>
    /// <param name="builder">The builder to copy the query shape from.</param>
    /// <returns>A new builder bound to <paramref name="dataContext"/>.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static EntityBuilder<TResult> From<TResult>(this IDataContext dataContext, EntityBuilder<TResult> builder)
        => new(dataContext, builder) { Logger = dataContext.CommandLogger };

    /// <summary>
    /// Starts a new query builder that shares the source and definition of an existing builder, with
    /// per-source options. The values set on <paramref name="options"/> (such as a derived-table hint
    /// or a mapping variant) are copied into the returned builder; the options object is not retained.
    /// </summary>
    /// <typeparam name="TResult">The projected element type.</typeparam>
    /// <param name="dataContext">The context to execute against.</param>
    /// <param name="builder">The builder to copy the query shape from.</param>
    /// <param name="options">Configures the derived-table source, for example <c>o =&gt; o.WithSubQueryHint("NestLoop(t1)")</c>.</param>
    /// <returns>A new builder bound to <paramref name="dataContext"/>.</returns>
    public static EntityBuilder<TResult> From<TResult>(this IDataContext dataContext, EntityBuilder<TResult> builder, Action<FromOptions> options)
    {
        ArgumentNullException.ThrowIfNull(dataContext);
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(options);

        var fromOptions = new FromOptions();
        options(fromOptions);

        return new(dataContext, builder)
        {
            Logger = dataContext.CommandLogger,
            SubQueryHint = fromOptions.SubQueryHint,
            SourceLockClause = fromOptions.SourceLock,
            MappingVariant = fromOptions.Variant.GetValueOrDefault(),
        };
    }

    /// <summary>
    /// Starts a query from a runtime table-valued-function descriptor supplied as an <b>expression</b>
    /// source, for example <c>ctx.From(() =&gt; Db.MyTvf(42))</c>. The lambda is required: a direct
    /// <c>Db.MyTvf(42)</c> call would pass an argument value and lose the expression, so only the lambda
    /// carries the call node whose arguments are rendered/parameterised like any other SQL expression.
    /// <para>
    /// The factory must return <see cref="TvfEntityBuilder{T}"/> for the same row type, and its metadata
    /// must not depend on the argument values. The argument expressions are kept untouched — a member of
    /// an outer row stays an outer-column reference, never an evaluated CLR value. Builder operations
    /// composed on the descriptor in the same lambda (<c>Where</c>, ordering and other
    /// builder-returning operations) are re-applied in their original order, so the source, its
    /// arguments and the composed operations all reach the query. A captured descriptor or any other
    /// shape without the original call expression is rejected with
    /// <see cref="NotSupportedException"/>.
    /// </para>
    /// </summary>
    /// <typeparam name="T">The mapped row type the function returns, i.e. the result type of the composed chain.</typeparam>
    /// <param name="dataContext">The context to execute against.</param>
    /// <param name="source">The expression that calls the runtime factory, for example <c>() =&gt; Db.MyTvf(42)</c>.</param>
    /// <returns>A builder for composing the query over the function.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="dataContext"/> or <paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="NotSupportedException">The expression is not a direct runtime-factory call or lost its argument provenance.</exception>
    public static EntityBuilder<T> From<T>(this IDataContext dataContext, Expression<Func<EntityBuilder<T>>> source)
    {
        ArgumentNullException.ThrowIfNull(dataContext);

        return SourceExpressionLowerer.LowerTvfSource(dataContext, source, nameof(source));
    }

    /// <summary>
    /// Starts a query from a runtime table-valued-function descriptor supplied as an expression source,
    /// with per-source options. See <see cref="From{T}(IDataContext, Expression{Func{EntityBuilder{T}}})"/>.
    /// </summary>
    /// <typeparam name="T">The mapped row type the function returns, i.e. the result type of the composed chain.</typeparam>
    /// <param name="dataContext">The context to execute against.</param>
    /// <param name="source">The expression that calls the runtime factory.</param>
    /// <param name="configure">Configures the source placement, for example <c>o =&gt; o.WithSubQueryHint("NestLoop(t1)")</c>.</param>
    /// <returns>A builder for composing the query over the function.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="dataContext"/>, <paramref name="source"/> or <paramref name="configure"/> is <see langword="null"/>.</exception>
    /// <exception cref="NotSupportedException">The expression is not a direct runtime-factory call or lost its argument provenance.</exception>
    public static EntityBuilder<T> From<T>(this IDataContext dataContext, Expression<Func<EntityBuilder<T>>> source, Action<FromOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(dataContext);
        ArgumentNullException.ThrowIfNull(configure);

        var fromOptions = new FromOptions();
        configure(fromOptions);

        var entity = SourceExpressionLowerer.LowerTvfSource(dataContext, source, nameof(source));
        entity.SubQueryHint = fromOptions.SubQueryHint;
        entity.SourceLockClause = fromOptions.SourceLock;
        if (fromOptions.Variant is { } variant)
            entity.MappingVariant = variant;
        return entity;
    }

    /// <summary>
    /// Explicit factory alias of <see cref="From{T}(IDataContext, Action{EntityMetadataBuilder{T}}?)"/>: starts a
    /// query over the mapping of <typeparamref name="T"/>.
    /// </summary>
    /// <typeparam name="T">The mapped entity type.</typeparam>
    /// <param name="dataContext">The context to execute against.</param>
    /// <param name="configEntity">Optional mapping configuration, run only when the type is first mapped.</param>
    /// <returns>A builder for composing the query.</returns>
    public static EntityBuilder<T> CreateQueryBuilder<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>(this IDataContext dataContext, Action<EntityMetadataBuilder<T>>? configEntity = null)
        => dataContext.From(configEntity);

    /// <summary>
    /// Explicit factory alias of <see cref="From{T}(IDataContext, Action{FromOptions}, Action{EntityMetadataBuilder{T}}?)"/>:
    /// starts a query over the mapping of <typeparamref name="T"/> with per-query source options.
    /// </summary>
    /// <typeparam name="T">The mapped entity type.</typeparam>
    /// <param name="dataContext">The context to execute against.</param>
    /// <param name="options">Configures the primary source.</param>
    /// <param name="configEntity">Optional mapping configuration, run only when the type is first mapped.</param>
    /// <returns>A builder for composing the query.</returns>
    public static EntityBuilder<T> CreateQueryBuilder<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>(this IDataContext dataContext, Action<FromOptions> options, Action<EntityMetadataBuilder<T>>? configEntity = null)
        => dataContext.From(options, configEntity);

    /// <summary>
    /// Explicit factory alias of <see cref="From(IDataContext, string)"/>: starts a query against a raw table
    /// (or CTE) name.
    /// </summary>
    /// <param name="dataContext">The context to execute against.</param>
    /// <param name="table">The table or CTE name.</param>
    /// <returns>A builder for composing the query.</returns>
    public static EntityBuilder<TableAlias> CreateQueryBuilder(this IDataContext dataContext, string table)
        => dataContext.From(table);

    /// <summary>
    /// Explicit factory alias of <see cref="From(IDataContext, string, Action{FromOptions})"/>: starts a query
    /// against a raw table (or CTE) name with per-query source options.
    /// </summary>
    /// <param name="dataContext">The context to execute against.</param>
    /// <param name="table">The table or CTE name.</param>
    /// <param name="options">Configures the primary source.</param>
    /// <returns>A builder for composing the query.</returns>
    public static EntityBuilder<TableAlias> CreateQueryBuilder(this IDataContext dataContext, string table, Action<FromOptions> options)
        => dataContext.From(table, options);

    /// <summary>
    /// Explicit factory alias of <see cref="From{TResult}(IDataContext, QueryCommand{TResult})"/>: starts a query
    /// from an existing command's definition.
    /// </summary>
    /// <typeparam name="TResult">The projected element type.</typeparam>
    /// <param name="dataContext">The context to execute against.</param>
    /// <param name="query">The command whose definition drives the query.</param>
    /// <returns>A builder for composing the query further.</returns>
    public static EntityBuilder<TResult> CreateQueryBuilder<TResult>(this IDataContext dataContext, QueryCommand<TResult> query)
        => dataContext.From(query);

    /// <summary>
    /// Explicit factory alias of <see cref="From{TResult}(IDataContext, QueryCommand{TResult}, Action{FromOptions})"/>:
    /// starts a query from an existing command's definition with per-source options.
    /// </summary>
    /// <typeparam name="TResult">The projected element type.</typeparam>
    /// <param name="dataContext">The context to execute against.</param>
    /// <param name="query">The command whose definition drives the query.</param>
    /// <param name="options">Configures the derived-table source.</param>
    /// <returns>A builder for composing the query further.</returns>
    public static EntityBuilder<TResult> CreateQueryBuilder<TResult>(this IDataContext dataContext, QueryCommand<TResult> query, Action<FromOptions> options)
        => dataContext.From(query, options);

    /// <summary>
    /// Explicit factory alias of <see cref="From{TResult}(IDataContext, TempTableSource{TResult})"/>: starts a
    /// query over a lazy temporary table.
    /// </summary>
    /// <typeparam name="TResult">The source query's projected row type.</typeparam>
    /// <param name="dataContext">The context to execute against.</param>
    /// <param name="tempTable">The lazy source to materialise and read.</param>
    /// <returns>A builder for composing the query over the temporary table.</returns>
    public static EntityBuilder<TableAlias> CreateQueryBuilder<TResult>(this IDataContext dataContext, TempTableSource<TResult> tempTable)
        => dataContext.From(tempTable);

    /// <summary>
    /// Explicit factory alias of <see cref="From{TResult}(IDataContext, EntityBuilder{TResult})"/>: starts a new
    /// builder sharing an existing builder's source and definition.
    /// </summary>
    /// <typeparam name="TResult">The projected element type.</typeparam>
    /// <param name="dataContext">The context to execute against.</param>
    /// <param name="builder">The builder to copy the query shape from.</param>
    /// <returns>A new builder bound to <paramref name="dataContext"/>.</returns>
    public static EntityBuilder<TResult> CreateQueryBuilder<TResult>(this IDataContext dataContext, EntityBuilder<TResult> builder)
        => dataContext.From(builder);

    /// <summary>
    /// Explicit factory alias of <see cref="From{TResult}(IDataContext, EntityBuilder{TResult}, Action{FromOptions})"/>:
    /// starts a new builder sharing an existing builder's source and definition, with per-source options.
    /// </summary>
    /// <typeparam name="TResult">The projected element type.</typeparam>
    /// <param name="dataContext">The context to execute against.</param>
    /// <param name="builder">The builder to copy the query shape from.</param>
    /// <param name="options">Configures the derived-table source.</param>
    /// <returns>A new builder bound to <paramref name="dataContext"/>.</returns>
    public static EntityBuilder<TResult> CreateQueryBuilder<TResult>(this IDataContext dataContext, EntityBuilder<TResult> builder, Action<FromOptions> options)
        => dataContext.From(builder, options);

    /// <summary>
    /// Explicit factory alias of <see cref="FromSql(IDataContext, string, object?)"/>: starts a query from a raw
    /// SQL fragment used as a composable <c>FROM</c> source.
    /// </summary>
    /// <param name="dataContext">The context to execute against.</param>
    /// <param name="sql">The raw SQL fragment.</param>
    /// <param name="parameters">An object whose public properties become the named parameters.</param>
    /// <returns>A builder for composing the query.</returns>
    public static EntityBuilder<TableAlias> CreateQueryBuilderFromSql(this IDataContext dataContext, string sql, object? parameters = null)
        => dataContext.FromSql(sql, parameters);

    /// <summary>Starts a CTE scope with a single non-recursive declaration.</summary>
    public static CteQuery With(this IDataContext dataContext, string name, QueryCommand query)
        => new CteQuery(dataContext, [new CteDefinition(name, query)]);

    /// <summary>
    /// Starts a CTE scope whose first declaration is a data-modifying common table expression: the
    /// <paramref name="insert"/> runs as the CTE body and its <c>RETURNING</c> rows are read through
    /// <see cref="MutationCteQuery{TResult}.From(string)"/>. The scope is typed by
    /// <typeparamref name="TResult"/> so the returned rows can be filtered, joined and projected.
    /// <para>
    /// Example: <c>ctx.With("ins", ctx.CreateInsertBuilder&lt;Order&gt;().Values(o).Returning(x =&gt; new { x.Id }))
    /// .From("ins").Select(r =&gt; new { r.Id })</c>.
    /// </para>
    /// </summary>
    /// <typeparam name="TEntity">The mapped entity type inserted by the CTE body.</typeparam>
    /// <typeparam name="TResult">The row shape the CTE returns through <c>RETURNING</c>.</typeparam>
    /// <param name="dataContext">The context to execute against.</param>
    /// <param name="name">The name the data-modifying CTE is declared under.</param>
    /// <param name="insert">The returning insert that forms the CTE body.</param>
    /// <returns>A scope that reads the mutation's returned rows and can declare more read CTEs.</returns>
    /// <exception cref="NotSupportedException">
    /// The active provider does not accept a data-modifying CTE body (only PostgreSQL does), or the
    /// context is the read-only in-memory provider.
    /// </exception>
    public static MutationCteQuery<TResult> With<TEntity, TResult>(this IDataContext dataContext, string name, InsertReturningBuilder<TEntity, TResult> insert)
    {
        ArgumentNullException.ThrowIfNull(dataContext);
        ArgumentNullException.ThrowIfNull(insert);
        ArgumentException.ThrowIfNullOrEmpty(name);

        return MutationCteQuery<TResult>.Create(dataContext, name, insert);
    }

    /// <summary>
    /// Starts a PostgreSQL CTE scope from one returning bulk insert. With <c>IgnoreDuplicates</c>,
    /// the scope exposes only newly inserted rows to dependent operations.
    /// </summary>
    /// <typeparam name="TEntity">The mapped entity type inserted by the CTE.</typeparam>
    /// <typeparam name="TResult">The shape of the rows returned by the CTE.</typeparam>
    /// <param name="dataContext">The context that owns the bulk insert.</param>
    /// <param name="name">The name of the CTE.</param>
    /// <param name="insert">A returning bulk insert with a non-empty synchronous source that fits in one statement.</param>
    /// <returns>A scope typed by the returning projection.</returns>
    /// <exception cref="NotSupportedException">The provider does not support data-modifying CTEs or a bulk option is incompatible.</exception>
    /// <exception cref="InvalidOperationException">The source is empty, asynchronous or exceeds the limits of one statement.</exception>
    public static MutationCteQuery<TResult> With<TEntity, TResult>(this IDataContext dataContext, string name, BulkInsertReturningBuilder<TEntity, TResult> insert)
    {
        ArgumentNullException.ThrowIfNull(dataContext);
        return MutationCteQuery<TResult>.Create(dataContext, name, insert);
    }

    /// <summary>
    /// Starts a CTE scope whose first declaration is a data-modifying common table expression whose body
    /// is a single-table <c>UPDATE ... RETURNING</c>: the update runs as the CTE body and its returned
    /// rows are read through <see cref="MutationCteQuery{TResult}.From(string)"/>. Only PostgreSQL accepts
    /// a data-modifying CTE body.
    /// </summary>
    /// <typeparam name="TEntity">The mapped entity type whose rows are updated by the CTE body.</typeparam>
    /// <typeparam name="TResult">The row shape the CTE returns through <c>RETURNING</c>.</typeparam>
    /// <param name="dataContext">The context to execute against.</param>
    /// <param name="name">The name the data-modifying CTE is declared under.</param>
    /// <param name="update">The returning update that forms the CTE body.</param>
    /// <returns>A scope that reads the mutation's returned rows and can declare more read CTEs.</returns>
    /// <exception cref="NotSupportedException">The active provider does not accept a data-modifying CTE body (only PostgreSQL does).</exception>
    public static MutationCteQuery<TResult> With<TEntity, TResult>(this IDataContext dataContext, string name, UpdateReturningBuilder<TEntity, TResult> update)
    {
        ArgumentNullException.ThrowIfNull(dataContext);
        ArgumentNullException.ThrowIfNull(update);
        ArgumentException.ThrowIfNullOrEmpty(name);

        return MutationCteQuery<TResult>.Create(dataContext, name, update);
    }

    /// <summary>
    /// Starts a CTE scope whose first declaration is a data-modifying common table expression whose body
    /// is a single-table <c>DELETE ... RETURNING</c>. See
    /// <see cref="With{TEntity, TResult}(IDataContext, string, UpdateReturningBuilder{TEntity, TResult})"/>
    /// for the full contract.
    /// </summary>
    /// <typeparam name="TEntity">The mapped entity type whose rows are removed by the CTE body.</typeparam>
    /// <typeparam name="TResult">The row shape the CTE returns through <c>RETURNING</c>.</typeparam>
    /// <param name="dataContext">The context to execute against.</param>
    /// <param name="name">The name the data-modifying CTE is declared under.</param>
    /// <param name="delete">The returning delete that forms the CTE body.</param>
    /// <returns>A scope that reads the mutation's returned rows and can declare more read CTEs.</returns>
    /// <exception cref="NotSupportedException">The active provider does not accept a data-modifying CTE body (only PostgreSQL does).</exception>
    public static MutationCteQuery<TResult> With<TEntity, TResult>(this IDataContext dataContext, string name, DeleteReturningBuilder<TEntity, TResult> delete)
    {
        ArgumentNullException.ThrowIfNull(dataContext);
        ArgumentNullException.ThrowIfNull(delete);
        ArgumentException.ThrowIfNullOrEmpty(name);

        return MutationCteQuery<TResult>.Create(dataContext, name, delete);
    }

    /// <summary>
    /// Starts a CTE scope whose first declaration is a data-modifying common table expression whose body
    /// is a multi-table <c>UPDATE ... FROM ... RETURNING</c>. See
    /// <see cref="With{TEntity, TResult}(IDataContext, string, UpdateReturningBuilder{TEntity, TResult})"/>
    /// for the full contract.
    /// </summary>
    /// <typeparam name="TProjection">The positional join projection (<c>Projection&lt;T1, ...&gt;</c>).</typeparam>
    /// <typeparam name="TResult">The row shape the CTE returns through <c>RETURNING</c>.</typeparam>
    /// <param name="dataContext">The context to execute against.</param>
    /// <param name="name">The name the data-modifying CTE is declared under.</param>
    /// <param name="update">The returning multi-table update that forms the CTE body.</param>
    /// <returns>A scope that reads the mutation's returned rows and can declare more read CTEs.</returns>
    /// <exception cref="NotSupportedException">The active provider does not accept a data-modifying CTE body (only PostgreSQL does).</exception>
    public static MutationCteQuery<TResult> With<TProjection, TResult>(this IDataContext dataContext, string name, UpdateJoinReturningBuilder<TProjection, TResult> update)
    {
        ArgumentNullException.ThrowIfNull(dataContext);
        ArgumentNullException.ThrowIfNull(update);
        ArgumentException.ThrowIfNullOrEmpty(name);

        return MutationCteQuery<TResult>.Create(dataContext, name, update);
    }

    /// <summary>
    /// Starts a CTE scope whose first declaration is a data-modifying common table expression whose body
    /// is a multi-table <c>DELETE ... USING ... RETURNING</c>. See
    /// <see cref="With{TEntity, TResult}(IDataContext, string, DeleteReturningBuilder{TEntity, TResult})"/>
    /// for the full contract.
    /// </summary>
    /// <typeparam name="TProjection">The positional join projection (<c>Projection&lt;T1, ...&gt;</c>).</typeparam>
    /// <typeparam name="TResult">The row shape the CTE returns through <c>RETURNING</c>.</typeparam>
    /// <param name="dataContext">The context to execute against.</param>
    /// <param name="name">The name the data-modifying CTE is declared under.</param>
    /// <param name="delete">The returning multi-table delete that forms the CTE body.</param>
    /// <returns>A scope that reads the mutation's returned rows and can declare more read CTEs.</returns>
    /// <exception cref="NotSupportedException">The active provider does not accept a data-modifying CTE body (only PostgreSQL does).</exception>
    public static MutationCteQuery<TResult> With<TProjection, TResult>(this IDataContext dataContext, string name, DeleteJoinReturningBuilder<TProjection, TResult> delete)
    {
        ArgumentNullException.ThrowIfNull(dataContext);
        ArgumentNullException.ThrowIfNull(delete);
        ArgumentException.ThrowIfNullOrEmpty(name);

        return MutationCteQuery<TResult>.Create(dataContext, name, delete);
    }

    /// <summary>
    /// Starts a CTE scope with a single recursive declaration. <paramref name="maxRecursion"/>
    /// is rendered only by dialects that expose a depth option (SQL Server).
    /// </summary>
    public static CteQuery WithRecursive(this IDataContext dataContext, string name, QueryCommand query, int? maxRecursion = null)
        => new CteQuery(dataContext, [new CteDefinition(name, query, true, maxRecursion)]);
}
