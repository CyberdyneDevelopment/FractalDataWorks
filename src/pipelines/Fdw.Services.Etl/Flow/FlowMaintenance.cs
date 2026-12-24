using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Flow;
using Fdw.Services.EtlGateway;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Flow;

/// <summary>A step that maintains a data store through the ETL gateway (FDW-10373). A purge is repeated until a batch is not full.</summary>
/// <remarks>The gateway holds the caller to the DataEngineer role.</remarks>
public sealed class FlowMaintenance : IFlowStep
{
    private readonly IEtlGateway _gateway;
    private readonly string _dataStore;
    private readonly Func<FlowVariables, IGenericResult<IMaintenanceCommand>> _command;
    private readonly string? _resultVariable;
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="FlowMaintenance"/> class.</summary>
    /// <param name="name">The step's name.</param>
    /// <param name="gateway">The ETL gateway.</param>
    /// <param name="dataStore">The data store.</param>
    /// <param name="command">Makes the command from the variables when the step runs.</param>
    /// <param name="resultVariable">A declared variable set to the rows deleted; null for none.</param>
    /// <param name="logger">The logger.</param>
    public FlowMaintenance(
        string name,
        IEtlGateway gateway,
        string dataStore,
        Func<FlowVariables, IGenericResult<IMaintenanceCommand>> command,
        string? resultVariable,
        ILogger? logger = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(dataStore);
        Name = name;
        _gateway = gateway;
        _dataStore = dataStore;
        _command = command;
        _resultVariable = resultVariable;
        _logger = logger ?? NullLogger.Instance;
    }

    /// <inheritdoc />
    public string Name { get; }

    /// <inheritdoc />
    public async Task<IGenericResult> Run(FlowStepContext context, CancellationToken cancellationToken = default)
    {
        // Checked before the command runs: deleted rows cannot be taken back by a variable that is not there.
        if (_resultVariable is not null)
        {
            var target = FlowVariableTarget.Check(context.Variables, Name, _resultVariable, _logger);
            if (target.IsFailure)
            {
                return target;
            }
        }

        var made = _command(context.Variables);
        if (made.IsFailure || made.Value is not { } command)
        {
            return made;
        }

        var actions = 0;
        long rows = 0;
        bool full;
        do
        {
            var ran = await _gateway.Execute(command, _dataStore, cancellationToken).ConfigureAwait(false);
            if (ran.IsFailure || ran.Value is not { } outcome)
            {
                return FlowFailures.Caused(
                    FlowMaintenanceLog.Failed(_logger, Name, command.CommandType, _dataStore, rows, FlowFailureReason.Of(ran, _logger, Name, _dataStore)), ran);
            }

            actions += outcome.Actions.Count;
            rows += outcome.Rows;
            full = command is PurgeRowsCommand purge && outcome.Rows >= purge.MostRows;
            if (command is PurgeRowsCommand)
            {
                FlowMaintenanceLog.BatchDeleted(_logger, Name, _dataStore, outcome.Rows);
            }
        }
        while (full);

        FlowMaintenanceLog.Finished(_logger, Name, command.CommandType, _dataStore, actions, rows);
        if (_resultVariable is not null)
        {
            // An Int32 while it fits, as the setting asks of the variable; a larger count is kept whole.
            context.Variables.TrySet(_resultVariable, rows <= int.MaxValue ? (object)(int)rows : rows);
        }

        return GenericResult.Success();
    }
}
