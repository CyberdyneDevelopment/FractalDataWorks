using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Commands.Data.Logging;

/// <summary>
/// MessageLogging for <see cref="QueryCommand{T}"/> construction.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("CMDDATA")]
public static partial class QueryCommandLog<T>
{
    /// <summary>Traces a query command being constructed.</summary>
    [MessageLogging(EventId = 11008, Level = LogLevel.Trace,
        Message = "[QueryCommand] Created for entity type '{entityType}'")]
    public static partial IGenericMessage CommandCreated(ILogger<T> logger, string entityType);

    /// <summary>Logs that a query joins by a name that is no join type (FDW-5099): refused, never written into the statement.</summary>
    [MessageLogging(EventId = 22030, Level = LogLevel.Error,
        Message = "Query on container '{containerName}' joins by '{joinType}', which is not a join type; use one of: {joinTypes}",
        ClientMessage = "The query on '{containerName}' joins by '{joinType}', which is not a join type; use one of: {joinTypes}")]
    public static partial IGenericMessage JoinTypeNotRecognised(ILogger<T> logger, string containerName, string joinType, string joinTypes);

    /// <summary>Logs that a query joins by a join type the store's queries do not perform (FDW-5099).</summary>
    [MessageLogging(EventId = 22031, Level = LogLevel.Error,
        Message = "Query on container '{containerName}' joins by '{joinType}', which this store's queries do not perform; use one of: {joinTypes}",
        ClientMessage = "The query on '{containerName}' joins by '{joinType}', which this store's queries do not perform; use one of: {joinTypes}")]
    public static partial IGenericMessage JoinTypeNotPerformed(ILogger<T> logger, string containerName, string joinType, string joinTypes);

    /// <summary>
    /// Logs that a query's join conditions do not fit its join type (FDW-5099): a join on a condition has none, or a join of every row with
    /// every row has some.
    /// </summary>
    [MessageLogging(EventId = 22032, Level = LogLevel.Error,
        Message = "Query on container '{containerName}' joins by '{joinType}' with {conditionCount} join conditions; a join on a condition needs at least one, and a join of every row with every row takes none",
        ClientMessage = "The query on '{containerName}' joins by '{joinType}' with {conditionCount} join conditions; a join on a condition needs at least one, and a join of every row with every row takes none")]
    public static partial IGenericMessage JoinConditionsDoNotFit(ILogger<T> logger, string containerName, string joinType, int conditionCount);

    /// <summary>Logs that a union names a container or column that is not a plain name (FDW-6946): refused, never written into the statement.</summary>
    [MessageLogging(EventId = 22033, Level = LogLevel.Error,
        Message = "Query on container '{containerName}' stacks a union that names '{identifier}', which is not a plain name",
        ClientMessage = "The query on '{containerName}' stacks a union that names '{identifier}', which is not a plain name")]
    public static partial IGenericMessage UnionIdentifierInvalid(ILogger<T> logger, string containerName, string identifier);

    /// <summary>
    /// Logs that the branches of a union do not give the same columns in the same order (FDW-6946): every branch of a union gives every column of
    /// the first, in its order, so a row of one is a row of the others.
    /// </summary>
    [MessageLogging(EventId = 22034, Level = LogLevel.Error,
        Message = "Query on container '{containerName}' stacks branch '{branch}' with columns ({columns}), which are not the first branch's ({expected})",
        ClientMessage = "The query on '{containerName}' stacks branch '{branch}' with columns ({columns}), which are not the first branch's ({expected})")]
    public static partial IGenericMessage UnionBranchesDoNotFit(ILogger<T> logger, string containerName, string branch, string columns, string expected);

    /// <summary>Logs that a union stacks a container its store does not declare exactly once (FDW-6946).</summary>
    [MessageLogging(EventId = 22035, Level = LogLevel.Error,
        Message = "Query on container '{containerName}' stacks container '{branch}', which its data store declares {count} times, in the paths [{paths}]; it must be declared once",
        ClientMessage = "The query on '{containerName}' stacks container '{branch}', which its data store declares {count} times, in the paths [{paths}]; it must be declared once")]
    public static partial IGenericMessage UnionContainerNotDeclaredOnce(ILogger<T> logger, string containerName, string branch, int count, string paths);

    /// <summary>
    /// Logs that a query pages a union and states no order (FDW-6946): stacked rows have no one declared order to page by, so the order is the
    /// caller's to state and none is guessed.
    /// </summary>
    [MessageLogging(EventId = 22036, Level = LogLevel.Error,
        Message = "Query on container '{containerName}' pages a union and states no order to page by",
        ClientMessage = "The query on '{containerName}' pages a union and states no order to page by")]
    public static partial IGenericMessage UnionPagedWithoutOrder(ILogger<T> logger, string containerName);

