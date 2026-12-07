using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Commands.Data.Abstractions;
using Fdw.Commands.Data.Logging;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Services.Connections.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Connections.Sql;

// What every SQL translator shares about where a join's target container is (FDW-8945): the path a join states, and the names a statement cannot tell apart.
public abstract partial class SqlDataCommandTranslatorBase<TCommand>
{
    /// <summary>
    /// Finds the database path of a join's target when the join states the path it is in (FDW-8945), for a translator that otherwise places the target in the queried
    /// container's own path.
    /// </summary>
    /// <param name="primary">The queried container.</param>
    /// <param name="join">A join <see cref="JoinRefusal"/> accepted.</param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <returns>
    /// The path and no refusal for a join that states a path that holds the container; neither for a join that states none, which the translator places as it always did;
    /// and a refusal when the stated path holds no such container (<c>JoinTargetNotInPath</c>), the container is not one of a data store, or its path is not a database path.
    /// </returns>
    protected static (IGenericMessage? Refusal, IDatabasePath? Path) StatedJoinTarget(IStorageContainer primary, IJoinExpression join, ILogger logger)
    {
        if (join.TargetPathName is not { } pathName)
            return (null, null);

        if (primary is not IDataContainer queried)
            return (QueryCommandLog.JoinTargetPathNeedsStore(logger, primary.Name, join.TargetContainerName, pathName), null);

        var held = StoreContainers.Held(queried, join.TargetContainerName, pathName);
        if (held.Count == 0)
            return (QueryCommandLog.JoinTargetNotInPath(logger, primary.Name, join.TargetContainerName, pathName, StoreContainers.PathsHolding(queried, join.TargetContainerName)), null);

        return held[0].Path is IDatabasePath target
            ? (null, target)
            : (QueryCommandLog.JoinTargetNotDatabasePath(logger, primary.Name, join.TargetContainerName), null);
    }

    // The first join whose target carries the name the statement already writes for another of its containers: the queried container or an earlier join's target.
    // Every column of the statement is qualified by its container's name (FDW-8945), so a second container of the name cannot be told from the first. A gathered join
    // is read under its own alias, not its container's name, so it is not one of them.
    private static IGenericMessage? JoinNameCollision(IReadOnlyList<IJoinExpression> joins, string containerName, ILogger logger)
    {
        var named = new HashSet<string>(StringComparer.Ordinal) { containerName };
        foreach (var join in joins.Where(join => join.Gathered is null))
        {
            if (!named.Add(join.TargetContainerName))
                return QueryCommandLog.JoinTargetNameCollides(logger, containerName, join.TargetContainerName);
        }

        return null;
    }
}
