using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Results;

namespace Fdw.Services.Connections.Abstractions;

/// <summary>
/// Interface for connections capable of executing data commands with container metadata.
/// Extends IGenericConnection - uses base Execute methods.
/// </summary>
/// <remarks>
/// <para>
/// IDataConnection accepts IDataCommand with IStorageContainer metadata passed by DataGateway.
/// </para>
/// <para>
/// Implementations use IDataCommandTranslator internally to convert IDataCommand to IConnectionCommand.
/// </para>
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IDataConnection : IGenericConnection
{
    /// <summary>
    /// Gets a value indicating whether this connection carries a query's grouping and aggregates into the
    /// store (a GROUP BY the database runs), rather than ignoring them.
    /// </summary>
    /// <value>
    /// <see langword="false"/> unless the connection says otherwise. A caller that sends an aggregation to a
    /// connection that does not ask for this would get back ungrouped rows, so it refuses first.
    /// </value>
    bool AggregatesInStore { get; }

    /// <summary>
    /// Gets a value indicating whether this connection carries a query's joins into the store (one statement the store runs, FDW-6969), rather
    /// than refusing them.
    /// </summary>
    /// <value>
    /// <see langword="false"/> unless the connection says otherwise. A planner that would push a join of two containers into one query asks
    /// this first, and leaves the join in memory for a connection that does not.
    /// </value>
    bool JoinsInStore { get; }

    /// <summary>
    /// Executes a data command against the unified container.
    /// </summary>
    /// <typeparam name="T">The expected return type.</typeparam>
    /// <param name="command">The data command to execute.</param>
    /// <param name="container">The unified container node (provided by DataGateway). Because
    /// <see cref="IDataContainer"/> derives from <see cref="IStorageContainer"/>, the connection
    /// reads schema, physical location, format, metadata, and keys off this one type.</param>
    /// <param name="cancellationToken">Cancellation token for the operation.</param>
    /// <returns>A result containing the typed execution outcome.</returns>
    Task<Result<T>> Execute<T>(IDataCommand command, IDataContainer container, CancellationToken cancellationToken = default);

    /// <summary>
    /// Executes a data command against the unified container.
    /// </summary>
    /// <param name="command">The data command to execute.</param>
    /// <param name="container">The unified container node (provided by DataGateway). Because
    /// <see cref="IDataContainer"/> derives from <see cref="IStorageContainer"/>, the connection
    /// reads schema, physical location, format, metadata, and keys off this one type.</param>
    /// <param name="cancellationToken">Cancellation token for the operation.</param>
    /// <returns>A result containing the execution outcome.</returns>
    Task<Result> Execute(IDataCommand command, IDataContainer container, CancellationToken cancellationToken = default);

    /// <summary>
    /// Executes a data command and materializes the result rows as objects of <paramref name="elementType"/>.
    /// </summary>
    /// <remarks>
    /// Reflection-free alternative to <c>Execute&lt;IEnumerable&lt;T&gt;&gt;</c> when the element type is only
    /// known at runtime (e.g. the configuration cascade loading a typed child collection): the connection
    /// picks the element's generated mapper by type and returns the rows as objects, so the caller does
    /// not close a generic with <c>MakeGenericMethod</c>.
    /// </remarks>
    /// <param name="command">The data command to execute.</param>
    /// <param name="container">The unified container node (provided by DataGateway).</param>
    /// <param name="elementType">The element type whose generated mapper materializes each row.</param>
    /// <param name="cancellationToken">Cancellation token for the operation.</param>
    /// <returns>A result containing the materialized rows as objects.</returns>
    Task<Result<IEnumerable<object>>> Execute(IDataCommand command, IDataContainer container, Type elementType, CancellationToken cancellationToken = default);
}
