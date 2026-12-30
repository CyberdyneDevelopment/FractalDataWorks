using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Data.Abstractions.Logging;

/// <summary>
/// MessageLogging for <see cref="Mappers.PocoMappers.PocoMapperBase"/> construction.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("MAPPER")]
public static partial class PocoMapperBaseLog<T>
{
    /// <summary>Traces a generated POCO mapper being constructed (compile-time discovery via [TypeOption]).</summary>
    [MessageLogging(EventId = 11005, Level = LogLevel.Trace,
        Message = "[PocoMapperBase] Registering mapper for '{typeFullName}' targeting '{targetTypeName}'")]
    public static partial IGenericMessage MapperRegistering(ILogger<T> logger, string typeFullName, string targetTypeName);

    /// <summary>Refuses to set a mapped property that is init-only (FDW-8590): it can only be set in an object initializer, so a read or a save that must set it cannot.</summary>
    [MessageLogging(EventId = 60310, Level = LogLevel.Error,
        Message = "Property '{columnName}' of '{targetTypeName}' was not set: it is init-only, and a mapper can set it only by building the whole object. Give it a setter",
        ClientMessage = "A property of a configuration type could not be set, because it is init-only")]
    public static partial IGenericMessage PropertyNotSettable(ILogger<T> logger, string targetTypeName, string columnName);
}
