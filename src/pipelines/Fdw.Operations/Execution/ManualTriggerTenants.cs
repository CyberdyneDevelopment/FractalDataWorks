using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Logging;
using Fdw.Results;
using Fdw.Services.Settings;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Operations.Execution;

/// <summary>Reads the server setting <c>ManualTriggerRecordsTenantOf</c> and answers the choice it states (<see cref="IManualTriggerTenants"/>).</summary>
/// <remarks>
/// The order is the active server row, then the value the operations service option declares or a host overrides. A read that fails is a failure and never the
/// declared value, and a value that is none of <see cref="RunTenantChoices"/> is a failure naming the choices.
/// </remarks>
public sealed class ManualTriggerTenants : IManualTriggerTenants
{
    private readonly IExecutionReachFacts _facts;
    private readonly ILogger<ManualTriggerTenants> _logger;

    /// <summary>Initializes a new instance of the <see cref="ManualTriggerTenants"/> class.</summary>
    /// <param name="facts">Reads the setting.</param>
    /// <param name="logger">The logger.</param>
    public ManualTriggerTenants(IExecutionReachFacts facts, ILogger<ManualTriggerTenants>? logger = null)
    {
        _facts = facts;
        _logger = logger ?? NullLogger<ManualTriggerTenants>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IRunTenantChoice>> Current(CancellationToken cancellationToken = default)
    {
        var value = await _facts.ValueOf(SettingDefinitions.ManualTriggerRecordsTenantOf, cancellationToken).ConfigureAwait(false);
        if (!value.HasSucceeded(out var valueValue))
            return value.PassUp<IRunTenantChoice>();

        var choice = RunTenantChoices.ByName(valueValue!);
        return ReferenceEquals(choice, RunTenantChoices.NotFound)
            ? Failure.From(OperationsLog<ManualTriggerTenants>.ManualTriggerChoiceUnknown(
                _logger, SettingDefinitions.ManualTriggerRecordsTenantOf, valueValue!, string.Join(", ", RunTenantChoices.All().Select(option => option.Name).Order(StringComparer.Ordinal))))
            : Result<IRunTenantChoice>.Succeeded(choice);
    }
}
