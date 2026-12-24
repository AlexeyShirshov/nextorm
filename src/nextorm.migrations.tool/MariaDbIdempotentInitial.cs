using System.Text.Json;
using NextORM.Core;
using NextORM.MariaDb;

namespace NextORM.Migrations.Tool;

internal static class MariaDbIdempotentInitial
{
    internal static (long Version, string Sql, string Snapshot)? Generate(
        DataContextBuilder options, string migrations, string snapshots, Type[] models)
    {
        if (Directory.EnumerateFiles(migrations, "*.sql").Any()
            || Directory.EnumerateFiles(snapshots, "*.json").Any()
            || models.Length != 1)
            throw Unsupported();

        // Reuse the ordinary offline projection and snapshot, but never emit its unguarded SQL.
        var initial = MariaDbMigrationHistory.Generate(options, migrations, snapshots, false, models);
        if (initial is not { Version: 1 } artifacts)
            throw Unsupported();
        using var snapshot = JsonDocument.Parse(artifacts.Snapshot);
        var tables = snapshot.RootElement.GetProperty("Tables");
        if (tables.GetArrayLength() != 1)
            throw Unsupported();
        var table = tables[0];
        var columns = table.GetProperty("Columns");
        if (table.GetProperty("Schema").GetString() != "" || columns.GetArrayLength() != 1)
            throw Unsupported();
        var column = columns[0];
        var tableName = table.GetProperty("Table").GetString()!;
        var columnName = column.GetProperty("Name").GetString()!;
        if (!IsSimpleName(tableName) || !IsSimpleName(columnName) || column.GetProperty("Type").GetString() != "int"
            || column.GetProperty("Nullable").GetBoolean() || !column.GetProperty("Key").GetBoolean())
            throw Unsupported();

        // Serialized apply with CREATE and catalog visibility for the target database.
        // With insufficient column visibility an existing table fails the definition check.
        var sql = $"""
            -- +goose NO TRANSACTION
            -- +goose Up
            -- +goose StatementBegin
            BEGIN NOT ATOMIC
                IF NOT EXISTS (
                    SELECT 1 FROM information_schema.TABLES
                    WHERE BINARY TABLE_SCHEMA = BINARY DATABASE() AND BINARY TABLE_NAME = '{tableName}'
                ) THEN
                    CREATE TABLE `{tableName}` (`{columnName}` int NOT NULL, PRIMARY KEY (`{columnName}`)) ENGINE=InnoDB;
                ELSEIF NOT EXISTS (
                    SELECT 1 FROM information_schema.TABLES
                    WHERE BINARY TABLE_SCHEMA = BINARY DATABASE() AND BINARY TABLE_NAME = '{tableName}'
                      AND TABLE_TYPE = 'BASE TABLE' AND ENGINE = 'InnoDB'
                ) OR (SELECT COUNT(*) FROM information_schema.COLUMNS
                    WHERE BINARY TABLE_SCHEMA = BINARY DATABASE() AND BINARY TABLE_NAME = '{tableName}') <> 1
                  OR NOT EXISTS (
                    SELECT 1 FROM information_schema.COLUMNS
                    WHERE BINARY TABLE_SCHEMA = BINARY DATABASE() AND BINARY TABLE_NAME = '{tableName}'
                      AND BINARY COLUMN_NAME = '{columnName}' AND ORDINAL_POSITION = 1
                      AND COLUMN_TYPE IN ('int', 'int(11)') AND IS_NULLABLE = 'NO' AND COLUMN_DEFAULT IS NULL
                      AND COLUMN_KEY = 'PRI' AND EXTRA = '' AND IS_GENERATED = 'NEVER'
                ) OR (SELECT COUNT(*) FROM information_schema.TABLE_CONSTRAINTS
                    WHERE BINARY TABLE_SCHEMA = BINARY DATABASE() AND BINARY TABLE_NAME = '{tableName}') <> 1
                  OR (SELECT COUNT(*) FROM information_schema.STATISTICS
                    WHERE BINARY TABLE_SCHEMA = BINARY DATABASE() AND BINARY TABLE_NAME = '{tableName}') <> 1
                  OR NOT EXISTS (
                    SELECT 1 FROM information_schema.STATISTICS
                    WHERE BINARY TABLE_SCHEMA = BINARY DATABASE() AND BINARY TABLE_NAME = '{tableName}'
                      AND INDEX_NAME = 'PRIMARY' AND BINARY COLUMN_NAME = '{columnName}' AND SEQ_IN_INDEX = 1
                      AND NON_UNIQUE = 0 AND SUB_PART IS NULL AND INDEX_TYPE = 'BTREE'
                ) THEN
                    SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'NextORM idempotent migration conflict: incompatible MariaDB Initial table {tableName}.';
                END IF;
            END;
            -- +goose StatementEnd
            """ + "\n";
        return (artifacts.Version, sql, artifacts.Snapshot);
    }

    private static bool IsSimpleName(string value)
    {
        if (value.Length is < 1 or > 64 || !(value[0] is >= 'a' and <= 'z' or '_'))
            return false;
        return value.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '_');
    }

    private static NotSupportedException Unsupported() =>
        new("MariaDB idempotent generation requires empty migration history and one ordinary unqualified table with a single int primary key and simple lowercase identifiers.");
}
