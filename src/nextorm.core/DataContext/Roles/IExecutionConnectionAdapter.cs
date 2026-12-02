using System.Data.Common;

namespace NextORM.Core;

// An owning connection may open a driver connection through a separate public lifetime owner.
// Prepared leases and transaction binding must use that physical connection's identity.
internal interface IExecutionConnectionAdapter
{
    DbConnection ExecutionConnection { get; }
}
