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

    // Packed DML roots (issue #550): assignment/where expressions registered at preparation so
    // DML rendering compiles from IR cursors through the single rootless entry, exactly like
    // SELECT clauses. Null program = no packable DML roots (bulk insert / plain forms).
    internal PackedShapeTokens? Program { get; private set; }
    internal ShapeCapture[] Captures { get; private set; } = [];
    internal object?[] Handles { get; private set; } = [];
    internal System.Linq.Expressions.Expression[] SlotSources { get; private set; } = [];
    internal ShapeTokenWriter.ExpressionRoot[] ExpressionRoots { get; private set; } = [];
    internal PackedShapeTokens.Cursor?[] AssignmentValueCursors { get; private set; } = [];
    internal PackedShapeTokens.Cursor?[] JoinTargetCursors { get; private set; } = [];
    internal PackedShapeTokens.Cursor?[] JoinValueCursors { get; private set; } = [];
    internal PackedShapeTokens.Cursor?[] ReturningItemCursors { get; private set; } = [];
    internal PackedShapeTokens.Cursor? WhereCursor { get; private set; }
    private QueryAnalysis? _shim;

    internal void PackRoots(MutationCommand command)
    {
        var expressions = new List<(System.Linq.Expressions.Expression Expr, Action<PackedShapeTokens.Cursor?> Assign)>();
        switch (command)
        {
            case UpdateCommand update:
                AssignmentValueCursors = new PackedShapeTokens.Cursor?[update.Assignments.Count];
                for (var i = 0; i < update.Assignments.Count; i++)
                {
                    if (update.Assignments[i].Kind == UpdateValueKind.Expression && update.Assignments[i].Expression is { } valueExpr)
                    {
                        var index = i;
                        expressions.Add((valueExpr, cursor => AssignmentValueCursors[index] = cursor));
                    }
                }
                break;
            case UpdateJoinCommand updateJoin:
                JoinTargetCursors = new PackedShapeTokens.Cursor?[updateJoin.Assignments.Count];
                JoinValueCursors = new PackedShapeTokens.Cursor?[updateJoin.Assignments.Count];
                for (var i = 0; i < updateJoin.Assignments.Count; i++)
                {
                    var index = i;
                    var assignment = updateJoin.Assignments[i];
                    expressions.Add((assignment.Target, cursor => JoinTargetCursors[index] = cursor));
                    if (assignment.Kind != UpdateValueKind.Constant && assignment.Value is { } valueExpr)
                        expressions.Add((valueExpr, cursor => JoinValueCursors[index] = cursor));
                }
                if (updateJoin.ReturningProjection is { } updateReturning)
                    PackReturningItems(updateReturning, expressions);
                break;
            case DeleteJoinCommand deleteJoin:
                if (deleteJoin.ReturningProjection is { } deleteReturning)
                    PackReturningItems(deleteReturning, expressions);
                break;
        }

        if (expressions.Count == 0)
            return;

        var writer = ShapeTokenWriter.RentAnalysis();
        try
        {
            foreach (var (expression, assign) in expressions)
            {
                var before = writer.Roots?.Count ?? 0;
                if (writer.WriteExpressionRoot(expression) && writer.Roots is { } roots && roots.Count > before)
                    assign(roots[before].Start);
            }

            Program = writer.ToPacked();
            Captures = writer.TakeCaptures(0) ?? [];
            Handles = writer.HandleCount == 0 ? [] : new object?[writer.HandleCount];
            writer.CopyHandlesTo(Handles);
            SlotSources = writer.SlotSources.ToArray();
            ExpressionRoots = writer.Roots?.ToArray() ?? [];
        }
        finally
        {
            writer.ReturnAnalysis();
        }
    }

    // Registers the joined RETURNING projection items as packed roots, in the exact enumeration
    // order SqlBuilder.MakeJoinReturning renders them (same SqlBuilder helper, no second list).
    // An enumeration the renderer would reject (unsupported body shape, unresolvable identity slot)
    // packs nothing: the render path re-enumerates and surfaces the same error there, so preparation
    // never changes which exception a caller sees.
    private void PackReturningItems(
        System.Linq.Expressions.LambdaExpression projection,
        List<(System.Linq.Expressions.Expression Expr, Action<PackedShapeTokens.Cursor?> Assign)> expressions)
    {
        List<(System.Linq.Expressions.Expression Expression, string Name)> items;
        try
        {
            items = SqlBuilder.EnumerateReturningMembers(projection);
        }
        catch (Exception ex) when (ex is NotSupportedException or QueryPreparationException)
        {
            return;
        }

        ReturningItemCursors = new PackedShapeTokens.Cursor?[items.Count];
        for (var i = 0; i < items.Count; i++)
        {
            var index = i;
            expressions.Add((items[i].Expression, cursor => ReturningItemCursors[index] = cursor));
        }
    }

    /// <summary>
    /// A compiler-shaped view of this DML analysis: the rootless compiler reads captures,
    /// handles, slot sources and the packed body through QueryAnalysis members, so the DML
    /// program is presented through a shim carrying exactly those fields plus a dummy
    /// execution-context command (joins/cache defaults; slot evaluation of captured values
    /// does not consult it beyond the external-source reader, which stays expression-based).
    /// </summary>
    internal QueryAnalysis ToQueryAnalysisShim()
    {
        if (_shim is not null)
            return _shim;

        var shim = (QueryAnalysis)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(QueryAnalysis));
        SetBacking(shim, "Body", Program);
        SetBacking(shim, "Shape", Program);
        SetBacking(shim, "Captures", Captures);
        SetBacking(shim, "Handles", Handles);
        SetBacking(shim, "SlotSources", SlotSources);
        typeof(QueryAnalysis).GetField("_expressions", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .SetValue(shim, ExpressionRoots);
        var dummyCommand = (QueryCommand)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(QueryCommand));
        SetBacking(shim, "CommandRef", dummyCommand);
        SetBacking(shim, "Result", PreparationResult.FromAnalysis(shim, null));
        _shim = shim;
        return shim;
    }

    private static void SetBacking(object target, string propertyName, object? value)
        => target.GetType().GetField($"<{propertyName}>k__BackingField", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .SetValue(target, value);
}
