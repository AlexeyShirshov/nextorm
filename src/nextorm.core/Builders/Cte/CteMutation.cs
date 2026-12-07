namespace NextORM.Core;

/// <summary>
/// Tagged carrier for the data-modifying statement that forms the body of a common table expression.
/// Wraps the mutation command together with the prepared query its embedded dependencies live on, so the
/// CTE hoister can order the declarations a later CTE body depends on. The command's
/// <see cref="MutationCommand.StatementType"/> identifies the body kind (<c>INSERT</c>, <c>UPDATE</c>,
/// <c>DELETE</c>, multi-table <c>UPDATE</c> or multi-table <c>DELETE</c>).
/// <para>
/// A bulk-insert CTE body is <b>deferred</b>: composing the CTE builds only the value-free insert shape,
/// so the application's source is not enumerated at composition. The real <c>INSERT ... VALUES</c>
/// command is materialized at preparation/execution time, after the executing context has authorized
/// the operation, and on every execution that renders the statement.
/// </para>
/// </summary>
internal sealed class CteMutation
{
    private readonly MutationCommand? _command;
    private readonly InsertCommand? _shape;
    private readonly Func<DataContext, object?, InsertCommand>? _materialize;
    private readonly Func<object>? _captureSnapshot;
    private readonly DataContext? _context;

    /// <summary>Creates a data-modifying CTE body carrier.</summary>
    /// <param name="command">The mutation that forms the CTE body.</param>
    internal CteMutation(MutationCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        _command = command;
        Source = DependencyOf(command);
    }

    /// <summary>
    /// Creates a deferred bulk-insert CTE body: <paramref name="shape"/> describes the written/returned
    /// columns without any source values, and <paramref name="materialize"/> builds the real insert from
    /// the application's source when the statement is prepared or executed.
    /// </summary>
    /// <param name="shape">The value-free insert shape used for metadata and access requirements.</param>
    /// <param name="materialize">Builds the real insert command for the executing context.</param>
    /// <param name="captureSnapshot">Captures a preparation-time source snapshot when prepared without an access interceptor.</param>
    /// <param name="context">The context that owns the bulk builder and will execute the CTE.</param>
    internal CteMutation(InsertCommand shape, Func<DataContext, object?, InsertCommand> materialize, Func<object> captureSnapshot, DataContext context)
    {
        ArgumentNullException.ThrowIfNull(shape);
        ArgumentNullException.ThrowIfNull(materialize);
        ArgumentNullException.ThrowIfNull(captureSnapshot);
        ArgumentNullException.ThrowIfNull(context);
        _shape = shape;
        _materialize = materialize;
        _captureSnapshot = captureSnapshot;
        _context = context;
        Source = null;
    }

    /// <summary>The mutation that forms the CTE body.</summary>
    internal MutationCommand Command => Materialize(_context);

    /// <summary>
    /// Materializes the deferred body against the context that is about to render it. A non-deferred
    /// body ignores the argument. The executing context (not the composition context) owns the
    /// insertion filters and properties for a deferred bulk insert.
    /// </summary>
    internal MutationCommand Materialize(DataContext? context, object? snapshot = null) => _command ?? _materialize!(context ?? _context!, snapshot);

    /// <summary>Captures a preparation-time snapshot of the deferred source without binding row filters.</summary>
    internal object CaptureSnapshot()
        => _captureSnapshot?.Invoke()
        ?? throw new InvalidOperationException("Cannot capture a source snapshot for a non-deferred CTE mutation.");

    /// <summary>
    /// The value-free command used to collect access requirements and route sources. For a deferred
    /// bulk insert this is the zero-row shape, so collecting requirements never enumerates the source.
    /// </summary>
    internal MutationCommand RequirementsCommand => (MutationCommand?)_command ?? _shape!;

    /// <summary>True when the real insert body still has to be materialized from the application's source.</summary>
    internal bool IsDeferred => _materialize is not null;

    /// <summary>The entity type written by the CTE body, available without materializing a deferred source.</summary>
    internal Type EntityType => _command?.EntityType ?? _shape!.EntityType;

    internal string?[]? InsertReturningAliases { get; set; }

    /// <summary>
    /// The prepared query carrying the body's CTE dependencies, or <see langword="null"/> when the body
    /// declares none. Resolved from the command kind: the <c>INSERT ... SELECT</c> source of an
    /// <see cref="InsertCommand"/>, the predicate of an <see cref="UpdateCommand"/> or
    /// <see cref="DeleteCommand"/>, or the joined source of a multi-table
    /// <see cref="UpdateJoinCommand"/>/<see cref="DeleteJoinCommand"/>. A deferred bulk insert carries
    /// no server-side source, so it is always <see langword="null"/>.
    /// </summary>
    internal QueryCommand? Source { get; }

    private static QueryCommand? DependencyOf(MutationCommand command) => command switch
    {
        InsertCommand insert => insert.Source,
        UpdateCommand update => update.Source,
        DeleteCommand delete => delete.Condition,
        UpdateJoinCommand updateJoin => updateJoin.Source,
        DeleteJoinCommand deleteJoin => deleteJoin.Source,
        _ => null,
    };
}
