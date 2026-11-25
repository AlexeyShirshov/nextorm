namespace NextORM.Core;

/// <summary>A PostgreSQL physical tuple identifier, not a stable logical row key.</summary>
public readonly struct PgTid
{
    /// <summary>Creates a tuple identifier from its stored block and offset fields.</summary>
    /// <param name="blockNumber">The zero-based block number.</param>
    /// <param name="offsetNumber">The stored line-pointer number, normally one-based.</param>
    public PgTid(uint blockNumber, ushort offsetNumber)
    {
        BlockNumber = blockNumber;
        OffsetNumber = offsetNumber;
    }

    /// <summary>Gets the stored block number.</summary>
    public uint BlockNumber { get; }

    /// <summary>Gets the stored line-pointer number, not a byte offset.</summary>
    public ushort OffsetNumber { get; }
}
