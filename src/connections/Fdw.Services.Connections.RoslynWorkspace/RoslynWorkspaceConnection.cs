using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Connections;
using Fdw.Services.Connections.RoslynWorkspace.Abstractions;
using Fdw.Services.Connections.RoslynWorkspace.Abstractions.Logging;
using Fdw.Workspace.Roslyn;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Connections.RoslynWorkspace;

/// <summary>
/// RoslynWorkspace connection implementation.
/// Holds an <see cref="IRoslynWorkspace"/> internally and exposes only
/// <see cref="IRoslynWorkspaceClient"/> to consumers — per the closed-door decision in §2.
/// </summary>
/// <remarks>
/// Inherits <c>ConnectionBase&lt;IRoslynWorkspaceCommand, ...&gt;</c> so the DataGateway-routed
/// command path remains wirable in 1.2.0 if the canary experiment succeeds.
/// No concrete <see cref="IRoslynWorkspaceCommand"/> types ship in 1.1.1 — connectors call
/// <see cref="Client"/> directly per the §1.1 canary experiment.
/// </remarks>
public sealed class RoslynWorkspaceConnection
    : ConnectionBase<IRoslynWorkspaceCommand, RoslynWorkspaceConnectionConfiguration, RoslynWorkspaceConnection>,
      IRoslynWorkspaceConnection
{
    private static readonly IDataCommandTranslator<IRoslynWorkspaceCommand> _nullTranslator =
        new NullRoslynWorkspaceTranslator();

    private readonly IRoslynWorkspaceClient _client;
    private readonly ILogger<RoslynWorkspaceConnection> _logger;

    /// <inheritdoc />
    public string SolutionPath { get; }

    /// <inheritdoc />
    public RoslynWorkspaceModeBase Mode { get; }

    /// <inheritdoc />
    public IRoslynWorkspaceClient Client => _client;

    /// <summary>
    /// Initializes a Live-mode connection that holds the workspace resident.
    /// </summary>
    /// <param name="configuration">The typed body configuration for this Roslyn workspace connection.</param>
    /// <param name="workspace">The resident Roslyn workspace.</param>
    /// <param name="mode">The workspace mode (Live, Snapshot, etc.).</param>
    /// <param name="connectionName">The connection name from the parent IConnectionImplementationConfiguration header.</param>
    /// <param name="logger">Logger; falls back to NullLogger if null.</param>
    public RoslynWorkspaceConnection(
        RoslynWorkspaceConnectionConfiguration configuration,
        IRoslynWorkspace workspace,
        RoslynWorkspaceModeBase mode,
        string connectionName,
        ILogger<RoslynWorkspaceConnection>? logger)
        : base(logger, configuration)
    {
        _logger = logger ?? NullLogger<RoslynWorkspaceConnection>.Instance;
        SolutionPath = configuration.SolutionPath;
        Mode = mode;
        _client = new RoslynWorkspaceClient(workspace, connectionName, logger);
        RoslynWorkspaceConnectionLog<RoslynWorkspaceConnection>.Created(_logger, connectionName, mode.Name, configuration.SolutionPath);
    }

    /// <inheritdoc />
    protected override IDataCommandTranslator<IRoslynWorkspaceCommand> GetTranslator(string commandType)
    {
        return _nullTranslator;
    }

    /// <inheritdoc />
    [ReturnsResultCodes(21000)]
    protected override Task<Result<T>> Execute<T>(
        IRoslynWorkspaceCommand command,
        IStorageContainer container,
        CancellationToken cancellationToken)
    {
        return Task.FromResult<Result<T>>(
            Failure.From(RoslynWorkspaceConnectionLog<RoslynWorkspaceConnection>.FactoryValidationFailed(
                    _logger, Name,
                    "DataGateway commands are not supported by RoslynWorkspaceConnection in 1.1.1; use IRoslynWorkspaceClient")));
    }

    /// <inheritdoc />
    [ReturnsResultCodes(21000)]
    protected override Task<Result> Execute(
        IRoslynWorkspaceCommand command,
        IStorageContainer container,
        CancellationToken cancellationToken)
    {
        return Task.FromResult<Result>(
            Failure.From(RoslynWorkspaceConnectionLog<RoslynWorkspaceConnection>.FactoryValidationFailed(
                    _logger, Name,
                    "DataGateway commands are not supported by RoslynWorkspaceConnection in 1.1.1; use IRoslynWorkspaceClient")));
    }

    /// <inheritdoc />
    [ReturnsResultCodes]
    public override Task<Result> TestConnection(CancellationToken cancellationToken = default)
    {
        return Task.FromResult<Result>(Result.Succeeded());
    }

    // ── Private sentinel translator ────────────────────────────────────────────

    private sealed class NullRoslynWorkspaceTranslator : IDataCommandTranslator<IRoslynWorkspaceCommand>
    {
        public int Id => 0;
        public string Name => "NotFound";
        public string Category => "RoslynWorkspace";
        public string DomainName => "RoslynWorkspace";

        [ReturnsResultCodes(21000)]
        public Task<Result<IRoslynWorkspaceCommand>> Translate(
            IDataCommand command,
            IStorageContainer container,
            ILogger logger,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult<Result<IRoslynWorkspaceCommand>>(
                Failure.From(RoslynWorkspaceConnectionLog<NullRoslynWorkspaceTranslator>.FactoryValidationFailed(
                        logger.ForOwner<NullRoslynWorkspaceTranslator>(),
                        "RoslynWorkspace",
                        "DataGateway commands are not supported in 1.1.1 — use IRoslynWorkspaceClient")));
        }
    }
}
