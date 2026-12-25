namespace NextORM.Core;

/// <summary>
/// Shared option contract for contexts that do not derive from <see cref="DataContext"/> and therefore
/// do not snapshot builder options through the SQL execution pipeline (the in-memory and Valkey
/// contexts). Such a registration refuses every configured option it cannot apply instead of silently
/// dropping it: creation fails with one <see cref="InvalidOperationException"/> naming each refused
/// option. Options that are absent (the builder defaults) never block creation, and options the
/// context does apply (logger factory, sensitive-data logging and the query-cache switch) are
/// snapshotted by the context constructor itself.
/// </summary>
internal static class DataContextBuilderOptionGuard
{
    /// <summary>
    /// Throws when <paramref name="builder"/> carries a configured option that the
    /// <paramref name="providerName"/> context cannot apply. The message lists every refused option so
    /// the caller can remove it or choose a provider that applies it.
    /// </summary>
    /// <param name="builder">The builder whose snapshot is being taken for context creation.</param>
    /// <param name="providerName">The provider display name used in the refusal message (for example "in-memory").</param>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A configured option cannot be applied by this context.</exception>
    internal static void ThrowIfUnsupportedOptions(DataContextBuilder builder, string providerName)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(providerName);

        List<string>? refused = null;
        void Refuse(string option) => (refused ??= []).Add(option);

        if (builder.QueryInterceptors.Length > 0)
            Refuse("query interceptors (AddInterceptor)");
        if (builder.ConnectionInterceptors.Length > 0)
            Refuse("connection interceptors (AddInterceptor)");
        if (builder.PreparationInterceptors.Length > 0)
            Refuse("query preparation interceptors (AddPreparationInterceptor)");
        if (builder.EntityAccessPolicies.Length > 0)
            Refuse("entity access policies (AddEntityAccessPolicy)");
        if (builder.CommandTimeout.HasValue)
            Refuse("command timeout (UseCommandTimeout)");
        if (builder.NamingConvention is not null)
            Refuse("naming convention (UseNamingConvention)");
        if (builder.QuoteIdentifiers)
            Refuse("identifier quoting (UseQuotedIdentifiers)");
        if (builder.KeywordCase != KeywordCase.Lower)
            Refuse("SQL keyword case (UseKeywordCase)");
        if (builder.MultilineBatchSql)
            Refuse("multiline batch SQL (UseMultilineBatchSql)");
        if (builder.EagerLoadMode != EagerLoadMode.SplitQuery)
            Refuse("eager-load mode (UseEagerLoadMode)");
        if (builder.EntityMetadataProvider is not DefaultEntityMetadataProvider)
            Refuse("entity metadata provider (UseEntityMetadataProvider)");
        if (builder.EntityVariantResolver is not DefaultEntityVariantResolver)
            Refuse("entity variant resolver (UseVariantResolver)");
        if (builder.Topologies.Count > 0 || builder.DefaultTopologyName is not null)
            Refuse("data routing topologies (AddTopology/UseDefaultTopology)");
        if (builder.ShardTopology is not null)
            Refuse("sharding (UseSharding)");

        if (refused is not null)
        {
            throw new InvalidOperationException(
                $"The {providerName} context does not support the following DataContextBuilder option(s): " +
                string.Join("; ", refused) +
                ". Remove the unsupported option(s) or use a provider that applies them; no configured option is silently ignored.");
        }
    }
}