    /// <summary>Logs that a query states a union together with joins or a grouping (FDW-6946): a union stacks rows and does neither.</summary>
    [MessageLogging(EventId = 22037, Level = LogLevel.Error,
        Message = "Query on container '{containerName}' states a union with {joinCount} joins and grouping {grouped}; a union stacks rows and does neither",
        ClientMessage = "The query on '{containerName}' states a union with {joinCount} joins and grouping {grouped}; a union stacks rows and does neither")]
    public static partial IGenericMessage UnionWithJoinsOrGrouping(ILogger<T> logger, string containerName, int joinCount, bool grouped);

    /// <summary>Logs that a query gathers joined rows under a join type other than a left or an inner join (FDW-8143).</summary>
    [MessageLogging(EventId = 22038, Level = LogLevel.Error,
        Message = "Query on container '{containerName}' gathers joined rows under a '{joinType}' join; gathered rows are joined by Left or Inner",
        ClientMessage = "The query on '{containerName}' gathers joined rows under a '{joinType}' join; gathered rows are joined by Left or Inner")]
    public static partial IGenericMessage GatheredJoinTypeNotPerformed(ILogger<T> logger, string containerName, string joinType);

    /// <summary>Logs that a query gathers joined rows over a store whose queries cannot put them together (FDW-8143).</summary>
    [MessageLogging(EventId = 22039, Level = LogLevel.Error,
        Message = "Query on container '{containerName}' gathers joined rows, which '{store}' cannot put together",
        ClientMessage = "The query on '{containerName}' gathers joined rows, which its store cannot put together")]
    public static partial IGenericMessage GatheredJoinNotSupported(ILogger<T> logger, string containerName, string store);

    /// <summary>Logs that a join's target has the name another container of the statement has (FDW-8945): every column is qualified by its container's name, so the two could not be told apart.</summary>
    [MessageLogging(EventId = 22040, Level = LogLevel.Error,
        Message = "Query on container '{containerName}' joins container '{target}', whose name the statement already uses for another of its containers; the statement qualifies each column by its container's name and cannot tell them apart",
        ClientMessage = "The query on '{containerName}' joins container '{target}', whose name the statement already uses for another of its containers; the statement qualifies each column by its container's name and cannot tell them apart")]
    public static partial IGenericMessage JoinTargetNameCollides(ILogger<T> logger, string containerName, string target);

    /// <summary>Logs that a union states a path that does not hold the container it stacks (FDW-8945).</summary>
    [MessageLogging(EventId = 22041, Level = LogLevel.Error,
        Message = "Query on container '{containerName}' stacks container '{branch}' in the path '{pathName}', which does not hold it; the paths that hold it are [{paths}]",
        ClientMessage = "The query on '{containerName}' stacks container '{branch}' in the path '{pathName}', which does not hold it; the paths that hold it are [{paths}]")]
    public static partial IGenericMessage UnionContainerNotInPath(ILogger<T> logger, string containerName, string branch, string pathName, string paths);

    /// <summary>Logs that a join states a path that does not hold its target container (FDW-8945).</summary>
    [MessageLogging(EventId = 22042, Level = LogLevel.Error,
        Message = "Query on container '{containerName}' joins container '{target}' in the path '{pathName}', which does not hold it; the paths that hold it are [{paths}]",
        ClientMessage = "The query on '{containerName}' joins container '{target}' in the path '{pathName}', which does not hold it; the paths that hold it are [{paths}]")]
    public static partial IGenericMessage JoinTargetNotInPath(ILogger<T> logger, string containerName, string target, string pathName, string paths);

    /// <summary>Logs that a join's target name is more than one table among the data stores of the queried container's connection (FDW-9967).</summary>
    [MessageLogging(EventId = 22045, Level = LogLevel.Error,
        Message = "Query on container '{containerName}' joins container '{target}', which is more than one table on its connection, in the paths [{paths}]; a join names its target once",
        ClientMessage = "The query on '{containerName}' joins container '{target}', which is more than one table on its connection, in the paths [{paths}]; a join names its target once")]
    public static partial IGenericMessage JoinTargetNotOneTable(ILogger<T> logger, string containerName, string target, string paths);

    /// <summary>Logs that a join states a path though the queried container is not one of a data store, so there is no store to find the path in (FDW-8945).</summary>
    [MessageLogging(EventId = 22043, Level = LogLevel.Error,
        Message = "Query on container '{containerName}' joins container '{target}' in the path '{pathName}', but the queried container is not one of a data store and holds no paths to find it in",
        ClientMessage = "The query on '{containerName}' joins container '{target}' in the path '{pathName}', but the queried container is not one of a data store and holds no paths to find it in")]
    public static partial IGenericMessage JoinTargetPathNeedsStore(ILogger<T> logger, string containerName, string target, string pathName);

    /// <summary>Logs that a join's target container is in a path that is not a database path (FDW-8945).</summary>
    [MessageLogging(EventId = 22044, Level = LogLevel.Error,
        Message = "Query on container '{containerName}' joins container '{target}', which is not in a database path",
        ClientMessage = "The query on '{containerName}' joins container '{target}', which is not in a database path")]
    public static partial IGenericMessage JoinTargetNotDatabasePath(ILogger<T> logger, string containerName, string target);
}
