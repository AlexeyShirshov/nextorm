namespace NextORM.Core;

/// <summary>
/// Immutable IR view of a DML mutation command. Mutation models are not part of query plan identity,
/// but every DML entry point still completes this analysis before rendering, result issuance or
/// execution; embedded query roots are prepared before this view becomes ready.
/// </summary>
internal readonly struct MutationIrCommand
{
    internal MutationIrCommand(MutationCommand command)
    {
        StatementType = command.StatementType;
        EntityType = command.EntityType;
        MappingVariant = command.MappingVariant;
        RouteSources = command.RouteSources;
        ReturningColumns = command.ReturningColumns;
        OutputInto = command.OutputInto;
        TargetName = command switch
        {
            InsertCommand insert => insert.TableName,
            UpdateCommand update => update.TableName,
            DeleteCommand delete => delete.TableName,
            TruncateCommand truncate => truncate.TableName,
            MergeCommand merge => merge.TableName,
            CreateTableAsCommand createTableAs => createTableAs.TargetName,
            CreateTempViewCommand createTempView => createTempView.Name,
            DropTableCommand dropTable => dropTable.TargetName,
            SqliteFts5Command fts5 => fts5.TableName,
            _ => null,
        };
        FilterKind = command switch
        {
            InsertCommand { Source: not null } => "select",
            InsertCommand => "values",
            UpdateCommand { Keys: { Count: > 0 } } => "keys",
            UpdateCommand => "predicate",
            DeleteCommand { Condition: not null } => "predicate",
            DeleteCommand { BoundedKeys: not null } => "bounded",
            DeleteCommand { Keys: { Count: > 0 } } => "keys",
            DeleteCommand => "all",
            UpdateJoinCommand => "join",
            DeleteJoinCommand => "join",
            MergeCommand => "merge",
            CreateTableAsCommand => "select",
            CreateTempViewCommand => "select",
            _ => "statement",
        };
        HasEmbeddedQuery = command switch
        {
            InsertCommand { Source: not null } => true,
            UpdateCommand => true,
            DeleteCommand { Condition: not null } => true,
            UpdateJoinCommand => true,
            DeleteJoinCommand => true,
            MergeCommand { Source: not null } or MergeCommand { Registry: not null } => true,
            CreateTableAsCommand => true,
            CreateTempViewCommand => true,
            _ => false,
        };
    }

    internal MutationIrCommand(BulkInsertCommand command)
    {
        StatementType = SqlStatementType.Insert;
        EntityType = command.EntityType;
        MappingVariant = command.Options.MappingVariant;
        RouteSources = null;
        ReturningColumns = null;
        OutputInto = null;
        TargetName = command.TableName;
        FilterKind = "bulk";
        HasEmbeddedQuery = false;
    }

    internal SqlStatementType StatementType { get; }
    internal Type EntityType { get; }
    internal MappingVariant MappingVariant { get; }
    internal IReadOnlyList<Type>? RouteSources { get; }
    internal IReadOnlyList<IPropertyMetadata>? ReturningColumns { get; }
    internal OutputIntoClause? OutputInto { get; }
    internal string? TargetName { get; }
    internal string FilterKind { get; }
    internal bool HasEmbeddedQuery { get; }
}

/// <summary>Prepared IR analysis owned by a mutation command for one DML statement.</summary>
internal sealed class MutationAnalysis
{
    internal MutationAnalysis(MutationCommand command) => Roots = new MutationIrCommand(command);

    internal MutationAnalysis(BulkInsertCommand command) => Roots = new MutationIrCommand(command);

    internal MutationIrCommand Roots { get; }
}
