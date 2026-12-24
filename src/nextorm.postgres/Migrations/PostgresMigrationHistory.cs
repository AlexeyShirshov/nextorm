using System.Globalization;
using System.Text;
using System.Text.Json;
using NextORM.Core;

namespace NextORM.Postgres;

/// <summary>Generates the next offline migration for one explicitly selected PostgreSQL migration set.</summary>
public static class PostgresMigrationHistory
{
    /// <summary>Reads the set's history and returns the next migration without writing any files.</summary>
    /// <param name="options">The application's effective mapping options.</param>
    /// <param name="migrationDirectory">An existing directory containing only this PostgreSQL set's goose SQL files.</param>
    /// <param name="snapshotDirectory">An existing directory containing only this set's matching snapshots.</param>
    /// <param name="removeObjects">Opt in to removals, including a reviewable drop/add of one compatible nullable column. Otherwise removals are refused.</param>
    /// <param name="models">The full target set of ordinary, non-sharded models.</param>
    /// <returns>The next version, SQL and snapshot; null when no changes are needed.</returns>
    public static (long Version, string Sql, string Snapshot)? Generate(
        DataContextBuilder options, string migrationDirectory, string snapshotDirectory, bool removeObjects, params Type[] models)
        => GenerateCore(options, migrationDirectory, snapshotDirectory, removeObjects, requireEmptyTables: false, models);

    /// <summary>Generates the next migration with the explicit opt-in to repeat-safe nullable column additions.</summary>
    /// <remarks>Only adding an ordinary nullable column to an existing table is currently supported. The generated
    /// SQL adds the column only when it is absent, accepts an already-compatible column without recreating it, and
    /// fails with a conflict diagnostic when a same-name column has an incompatible definition; existing rows and
    /// values are never rewritten. The statement is wrapped in <c>-- +goose StatementBegin</c> and
    /// <c>-- +goose StatementEnd</c> annotations so goose executes the DO block as one statement instead of
    /// splitting it at the semicolons inside the block. Any other operation (initial creation, new or required tables/columns, removals,
    /// foreign keys) is refused with <see cref="NotSupportedException"/> instead of emitting unguarded SQL. The
    /// snapshot and history contracts are identical to <see cref="Generate"/>.</remarks>
    /// <param name="options">The application's effective mapping options.</param>
    /// <param name="migrationDirectory">An existing directory containing only this PostgreSQL set's goose SQL files.</param>
    /// <param name="snapshotDirectory">An existing directory containing only this set's matching snapshots.</param>
    /// <param name="models">The full target set of ordinary, non-sharded models.</param>
    /// <returns>The next version, SQL and snapshot; null when no changes are needed.</returns>
    /// <exception cref="NotSupportedException">The transition is outside the idempotent nullable-column scope.</exception>
    public static (long Version, string Sql, string Snapshot)? GenerateIdempotent(
        DataContextBuilder options, string migrationDirectory, string snapshotDirectory, params Type[] models)
        => GenerateCore(options, migrationDirectory, snapshotDirectory, removeObjects: false, requireEmptyTables: false, models, idempotent: true);

