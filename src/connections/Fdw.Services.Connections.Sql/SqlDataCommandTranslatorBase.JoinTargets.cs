using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Commands.Data.Abstractions;
using Fdw.Commands.Data.Logging;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Services.Connections.Abstractions;
using Microsoft.Extensions.Logging;
using Fdw.Results;

namespace Fdw.Services.Connections.Sql;

// What every SQL translator shares about where a join's target container is (FDW-8945): the path a join states, and the names a statement cannot tell apart.
public abstract partial class SqlDataCommandTranslatorBase<TCommand>
{
    /// <summary>
    /// Finds the database path of a join's target when the join states the path it is in (FDW-8945), or when only another data store of the connection holds the target
    /// (FDW-9967), for a translator that otherwise places the target in the queried container's own path.
    /// </summary>
    /// <param name="primary">The queried container.</param>
    /// <param name="join">A join <see cref="JoinRefusal"/> accepted.</param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <returns>
    /// The path and no refusal for a join that states a path that holds the container, and for one that states none whose target only another data store of the connection
    /// holds; neither for a join that states none and whose target the queried container's store holds, or that no store of the connection holds, which the translator
    /// places as it always did; and a refusal when the stated path holds no such container (<c>JoinTargetNotInPath</c>), when the name is more than one table
    /// (<c>JoinTargetNotOneTable</c>), the container is not one of a data store, or its path is not a database path.
    /// </returns>
    protected static (IGenericMessage? Refusal, IDatabasePath? Path) StatedJoinTarget(IStorageContainer primary, IJoinExpression join, ILogger<SqlDataCommandTranslatorBase<TCommand>> logger)
    {
        if (join.TargetPathName is not { } pathName)
            return primary is IDataContainer { Parent.Store: ISiblingDataStores { Siblings.Count: > 0 } } anchor ? SiblingJoinTarget(anchor, join.TargetContainerName, logger) : (null, null);

        if (primary is not IDataContainer queried)
            return (QueryCommandLog<SqlDataCommandTranslatorBase<TCommand>>.JoinTargetPathNeedsStore(logger, primary.Name, join.TargetContainerName, pathName), null);

        var held = StoreContainers.Held(queried, join.TargetContainerName, pathName);
        if (held.Count == 0)
            return (QueryCommandLog<SqlDataCommandTranslatorBase<TCommand>>.JoinTargetNotInPath(logger, primary.Name, join.TargetContainerName, pathName, StoreContainers.PathsHolding(queried, join.TargetContainerName)), null);

        return OneTable(queried, join.TargetContainerName, held, logger);
    }

    // Where a join that states no path reads its target, when the queried container's own store does not hold it: the one table another store of the connection holds under the name (FDW-9967).
    private static (IGenericMessage? Refusal, IDatabasePath? Path) SiblingJoinTarget(IDataContainer anchor, string target, ILogger<SqlDataCommandTranslatorBase<TCommand>> logger)
    {
        var held = StoreContainers.Held(anchor, target, null);
        return held.Count == 0 || held.Any(container => ReferenceEquals(container.Parent.Store, anchor.Parent.Store))
            ? (null, null)
            : OneTable(anchor, target, held, logger);
    }

    private static (IGenericMessage? Refusal, IDatabasePath? Path) OneTable(IDataContainer anchor, string target, IReadOnlyList<IDataContainer> held, ILogger<SqlDataCommandTranslatorBase<TCommand>> logger)
    {
        if (held.Count > 1)
            return (QueryCommandLog<SqlDataCommandTranslatorBase<TCommand>>.JoinTargetNotOneTable(logger, anchor.Name, target, StoreContainers.Listed(anchor, held)), null);

        return held[0].Path is IDatabasePath path
            ? (null, path)
            : (QueryCommandLog<SqlDataCommandTranslatorBase<TCommand>>.JoinTargetNotDatabasePath(logger, anchor.Name, target), null);
    }

    // The first join whose target carries the name the statement already writes for another of its containers: the queried container or an earlier join's target.
    // Every column of the statement is qualified by its container's name (FDW-8945), so a second container of the name cannot be told from the first. A gathered join
    // is read under its own alias, not its container's name, so it is not one of them.
    [ReturnsResultCodes(22040)]
    private static IGenericMessage? JoinNameCollision(IReadOnlyList<IJoinExpression> joins, string containerName, ILogger<SqlDataCommandTranslatorBase<TCommand>> logger)
    {
        var named = new HashSet<string>(StringComparer.Ordinal) { containerName };
        foreach (var join in joins.Where(join => join.Gathered is null))
        {
            if (!named.Add(join.TargetContainerName))
                return QueryCommandLog<SqlDataCommandTranslatorBase<TCommand>>.JoinTargetNameCollides(logger, containerName, join.TargetContainerName);
        }

        return null;
    }
}
