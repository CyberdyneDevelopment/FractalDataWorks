using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Data.Abstractions;

/// <summary>
/// Extension methods that route a <see cref="DataGatewayCall"/> to <see cref="IDataGateway"/>
/// or <see cref="IDataGatewayTransaction"/>, keeping call sites concise.
/// </summary>
public static class DataGatewayCallExtensions
{
    /// <summary>
    /// Executes a <see cref="DataGatewayCall"/> against the gateway, returning a typed result.
    /// </summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="gateway">The gateway to execute against.</param>
    /// <param name="call">The bundled command and target.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The execution result.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static Task<Result<T>> Execute<T>(
        this IDataGateway gateway,
        DataGatewayCall call,
        CancellationToken cancellationToken = default)
        => gateway.Execute<T>(call.Command, call.Target, cancellationToken);

    /// <summary>
    /// Executes a <see cref="VectorizedDataGatewayCall{TResult}"/> against the gateway: refused when the target's store
    /// is not vectorized.
    /// </summary>
    /// <typeparam name="T">What the command answers with.</typeparam>
    /// <param name="gateway">The gateway to execute against.</param>
    /// <param name="call">The bundled vectorized command and target.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The execution result.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static Task<Result<T>> Execute<T>(
        this IDataGateway gateway,
        VectorizedDataGatewayCall<T> call,
        CancellationToken cancellationToken = default)
        => gateway.Execute(call.Command, call.Target, cancellationToken);

    /// <summary>
    /// Executes a <see cref="DataGatewayCall"/> inside the given transaction scope, returning a typed result.
    /// </summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="transaction">The active transaction scope.</param>
    /// <param name="call">The bundled command and target.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The execution result.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static Task<Result<T>> Execute<T>(
        this IDataGatewayTransaction transaction,
        DataGatewayCall call,
        CancellationToken cancellationToken = default)
        => transaction.Execute<T>(call.Command, call.Target, cancellationToken);

    /// <summary>
    /// Executes a <see cref="DataGatewayCall"/> inside the given transaction scope, returning a non-generic result.
    /// </summary>
    /// <param name="transaction">The active transaction scope.</param>
    /// <param name="call">The bundled command and target.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The execution result.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static Task<Result> Execute(
        this IDataGatewayTransaction transaction,
        DataGatewayCall call,
        CancellationToken cancellationToken = default)
        => transaction.Execute(call.Command, call.Target, cancellationToken);
}