    /// <summary>Generates the next migration with the explicit opt-in to repeat-safe nullable column additions and one simple index.</summary>
    /// <remarks>Only adding an ordinary nullable column to an existing table (as in <see cref="GenerateIdempotent"/>)
    /// and adding the one explicitly requested ordinary, non-unique, single-column index (Up only; no expressions
    /// or predicate) are supported. A migration combining a column addition and index keeps its Up-only SQL.
    /// The generated Up statement creates the index only when no object occupies its
    /// name, accepts an already-compatible index without recreating it, and fails with a conflict diagnostic when
    /// an incompatible object already occupies the target name; a differently named existing index is left in
    /// place and is never counted as the target index. An index-only migration also carries an explicit guarded
    /// Down section for that index only: running it drops the index only when its current definition is still
    /// compatible, succeeds as a no-op when the target index is already absent, and fails with a conflict
    /// diagnostic (leaving the object unchanged) when an incompatible object occupies the target name. This Down
    /// drops no table or column and promises no broader Down; it is distinct from automatic cleanup, and effects
    /// of an earlier version of a migration (such as a differently named index from the original version) are
    /// not removed automatically by Up or Down. The statements are wrapped in
    /// <c>-- +goose StatementBegin</c> and <c>-- +goose StatementEnd</c> annotations. The recorded index is part
    /// of the snapshot, and the snapshot and history contracts are otherwise identical to <see cref="Generate"/>.
    /// Generation never touches the goose journal: replaying a corrected migration after an explicit dev-only
    /// journal reset is a separate user action. Any other operation
    /// is refused with <see cref="NotSupportedException"/> instead of emitting unguarded SQL.</remarks>
    /// <param name="options">The application's effective mapping options.</param>
    /// <param name="migrationDirectory">An existing directory containing only this PostgreSQL set's goose SQL files.</param>
    /// <param name="snapshotDirectory">An existing directory containing only this set's matching snapshots.</param>
    /// <param name="index">The one explicitly requested index, expressed using physical identifiers.</param>
    /// <param name="models">The full target set of ordinary, non-sharded models.</param>
    /// <returns>The next version, SQL and snapshot; null when no changes are needed.</returns>
    /// <exception cref="NotSupportedException">The transition or index is outside the idempotent scope.</exception>
    public static (long Version, string Sql, string Snapshot)? GenerateIdempotentWithIndex(
        DataContextBuilder options, string migrationDirectory, string snapshotDirectory,
        PostgresMigrationIndex index, params Type[] models)
    {
        ArgumentNullException.ThrowIfNull(index);
        return GenerateCore(options, migrationDirectory, snapshotDirectory, removeObjects: false, requireEmptyTables: false,
            models, idempotent: true, index: index);
    }

    /// <summary>Generates the next migration for one explicitly selected mapping variant.</summary>
    /// <remarks>Use a separate history for the bucket schema. The caller provisions the schema
    /// and selects where to apply the SQL; this method does not route or connect to shards.</remarks>
    /// <param name="options">The application's mapping options.</param>
    /// <param name="mappingVariant">The explicit mapping variant used for all selected models.</param>
    /// <param name="migrationDirectory">The directory of goose SQL files for the set.</param>
    /// <param name="snapshotDirectory">The directory of corresponding snapshots.</param>
    /// <param name="removeObjects">Whether to opt in to removal migrations.</param>
    /// <param name="models">The full target set for this history.</param>
    /// <returns>The next version, SQL and snapshot, or null if unchanged.</returns>
    public static (long Version, string Sql, string Snapshot)? GenerateForVariant(
        DataContextBuilder options, MappingVariant mappingVariant, string migrationDirectory,
        string snapshotDirectory, bool removeObjects, params Type[] models)
        => GenerateCore(options, migrationDirectory, snapshotDirectory, removeObjects,
            requireEmptyTables: false, models, mappingVariant: mappingVariant);

    /// <summary>Generates additive migrations when affected tables will remain empty through application.</summary>
    /// <remarks>Required column additions have no backfill. Quiesce writes and verify emptiness before applying.</remarks>
    public static (long Version, string Sql, string Snapshot)? GenerateForEmptyTables(
        DataContextBuilder options, string migrationDirectory, string snapshotDirectory, params Type[] models)
        => GenerateCore(options, migrationDirectory, snapshotDirectory, removeObjects: false, requireEmptyTables: true, models);

