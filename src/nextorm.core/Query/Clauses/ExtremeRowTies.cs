namespace NextORM.Core;

/// <summary>
/// Which rows survive a <c>SelectWhereMax</c>/<c>SelectWhereMin</c> query: <see cref="One"/> keeps a
/// single extreme row, <see cref="All"/> keeps every row tied on the extreme value.
/// </summary>
public enum ExtremeRowTies
{
    /// <summary>Keep a single row per group (the provider picks one when values tie).</summary>
    One,
    /// <summary>Keep every row tied on the extreme value.</summary>
    All,
}
