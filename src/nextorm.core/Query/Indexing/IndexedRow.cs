namespace NextORM.Core;

/// <summary>
/// One row of a positionally numbered sequence: the source <see cref="Item"/> and its 1-based
/// <see cref="Index"/> over the source's final ordering. Produced by
/// <see cref="EntityBuilder{TEntity}.Index"/> and <see cref="QueryCommand{TResult}.Index"/> and
/// materialized from an engine-rendered <c>row_number()</c> window.
/// </summary>
/// <typeparam name="T">The element type of the numbered source.</typeparam>
public sealed class IndexedRow<T>
{
    /// <summary>Creates the numbered row.</summary>
    /// <param name="item">The source row.</param>
    /// <param name="index">The 1-based position of <paramref name="item"/> in the source's final ordering.</param>
    public IndexedRow(T item, int index)
    {
        Item = item;
        Index = index;
    }

    /// <summary>The source row.</summary>
    public T Item { get; }

    /// <summary>The 1-based position of <see cref="Item"/> in the source's final ordering.</summary>
    public int Index { get; }
}
