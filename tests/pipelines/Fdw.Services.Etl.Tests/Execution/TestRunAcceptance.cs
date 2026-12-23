using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Execution;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Hosts.Abstractions;
using Fdw.Services.Hosts.Configuration;
using Fdw.Services.Pipelines.Abstractions.Runs;
using Fdw.Services.Settings;
using Microsoft.Extensions.Hosting;
using Moq;

namespace Fdw.Services.Etl.Tests.Execution;

/// <summary>The real <see cref="PipelineRunAcceptance"/> over a transaction that keeps what it is given (FDW-10386).</summary>
[ExcludeFromCodeCoverage]
internal sealed class TestRunAcceptance
{
    private readonly Mock<IExecutionItemTransactions> _transactions = new();
    private readonly Mock<IDataGatewayTransaction> _unit = new();

    /// <summary>Initializes a new instance of the <see cref="TestRunAcceptance"/> class.</summary>
    public TestRunAcceptance()
    {
        _unit.Setup(u => u.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Callback((IDataCommand command, DataStoreTarget _, CancellationToken _) => Written.Add(command))
            .ReturnsAsync(GenericResult<int>.Success(1));
        _transactions
            .Setup(t => t.Write(It.IsAny<ExecutionItemWrite>(), It.IsAny<Func<IDataGatewayTransaction, CancellationToken, Task<IGenericResult>>>(), It.IsAny<CancellationToken>()))
            .Returns(async (ExecutionItemWrite item, Func<IDataGatewayTransaction, CancellationToken, Task<IGenericResult>> rows, CancellationToken token) =>
            {
                Items.Add(item);
                var written = await rows(_unit.Object, token);
                return written.IsFailure
                    ? written.ToNewResult<HeldExecutionItem>()
                    : GenericResult<HeldExecutionItem>.Success(new HeldExecutionItem(Mock.Of<IExecutionItem>(), Guid.Empty, null));
            });
    }

    /// <summary>Gets the execution items written.</summary>
    public List<ExecutionItemWrite> Items { get; } = [];

    /// <summary>Gets the commands run with them.</summary>
    public List<IDataCommand> Written { get; } = [];

    /// <summary>Makes the acceptance.</summary>
    /// <param name="tracker">The execution tracker.</param>
    /// <param name="gateways">The data gateways.</param>
    /// <param name="pipelineRuns">The host's pipeline run settings.</param>
    /// <param name="slot">The slot.</param>
    /// <param name="inHand">The runs in hand.</param>
    /// <returns>The acceptance.</returns>
    public PipelineRunAcceptance Create(IExecutionTracker tracker, IDataGatewayProvider gateways, IHostPipelineRuns pipelineRuns, string slot, PipelineRunsInHand inHand)
    {
        var accessor = new Mock<IAuthenticationContextAccessor>();
        accessor.SetupProperty(a => a.Current);
        var environment = new Mock<IHostEnvironment>();
        environment.SetupGet(e => e.ApplicationName).Returns(pipelineRuns.HostName);
        var hosts = new Mock<IHostConfigurationProvider>();
        hosts.Setup(h => h.Get(pipelineRuns.HostName, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IHostImplementationConfiguration>.Success(new HostImplementationConfiguration { Id = Guid.NewGuid(), Name = pipelineRuns.HostName }));
        return new PipelineRunAcceptance(
            tracker, _transactions.Object, gateways, pipelineRuns, hosts.Object, accessor.Object, environment.Object, TestRunOrigins.Create(pipelineRuns.HostName, slot),
            TestRunOrigins.Role(slot), Mock.Of<IEffectiveSettingsProvider>(), inHand, TimeProvider.System);
    }
}
