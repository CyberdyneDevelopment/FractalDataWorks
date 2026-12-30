using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Connections.Abstractions;
using Fdw.Testing.DataTests.Abstractions;
using Fdw.Testing.DataTests.Logging;

namespace Fdw.Testing.DataTests;

/// <summary>
/// Checks that a connection is configured. It does not send a read through the connection: the sources of a data set fix its data store,
/// and the store fixes its connection.
/// </summary>
[TypeOption(typeof(DataTestStepExecutors), "Connection")]
public sealed class ConnectionStepExecutor : DataTestStepExecutorBase
{
    /// <summary>Initializes a new instance of the <see cref="ConnectionStepExecutor"/> class.</summary>
    public ConnectionStepExecutor()
        : base("Connection", typeof(DataTestConnectionStep)) { }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override async Task<Result> Execute(
        IDataTestStep step, DataTestRunContext context, CancellationToken cancellationToken = default)
    {
        var typed = (DataTestConnectionStep)step;
        return (await context.Connections.Get(typed.Connection, cancellationToken).ConfigureAwait(false)).WhenAbsent(
            () => Failure.From(DataTestRunLog<DataTestRunContext>.ConnectionNotConfigured(context.Logger, typed.Connection))).WithoutValue();
    }
}
