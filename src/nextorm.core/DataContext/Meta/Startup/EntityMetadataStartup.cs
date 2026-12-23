using System.Collections.Concurrent;
using System.Runtime.CompilerServices;

namespace NextORM.Core;

/// <summary>
/// Process-wide startup registration for entity-metadata configuration, without a data context.
/// </summary>
/// <remarks>
/// <para>
/// Registration is startup-only and deterministic: delegates must be registered before the first
/// entity-metadata resolution in the process. Once any metadata has been resolved, further
/// registration (including replacement of an earlier delegate) throws
/// <see cref="InvalidOperationException"/> with the reason, and neither the effective registration
/// nor any published mapping changes. Clearing <see cref="DataContextCache"/> rebuilds mappings but
/// does not reopen registration.
/// </para>
/// <para>
/// Multiple delegates may be registered for different scopes (the global scope and one scope per
/// entity type). Every applicable delegate runs exactly once for an entity mapping's first cache
/// publication, in registration order, on the actual candidate mapping before it becomes visible in
/// any metadata cache; a cache hit never reruns a delegate. Registering the same scope again
/// replaces the earlier delegate for that scope (at the new registration position) instead of
/// stacking both.
/// </para>
/// <para>
/// Without any registration, metadata resolution and publication behave exactly as before this API
/// existed.
/// </para>
/// </remarks>
public static class EntityMetadataStartup
{
    private static readonly object Gate = new();
    private static readonly List<Registration> Registrations = [];
    private static bool _registrationClosed;
    private static ConditionalWeakTable<IEntityMetadata, IEntityMetadata> _configured = new();
    private static readonly ConcurrentDictionary<(Type EntityType, string CacheKind, MappingVariant Variant), object> PublicationLocks = new();

    private sealed class Registration(Type? entityType, Func<IEntityMetadata, Type, IEntityMetadata> apply)
    {
        public Type? EntityType { get; } = entityType;

        public Func<IEntityMetadata, Type, IEntityMetadata> Apply { get; } = apply;
    }

    /// <summary>
    /// Registers process-wide entity-metadata configuration applicable to every entity type.
    /// Must be called before the first entity-metadata resolution in the process. Registering the
    /// global scope again replaces the earlier global delegate.
    /// </summary>
    /// <param name="configure">
    /// Receives the restricted candidate builder for each entity mapping at its first publication.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">Metadata has already been resolved in this process.</exception>
    public static void Register(Action<EntityMetadataCandidateBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        RegisterCore(null, (candidate, entityType) =>
        {
            var builder = new EntityMetadataCandidateBuilder(candidate, entityType);
            configure(builder);
            return builder.Build();
        });
    }

    /// <summary>
    /// Registers process-wide entity-metadata configuration applicable only to
    /// <typeparamref name="TEntity"/>. Must be called before the first entity-metadata resolution
    /// in the process. Registering the same entity type again replaces the earlier delegate for
    /// that type.
    /// </summary>
    /// <typeparam name="TEntity">The entity type the configuration applies to.</typeparam>
    /// <param name="configure">
    /// Receives the typed restricted candidate builder for <typeparamref name="TEntity"/> mappings
    /// at their first publication.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">Metadata has already been resolved in this process.</exception>
    public static void Register<TEntity>(Action<EntityMetadataCandidateBuilder<TEntity>> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        RegisterCore(typeof(TEntity), (candidate, _) =>
        {
            var builder = new EntityMetadataCandidateBuilder<TEntity>(candidate);
            configure(builder);
            return builder.Build();
        });
    }

    private static void RegisterCore(Type? entityType, Func<IEntityMetadata, Type, IEntityMetadata> apply)
    {
        lock (Gate)
        {
            if (_registrationClosed)
                throw new InvalidOperationException(
                    "Entity-metadata startup registration is closed: entity metadata has already been resolved in this process. " +
                    "Register startup configuration (EntityMetadataStartup.Register) before the first metadata resolution; " +
                    "the effective registration and published mappings are unchanged.");

            Registrations.RemoveAll(registration => registration.EntityType == entityType);
            Registrations.Add(new Registration(entityType, apply));
        }
    }

    /// <summary>
    /// Records that entity metadata is being resolved, closing startup registration. Called by the
    /// engine's resolution and publication entry points; it is never part of the public contract.
    /// </summary>
    internal static void NoteResolution(Type entityType)
    {
        ArgumentNullException.ThrowIfNull(entityType);
        lock (Gate)
            _registrationClosed = true;
    }

    /// <summary>
    /// Returns the per-publication lock serializing candidate configuration and publication for one
    /// (entity type, cache kind, variant) key, so competing first resolutions cannot configure the
    /// same publication twice or expose a partially configured mapping.
    /// </summary>
    internal static IDisposable AcquirePublicationLock(Type entityType, string cacheKind, MappingVariant variant)
    {
        var gate = PublicationLocks.GetOrAdd((entityType, cacheKind, variant), static _ => new object());
        Monitor.Enter(gate);
        return new PublicationLock(gate);
    }

    private sealed class PublicationLock(object gate) : IDisposable
    {
        private bool _held = true;

        public void Dispose()
        {
            if (!_held)
                return;
            _held = false;
            Monitor.Exit(gate);
        }
    }

    /// <summary>
    /// Applies every applicable registered delegate, in registration order, to the actual candidate
    /// mapping before publication. With no applicable delegate — or for a candidate instance that
    /// was already configured — the candidate is returned unchanged, so existing behavior and
    /// reference identity are preserved.
    /// </summary>
    internal static IEntityMetadata ApplyToCandidate(IEntityMetadata candidate, Type entityType)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        ArgumentNullException.ThrowIfNull(entityType);

        Registration[] applicable;
        lock (Gate)
        {
            if (Registrations.Count == 0)
                return candidate;
            applicable = Registrations
                .Where(registration => registration.EntityType is null || registration.EntityType == entityType)
                .ToArray();
        }

        if (applicable.Length == 0)
            return candidate;

        if (_configured.TryGetValue(candidate, out var alreadyConfigured))
            return alreadyConfigured;

        var result = candidate;
        foreach (var registration in applicable)
            result = registration.Apply(result, entityType);

        // ConditionalWeakTable.GetValue is atomic: a racing caller that already configured this
        // candidate wins, while the configured instance is also mapped to itself so repeated
        // publication of the same instance does not rerun the delegates.
        var configured = _configured.GetValue(candidate, _ => result);
        if (!ReferenceEquals(configured, candidate))
            _configured.GetValue(configured, static key => key);
        return configured;
    }

    /// <summary>
    /// Test-only reset of the startup registry (registrations and the registration cutoff). Internal:
    /// not part of the public surface, and production cache clears never reopen registration.
    /// </summary>
    internal static void ResetForTesting()
    {
        lock (Gate)
        {
            Registrations.Clear();
            _registrationClosed = false;
            _configured = new ConditionalWeakTable<IEntityMetadata, IEntityMetadata>();
        }
    }
}