    /// <summary>Explicitly adds one managed foreign key using physical PostgreSQL identifiers.</summary>
    /// <remarks>The principal column must be its table's sole primary key. Existing rows must satisfy the relationship.</remarks>
    public static (long Version, string Sql, string Snapshot)? GenerateWithForeignKey(
        DataContextBuilder options, string migrationDirectory, string snapshotDirectory,
        PostgresMigrationForeignKey foreignKey, params Type[] models)
    {
        ArgumentNullException.ThrowIfNull(foreignKey);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(models);
        PostgresMigrationForeignKeys.RejectCrossDatabase(options, models, foreignKey);
        return GenerateCore(options, migrationDirectory, snapshotDirectory, false, false, models, foreignKey);
    }

    /// <summary>Computes the snapshot-only artifact without writing files.</summary>
    /// <remarks>Empty migration and snapshot directories produce <c>00000_baseline.snapshot.json</c>.
    /// Otherwise the target is the unique unpaired SQL migration at the top of the history, and the file name is
    /// its stem plus <c>.snapshot.json</c>.</remarks>
    /// <param name="options">The application's effective mapping options.</param>
    /// <param name="migrationDirectory">The directory of this PostgreSQL set's goose SQL files; a missing directory is treated as empty.</param>
    /// <param name="snapshotDirectory">The directory of this set's matching snapshots; a missing directory is treated as empty.</param>
    /// <param name="models">The full target set of ordinary, non-sharded models.</param>
    /// <returns>The snapshot file name and complete target snapshot text.</returns>
    /// <exception cref="InvalidDataException">The history has an invalid or duplicate SQL version, an orphan snapshot, or a gap before the target.</exception>
    /// <exception cref="InvalidOperationException">The target is missing, ambiguous, already snapshotted, or baseline history is not empty.</exception>
    /// <exception cref="NotSupportedException">The mapping cannot be represented by the PostgreSQL migration projection.</exception>
    public static (string FileName, string Snapshot) GenerateSnapshotOnly(
        DataContextBuilder options, string migrationDirectory, string snapshotDirectory, params Type[] models)
        => GenerateSnapshotOnlyCore(options, migrationDirectory, snapshotDirectory, null, null, models);

