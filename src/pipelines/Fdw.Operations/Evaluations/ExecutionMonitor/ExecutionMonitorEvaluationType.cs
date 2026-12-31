using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Fields;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Results;
using Fdw.ServiceTypes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Operations.Evaluations.ExecutionMonitor;

/// <summary>
/// The ExecutionMonitor evaluation type (FDW-9502): whether a pipeline's runs or a schedule's fires happen, and in time. It fires when a run or fire waits past its start
/// limit, when a run runs past its expected time, when a window passes with no run, and when a due fire is not seen. It judges the PipelineWatch and ScheduleWatch subjects,
/// which the ETL host's and the scheduler host's sweeps report every SweepSeconds, and it reads only the executions contract.
/// </summary>
[Implementation(typeof(EvaluationTypes), "ExecutionMonitor")]
public sealed class ExecutionMonitorEvaluationType
    : EvaluationTypeOptionBase<IEvaluationSubject, ExecutionMonitorEvaluator, ExecutionMonitorEvaluatorFactory, ExecutionMonitorEvaluationConfiguration>
{
    /// <summary>The setting that says how many seconds pass between two passes of each sweep.</summary>
    public const string SweepSeconds = "SweepSeconds";

    // The default a host changes with ServiceTypeDefaults.Override before Register, or in its configuration under the type's key.
    private static readonly IReadOnlyDictionary<string, object> Defaults = ServiceTypeDefaults.With(EvaluationPermissions.Defaults, (SweepSeconds, 60));

    /// <summary>Initializes a new instance of the <see cref="ExecutionMonitorEvaluationType"/> class.</summary>
    public ExecutionMonitorEvaluationType()
        : base(
            "ExecutionMonitor",
            "Execution monitor",
            "Whether a pipeline's runs or a schedule's fires happen in time: late to start, past the expected run time, none in a window, or a due fire not seen.",
            judges: ["PipelineWatch", "ScheduleWatch"],
            fields: ExecutionMonitorEvaluator.Fields,
            configurationFields:
            [
                new EvaluationConfigurationField(
                    nameof(ExecutionMonitorEvaluationConfiguration.ExpectationSource), typeof(string), true, "Where the expected run time comes from.",
                    [.. ExpectationSources.All().Select(source => source.Name)]),
                new EvaluationConfigurationField(
                    nameof(ExecutionMonitorEvaluationConfiguration.StartWithinSeconds), typeof(int), false, "How long a run or fire may wait to start, in seconds.", []),
                new EvaluationConfigurationField(
                    nameof(ExecutionMonitorEvaluationConfiguration.RunWithinSeconds), typeof(int), false, "How long a run may run, in seconds, for a Stated expectation.", []),
                new EvaluationConfigurationField(
                    nameof(ExecutionMonitorEvaluationConfiguration.HistoryRunCount), typeof(int), false, "How many of the newest ended runs a History expectation reads.", []),
                new EvaluationConfigurationField(
                    nameof(ExecutionMonitorEvaluationConfiguration.SigmaMultiplier), typeof(double), false,
                    "How many standard deviations above the mean run time a History expectation expects a run to end by.", []),
                new EvaluationConfigurationField(
                    nameof(ExecutionMonitorEvaluationConfiguration.MinimumRuns), typeof(int), false, "How many ended runs a History expectation needs before it judges.", []),
                new EvaluationConfigurationField(
                    nameof(ExecutionMonitorEvaluationConfiguration.WindowEvaluationId), typeof(Guid), false, "The DateWindow evaluation whose window must hold a run.", [],
                    ConfigurationFieldKinds.ByName("Reference"), [], new ConfigurationFieldReference(ConfigurationReferenceDomains.ByName("Evaluation"), ["DateWindow"])),
            ])
    {
    }

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> DeclaredDefaults => Defaults;

    /// <inheritdoc/>
    /// <remarks>
    /// The source must be an option (<c>EvaluationConfigurationInvalid</c>) and the members must fit it (<c>ExpectationInvalid</c>, OPS-20028); a window must be an
    /// evaluation that exists (<c>WindowEvaluationNotFound</c>, OPS-31011) and is a DateWindow (<c>WindowEvaluationNotDateWindow</c>, OPS-20029).
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override async Task<Result> Check(IEvaluationConfiguration configuration, IServiceProvider services, ILogger logger, CancellationToken cancellationToken = default)
    {
        if (configuration is not ExecutionMonitorEvaluationConfiguration monitor)
        {
            return Refused(configuration.Name, nameof(ExecutionMonitorEvaluationConfiguration), "is not an ExecutionMonitor evaluation's configuration", logger);
        }

        var expectation = ExecutionMonitorChecks.Expectation(monitor, logger);
        if (!expectation.HasSucceeded(out _))
        {
            return expectation.PassUp();
        }

        if (monitor.WindowEvaluationId is not { } windowId)
        {
            return Result.Succeeded();
        }

        return (await ExecutionMonitorChecks.Window(monitor, windowId, services.GetRequiredService<IEvaluationConfigurationProvider>(), logger, cancellationToken).ConfigureAwait(false)).WithoutValue();
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The seconds between two passes of each sweep, read once into <see cref="ExecutionMonitorSettings"/>, and the subjects the sweeps read
    /// (<see cref="IExecutionMonitorSubjects"/>).
    /// </remarks>
    [ReturnsResultCodes(91010)]
    [ReturnsResultCodeRange(61033, 61034)]
    [ReturnsResultCodeRange(61036, 61037)]
    protected override Result<IHostApplicationBuilder> RegisterOwnServices(IHostApplicationBuilder builder, ILoggerFactory? loggerFactory)
    {
        var seconds = DeclaredSetting.ConfiguredCount(
            builder, ConfigurationKey, this, SweepSeconds, (loggerFactory ?? NullLoggerFactory.Instance).CreateLogger<ExecutionMonitorEvaluationType>());
        if (!seconds.HasSucceeded(out var secondsValue))
        {
            return seconds.PassUp<IHostApplicationBuilder>();
        }

        builder.Services.TryAddSingleton(new ExecutionMonitorSettings(secondsValue));
        builder.Services.TryAddScoped<IExecutionMonitorSubjects, ExecutionMonitorSubjects>();
        return Result<IHostApplicationBuilder>.Succeeded(builder);
    }
}
