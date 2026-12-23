namespace NextORM.Core;

/// <summary>
/// Marks an exclusive row-source component that preserves paging semantics itself (for example by
/// applying the page inside its derived source and numbering the page rows). The engine's generic
/// exclusive-reshape compatibility guard allows paging only for such a component.
/// </summary>
internal interface IExclusiveRowSourceSupportsPaging
{
}