    /// <summary>Computes the snapshot-only artifact for one explicit existing SQL version without writing files.</summary>
    /// <param name="options">The application's effective mapping options.</param>
    /// <param name="migrationDirectory">The directory of this PostgreSQL set's goose SQL files.</param>
    /// <param name="snapshotDirectory">The directory of this set's matching snapshots.</param>
    /// <param name="version">The positive numeric goose version of the target SQL migration.</param>
    /// <param name="models">The full target set of ordinary, non-sharded models.</param>
    /// <returns>The snapshot file name and complete target snapshot text.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="version"/> is not positive.</exception>
    /// <exception cref="InvalidDataException">The history is invalid.</exception>
    /// <exception cref="InvalidOperationException">The requested SQL is missing or already has a snapshot.</exception>
    /// <exception cref="NotSupportedException">The mapping cannot be represented by the PostgreSQL migration projection.</exception>
    public static (string FileName, string Snapshot) GenerateSnapshotOnly(
        DataContextBuilder options, string migrationDirectory, string snapshotDirectory, long version, params Type[] models)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(version);
        return GenerateSnapshotOnlyCore(options, migrationDirectory, snapshotDirectory, version, null, models);
    }

    /// <summary>Computes the snapshot-only artifact for one explicit mapping variant without writing files.</summary>
    /// <param name="options">The application's effective mapping options.</param>
    /// <param name="mappingVariant">The explicit mapping variant used for all selected models.</param>
    /// <param name="migrationDirectory">The directory of this set's goose SQL files.</param>
    /// <param name="snapshotDirectory">The directory of this set's matching snapshots.</param>
    /// <param name="models">The full target set for this history.</param>
    /// <returns>The snapshot file name and complete target snapshot text.</returns>
    /// <exception cref="InvalidDataException">The history is invalid.</exception>
    /// <exception cref="InvalidOperationException">The target is missing, ambiguous, already snapshotted, or baseline history is not empty.</exception>
    /// <exception cref="NotSupportedException">The mapping cannot be represented by the PostgreSQL migration projection.</exception>
    public static (string FileName, string Snapshot) GenerateSnapshotOnlyForVariant(
        DataContextBuilder options, MappingVariant mappingVariant, string migrationDirectory,
        string snapshotDirectory, params Type[] models)
        => GenerateSnapshotOnlyCore(options, migrationDirectory, snapshotDirectory, null, mappingVariant, models);

    /// <summary>Computes the snapshot-only artifact while retaining or recording one explicit PostgreSQL foreign key.</summary>
    /// <param name="options">The application's effective mapping options.</param>
    /// <param name="migrationDirectory">The directory of this set's goose SQL files.</param>
    /// <param name="snapshotDirectory">The directory of this set's matching snapshots.</param>
    /// <param name="foreignKey">The explicitly managed PostgreSQL foreign key to record in the target snapshot.</param>
    /// <param name="models">The full target set of ordinary, non-sharded models.</param>
    /// <returns>The snapshot file name and complete target snapshot text.</returns>
    /// <exception cref="InvalidDataException">The history is invalid.</exception>
    /// <exception cref="InvalidOperationException">The target is missing, ambiguous, already snapshotted, or baseline history is not empty.</exception>
    /// <exception cref="NotSupportedException">The foreign key or mapping is invalid for the target schema.</exception>
    public static (string FileName, string Snapshot) GenerateSnapshotOnlyWithForeignKey(
        DataContextBuilder options, string migrationDirectory, string snapshotDirectory,
        PostgresMigrationForeignKey foreignKey, params Type[] models)
    {
        ArgumentNullException.ThrowIfNull(foreignKey);
        return GenerateSnapshotOnlyCore(options, migrationDirectory, snapshotDirectory, null, null, models, foreignKey);
    }

    /// <summary>Generates one shared goose Initial for a schema-per-bucket model, or returns null for an unchanged shared snapshot.</summary>
    /// <remarks>Before invoking goose, validate BUCKET as a canonical nonnegative 32-bit integer.
    /// Goose substitutes text, not SQL parameters. Provision the schema separately.</remarks>
    /// <param name="options">The application's schema-per-bucket mapping options.</param>
    /// <param name="bucketId">The bucket whose mapping to project; this ID is not persisted.</param>
    /// <param name="migrationDirectory">The shared directory of goose SQL files.</param>
    /// <param name="snapshotDirectory">The shared directory of matching snapshots.</param>
    /// <param name="model">The single bucket-local model.</param>
    /// <returns>The shared Initial or null if unchanged.</returns>
    public static (long Version, string Sql, string Snapshot)? GenerateBucketInitial(
        DataContextBuilder options, int bucketId, string migrationDirectory, string snapshotDirectory, Type model)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(bucketId);
        ArgumentNullException.ThrowIfNull(model);
        var key = bucketId.ToString(CultureInfo.InvariantCulture);
        return GenerateCore(options, migrationDirectory, snapshotDirectory, false, false, [model],
            mappingVariant: new MappingVariant(key), bucketSchema: "bucket_" + key);
    }

    /// <summary>Generates one additive release with both public and bucket-local changes, without writing files.</summary>
    /// <remarks>Use separate goose directories and journals for public and bucket SQL.
    /// Validate BUCKET as a canonical nonnegative 32-bit integer before applying the bucket SQL.</remarks>
    /// <param name="options">The effective mapping options.</param>
    /// <param name="bucketId">The bucket mapping to project without persisting its concrete ID.</param>
    /// <param name="previousVersion">The version corresponding to the supplied snapshot.</param>
    /// <param name="previousSnapshotPath">The shared bucket Initial or subsequent mixed snapshot.</param>
    /// <param name="globalModel">The public model.</param>
    /// <param name="bucketModel">The bucket-local model.</param>
    /// <returns>The next version, two goose Up scripts and one shared target snapshot.</returns>
    public static (long Version, string GlobalSql, string BucketSql, string Snapshot) GenerateMixedBucketUpgrade(
        DataContextBuilder options, int bucketId, long previousVersion, string previousSnapshotPath,
        Type globalModel, Type bucketModel)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentOutOfRangeException.ThrowIfNegative(bucketId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(previousVersion);
        ArgumentNullException.ThrowIfNull(globalModel);
        ArgumentNullException.ThrowIfNull(bucketModel);
        var key = bucketId.ToString(CultureInfo.InvariantCulture);
        var (globalSql, bucketSql, snapshot) = PostgresMigrationDiff.GenerateMixed(options,
            ReadSnapshot(previousSnapshotPath), globalModel, bucketModel, new MappingVariant(key), "bucket_" + key);
        var packed = Pack(checked(previousVersion + 1), globalSql, snapshot);
        return (packed.Version, packed.Sql, bucketSql, packed.Snapshot);
    }

    private static (long Version, string Sql, string Snapshot)? GenerateCore(
        DataContextBuilder options, string migrationDirectory, string snapshotDirectory, bool removeObjects,
        bool requireEmptyTables, Type[] models, PostgresMigrationForeignKey? foreignKey = null,
        MappingVariant? mappingVariant = null, string? bucketSchema = null, bool idempotent = false,
        PostgresMigrationIndex? index = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(models);
        if (idempotent && removeObjects)
            throw new NotSupportedException("PostgreSQL idempotent migration generation does not support removal migrations; removals are unsupported in idempotent mode.");
        if (idempotent && bucketSchema is not null)
            throw new NotSupportedException("PostgreSQL idempotent migration generation currently supports only adding a nullable column to an existing table in ordinary mode; bucket initial generation is unsupported in idempotent mode.");
        var scripts = new Dictionary<long, string>();
        foreach (var file in Directory.EnumerateFiles(migrationDirectory, "*.sql"))
        {
            var stem = Path.GetFileNameWithoutExtension(file);
            var separator = stem.IndexOf('_');
            if (separator <= 0 || separator == stem.Length - 1
                || !long.TryParse(stem.AsSpan(0, separator), NumberStyles.None, CultureInfo.InvariantCulture, out var version)
                || version <= 0 || !scripts.TryAdd(version, stem))
                throw new InvalidDataException($"Invalid or duplicate goose migration version: '{stem}'.");
        }

        var pairing = scripts.ToDictionary(pair => pair.Value, pair => pair.Key, StringComparer.Ordinal);
        var snapshots = new Dictionary<long, string>();
        string? baselineSnapshot = null;
        foreach (var file in Directory.EnumerateFiles(snapshotDirectory, "*.json"))
        {
            var fileName = Path.GetFileName(file);
            if (string.Equals(fileName, "00000_baseline.snapshot.json", StringComparison.Ordinal))
            {
                baselineSnapshot = file;
                continue;
            }
            var stem = Path.GetFileNameWithoutExtension(file);
            if (stem.EndsWith(".snapshot", StringComparison.Ordinal))
                stem = stem[..^".snapshot".Length];
            if (!pairing.TryGetValue(stem, out var version) || !snapshots.TryAdd(version, file))
                throw new InvalidDataException($"Snapshot has no unique matching SQL migration: '{fileName}'.");
        }

        if (bucketSchema is not null)
        {
            var table = PostgresMigrationSchema.Project(models[0], options, mappingVariant);
            if (!string.Equals(table.Schema, bucketSchema, StringComparison.Ordinal))
                throw new NotSupportedException("Shared PostgreSQL Initial requires a matching bucket-local schema mapping.");
            var template = table with { Schema = PostgresMigrationDiff.BucketTemplate };
            var snapshotText = PostgresMigrationForeignKeys.Snapshot([template], []);
            if (scripts.Count != 0)
            {
                if (scripts.Count == 1 && snapshots.TryGetValue(1, out var file)
                    && string.Equals(ReadSnapshot(file), snapshotText, StringComparison.Ordinal))
                    return null;
                throw new NotSupportedException("Shared PostgreSQL history supports only an unchanged Initial snapshot.");
            }

            // No mapped identifier may introduce an additional goose substitution.
            if (PostgresMigrationSchema.CreateTable(table).Contains('$'))
                throw new NotSupportedException("Shared PostgreSQL Initial does not support dollar signs in mapped identifiers.");
            var sql = "-- +goose Up\n-- +goose envsub on\n" + PostgresMigrationSchema.CreateTable(template)
                + "\n-- +goose envsub off\n";
            return Pack(1, sql, snapshotText);
        }

        if (scripts.Count == 0)
        {
            if (baselineSnapshot is not null)
            {
                var baseline = ReadSnapshot(baselineSnapshot);
                var baselineMigration = removeObjects
                    ? PostgresMigrationDiff.GenerateRemovals(options, baseline, models, mappingVariant)
                    : PostgresMigrationDiff.Generate(options, baseline, models, requireEmptyTables, foreignKey, mappingVariant, idempotent, index);
                return baselineMigration is { } baselineArtifacts ? Pack(1, baselineArtifacts.Sql, baselineArtifacts.Snapshot) : null;
            }

            if (removeObjects)
                throw new InvalidOperationException("A removal migration requires existing managed history.");
            var tables = models.Select(model => PostgresMigrationSchema.Project(model, options, mappingVariant))
                .OrderBy(table => table.Schema, StringComparer.Ordinal).ThenBy(table => table.Table, StringComparer.Ordinal).ToArray();
            PostgresMigrationDiff.Index(tables);
            if (idempotent)
                throw new NotSupportedException($"PostgreSQL idempotent migration generation currently supports only adding a nullable column to an existing table; creating table '{tables[0].Table}' is unsupported in idempotent mode. Generate the initial migration without the idempotent opt-in or write it manually.");
            var statements = tables.Select(PostgresMigrationSchema.CreateTable).ToList();
            PostgresMigrationForeignKeys.Add(tables, [], foreignKey, statements);
            return Pack(1, "-- +goose Up\n" + string.Join("\n", statements) + "\n",
                PostgresMigrationForeignKeys.Snapshot(tables, foreignKey is null ? [] : [foreignKey]));
        }

        if (baselineSnapshot is not null)
        {
            var unpaired = scripts.Where(pair => !snapshots.ContainsKey(pair.Key)).OrderBy(pair => pair.Key).ToArray();
            if (unpaired.Length != 0)
                throw new InvalidDataException($"Migration SQL has no matching snapshot: '{unpaired[0].Value}'.");
        }

        if (snapshots.Count == 0)
            throw new InvalidDataException("Existing SQL history has no managed snapshot.");

        var snapshot = ReadSnapshot(snapshots[snapshots.Keys.Max()]);
        var migration = removeObjects
            ? PostgresMigrationDiff.GenerateRemovals(options, snapshot, models, mappingVariant)
            : PostgresMigrationDiff.Generate(options, snapshot, models, requireEmptyTables, foreignKey, mappingVariant, idempotent, index);
        return migration is { } artifacts ? Pack(checked(scripts.Keys.Max() + 1), artifacts.Sql, artifacts.Snapshot) : null;
    }

    private static (string FileName, string Snapshot) GenerateSnapshotOnlyCore(
        DataContextBuilder options, string migrationDirectory, string snapshotDirectory, long? requestedVersion,
        MappingVariant? mappingVariant, Type[] models, PostgresMigrationForeignKey? requestedKey = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(models);

        var scripts = new Dictionary<long, string>();
        if (Directory.Exists(migrationDirectory))
        {
            foreach (var file in Directory.EnumerateFiles(migrationDirectory, "*.sql"))
            {
                var stem = Path.GetFileNameWithoutExtension(file);
                var separator = stem.IndexOf('_');
                if (separator <= 0 || separator == stem.Length - 1
                    || !long.TryParse(stem.AsSpan(0, separator), NumberStyles.None, CultureInfo.InvariantCulture, out var version)
                    || version <= 0 || !scripts.TryAdd(version, stem))
                    throw new InvalidDataException($"Invalid or duplicate goose migration version: '{stem}'.");
            }
        }

        var sqlStems = new HashSet<string>(scripts.Values, StringComparer.Ordinal);
        var snapshotsByStem = new Dictionary<string, string>(StringComparer.Ordinal);
        string? baselineSnapshot = null;
        var jsonCount = 0;
        if (Directory.Exists(snapshotDirectory))
        {
            foreach (var file in Directory.EnumerateFiles(snapshotDirectory, "*.json"))
            {
                jsonCount++;
                var fileName = Path.GetFileName(file);
                if (string.Equals(fileName, "00000_baseline.snapshot.json", StringComparison.Ordinal))
                {
                    baselineSnapshot = file;
                    continue;
                }
                var stem = Path.GetFileNameWithoutExtension(file);
                if (stem.EndsWith(".snapshot", StringComparison.Ordinal))
                    stem = stem[..^".snapshot".Length];
                if (!sqlStems.Contains(stem) || !snapshotsByStem.TryAdd(stem, file))
                    throw new InvalidDataException($"Snapshot has no unique matching SQL migration: '{fileName}'.");
            }
        }

        if (requestedVersion is null && scripts.Count == 0 && jsonCount == 0)
            return ("00000_baseline.snapshot.json", BuildSnapshot(options, models, mappingVariant, null, requestedKey));

        if (scripts.Count == 0 && baselineSnapshot is not null && requestedVersion is null)
            throw new InvalidOperationException(
                $"Baseline snapshot already exists: '{Path.GetFileName(baselineSnapshot)}'. Baseline snapshot-only requires empty migration and snapshot directories.");

        string targetStem;
        long targetVersion;
        if (requestedVersion is { } selectedVersion)
        {
            if (!scripts.TryGetValue(selectedVersion, out var selectedStem))
                throw new InvalidOperationException(
                    $"No SQL migration with version {selectedVersion} was found in '{migrationDirectory}'.");
            targetStem = selectedStem;
            targetVersion = selectedVersion;
            if (snapshotsByStem.TryGetValue(targetStem, out var existing))
                throw new InvalidOperationException(
                    $"Snapshot already exists for SQL migration '{targetStem}': '{Path.GetFileName(existing)}'.");
        }
        else
        {
            var unpaired = scripts.Where(pair => !snapshotsByStem.ContainsKey(pair.Value))
                .OrderBy(pair => pair.Key).ToArray();
            if (unpaired.Length == 0)
            {
                if (scripts.Count > 0)
                {
                    var top = scripts.OrderBy(pair => pair.Key).Last();
                    throw new InvalidOperationException(
                        $"Snapshot already exists for SQL migration '{top.Value}': '{Path.GetFileName(snapshotsByStem[top.Value])}'; no unpaired SQL migration was found in '{migrationDirectory}'.");
                }

                throw new InvalidOperationException(
                    $"No unpaired SQL migration was found in '{migrationDirectory}'. Add the next manual SQL migration or use empty migration and snapshot directories to create a baseline snapshot.");
            }
            if (unpaired.Length > 1)
            {
                var names = string.Join(", ", unpaired.Select(pair => $"'{pair.Value}.sql'"));
                throw new InvalidOperationException(
                    $"Multiple unpaired SQL migrations were found ({names}); specify --version to select the target SQL migration.");
            }

            targetVersion = unpaired[0].Key;
            targetStem = unpaired[0].Value;
        }

        var highest = scripts.Keys.Max();
        if (targetVersion != highest)
            throw new InvalidDataException(
                $"Invalid migration history: target SQL migration '{targetStem}' is not the highest version ({highest}). Snapshot-only requires the unpaired target at the top of the history.");

        foreach (var pair in scripts.Where(pair => pair.Key != targetVersion))
        {
            if (!snapshotsByStem.ContainsKey(pair.Value))
                throw new InvalidDataException(
                    $"Invalid migration history: SQL migration '{pair.Value}' has no matching snapshot.");
        }

        string? previousSnapshotPath = null;
        if (scripts.Count > 0)
        {
            var previous = scripts.Where(pair => pair.Key != targetVersion)
                .OrderBy(pair => pair.Key).LastOrDefault();
            if (previous.Value is not null)
                previousSnapshotPath = snapshotsByStem[previous.Value];
            else if (baselineSnapshot is not null)
                previousSnapshotPath = baselineSnapshot;
        }

        return (targetStem + ".snapshot.json",
            BuildSnapshot(options, models, mappingVariant, previousSnapshotPath, requestedKey));
    }

    private static string BuildSnapshot(
        DataContextBuilder options, Type[] models, MappingVariant? mappingVariant,
        string? previousSnapshotPath, PostgresMigrationForeignKey? requestedKey)
    {
        var tables = models.Select(model => PostgresMigrationSchema.Project(model, options, mappingVariant))
            .OrderBy(table => table.Schema, StringComparer.Ordinal).ThenBy(table => table.Table, StringComparer.Ordinal).ToArray();
        PostgresMigrationDiff.Index(tables);
        var keys = Array.Empty<PostgresMigrationForeignKey>();
        var indexes = Array.Empty<PostgresMigrationIndex>();
        if (previousSnapshotPath is not null)
        {
            using var json = JsonDocument.Parse(ReadSnapshot(previousSnapshotPath));
            var root = json.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                throw new JsonException("Expected a PostgreSQL schema snapshot object.");
            if (!root.TryGetProperty("Provider", out var provider) || provider.ValueKind != JsonValueKind.String
                || provider.GetString() != "postgresql" || !root.TryGetProperty("Tables", out _))
                throw new JsonException("Expected a PostgreSQL migration snapshot.");
            if (root.TryGetProperty("ForeignKeys", out var keysElement))
                keys = keysElement.Deserialize<PostgresMigrationForeignKey[]>()
                    ?? throw new JsonException("Expected PostgreSQL foreign keys.");
            if (root.TryGetProperty("Indexes", out var indexesElement))
                indexes = PostgresMigrationIndexes.Previous(tables,
                    indexesElement.Deserialize<PostgresMigrationIndex[]>()
                    ?? throw new JsonException("Expected PostgreSQL indexes."), "previous snapshot");
        }

        var statements = new List<string>();
        keys = PostgresMigrationForeignKeys.Add(tables, keys, requestedKey, statements);
        var snapshot = PostgresMigrationForeignKeys.Snapshot(tables, keys, indexes);
        if (snapshot.Length > PostgresMigrationDiff.MaxSnapshotLength)
            throw new InvalidOperationException("PostgreSQL target snapshot exceeds 1,048,576 UTF-16 code units.");
        return snapshot;
    }

    private static (long Version, string Sql, string Snapshot) Pack(long version, string sql, string snapshot)
    {
        if (snapshot.Length > PostgresMigrationDiff.MaxSnapshotLength)
            throw new InvalidOperationException("PostgreSQL target snapshot exceeds 1,048,576 UTF-16 code units.");
        return (version, sql, snapshot);
    }

    private static string ReadSnapshot(string path)
    {
        using var reader = new StreamReader(path, new UTF8Encoding(false, true), detectEncodingFromByteOrderMarks: false);
        var buffer = new char[PostgresMigrationDiff.MaxSnapshotLength + 1];
        var count = reader.ReadBlock(buffer);
        if (count > PostgresMigrationDiff.MaxSnapshotLength)
            throw new InvalidDataException("PostgreSQL snapshot exceeds 1,048,576 UTF-16 code units.");
        return new string(buffer, 0, count);
    }
}
