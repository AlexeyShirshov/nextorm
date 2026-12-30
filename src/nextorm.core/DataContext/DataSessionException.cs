using System.Runtime.Serialization;

namespace NextORM.Core;

/// <summary>
/// Base type for errors raised by a <see cref="IDataSession"/>.
/// </summary>
/// <remarks>
/// The library's domain exceptions (<see cref="BuildSqlCommandException"/> and
/// <see cref="QueryPreparationException"/>) derive from this type, so callers can catch a single
/// library-wide base.
/// </remarks>
[Serializable]
public class DataSessionException : Exception
{
    /// <summary>
    /// Initializes a new instance of the <see cref="DataSessionException"/> class.
    /// </summary>
    public DataSessionException()
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="DataSessionException"/> class with a specified
    /// error message.
    /// </summary>
    /// <param name="message">The message that describes the error.</param>
    public DataSessionException(string? message) : base(message)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="DataSessionException"/> class with a specified
    /// error message and a reference to the inner exception that caused it.
    /// </summary>
    /// <param name="message">The message that describes the error.</param>
    /// <param name="innerException">The exception that is the cause of the current exception, or <see langword="null"/> if none.</param>
    public DataSessionException(string? message, Exception? innerException) : base(message, innerException)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="DataSessionException"/> class from serialized data.
    /// </summary>
    /// <param name="info">The object that holds the serialized object data.</param>
    /// <param name="context">Contextual information about the source or destination of the serialization.</param>
    [Obsolete(DiagnosticId = "SYSLIB0051")]
    protected DataSessionException(SerializationInfo info, StreamingContext context) : base(info, context)
    {
    }
}
