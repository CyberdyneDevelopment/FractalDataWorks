using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Settings;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Execution.Claims;

/// <summary>
/// What the run code does before a run starts, for a queued run and a run carried out at once alike (FDW-6939): it reads the pipeline in the run's own scope, works out what the run claims
/// (<see cref="PipelineRunClaims.For"/>), states the host and slot that claim it, and holds the claim in the operational database through <see cref="PipelineRunClaimHold"/>, waiting while another
/// run holds a key. Scoped, because it reads through the run's scope: the pipeline provider and the data gateway are the run's own.
/// </summary>
/// <param name="pipelines">Finds the pipeline the run belongs to.</param>
/// <param name="settings">The effective settings the run limits are read from.</param>
/// <param name="claims">The claim service.</param>
/// <param name="claimHolder">Holds the four settings of the claim, read when a run is claimed and not when this is made: a route builds its services while the host maps its routes, before the settings are read at start (FDW-9102).</param>
/// <param name="environment">The host's environment, which names the host.</param>
/// <param name="slot">The slot of the host's copy.</param>
/// <param name="clock">The clock the lease and the waits are measured with.</param>
/// <param name="logger">The logger.</param>
/// <param name="scheduler">The scheduler that lists the host's runs, told where each run's claim stands (FDW-8012), or null when the host has none.</param>
public sealed class PipelineRunClaiming(
    IPipelineConfigurationProvider pipelines,
    IEffectiveSettingsProvider settings,
    IPipelineRunClaimService claims,
    PipelineRunClaimSettingsHolder claimHolder,
    IHostEnvironment environment,
    ISlotRole slot,
    TimeProvider clock,
    ILogger<PipelineRunClaiming>? logger = null,
    PipelineRunScheduler? scheduler = null)
{
    private readonly ILogger<PipelineRunClaiming> _logger = logger ?? NullLogger<PipelineRunClaiming>.Instance;

    /// <summary>Initializes a new instance of the <see cref="PipelineRunClaiming"/> class over settings already in hand.</summary>
    /// <param name="pipelines">Finds the pipeline the run belongs to.</param>
    /// <param name="settings">The effective settings the run limits are read from.</param>
    /// <param name="claims">The claim service.</param>
    /// <param name="claimSettings">The four settings of the claim.</param>
    /// <param name="environment">The host's environment, which names the host.</param>
    /// <param name="slot">The slot of the host's copy.</param>
    /// <param name="clock">The clock the lease and the waits are measured with.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="scheduler">The scheduler that lists the host's runs, or null when the host has none.</param>
    public PipelineRunClaiming(
        IPipelineConfigurationProvider pipelines,
        IEffectiveSettingsProvider settings,
        IPipelineRunClaimService claims,
        PipelineRunClaimSettings claimSettings,
        IHostEnvironment environment,
        ISlotRole slot,
        TimeProvider clock,
        ILogger<PipelineRunClaiming>? logger = null,
        PipelineRunScheduler? scheduler = null)
        : this(pipelines, settings, claims, PipelineRunClaimSettingsHolder.Of(claimSettings), environment, slot, clock, logger, scheduler)
    {
    }

    /// <summary>Claims what a run needs and waits until it holds it.</summary>
    /// <param name="request">The run.</param>
    /// <param name="cancellationToken">Cancels the wait; the rows the run left waiting are released and the cancellation reaches the caller.</param>
    /// <returns>The hold, to be disposed when the run ends, or the failure that refuses the run.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<PipelineRunClaimHold>> Acquire(PipelineExecutionRequest request, CancellationToken cancellationToken = default)
    {
        var pipeline = await pipelines.Get(request.PipelineId, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        return await Acquire(request, pipeline, null, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Claims what a run needs with the pipeline, and the limits when they are given, that its start has read already.</summary>
    /// <param name="request">The run.</param>
    /// <param name="pipeline">The read of its pipeline.</param>
    /// <param name="known">The limits read for the run, or <see langword="null"/> to read them.</param>
    /// <param name="cancellationToken">Cancels the wait, as for the other form.</param>
    /// <returns>The hold, or the failure that refuses the run.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal async Task<Result<PipelineRunClaimHold>> Acquire(
        PipelineExecutionRequest request, Result<IPipelineImplementationConfiguration> pipeline, PipelineRunLimitValues? known, CancellationToken cancellationToken)
    {
        var limits = known is { } given
            ? Result<PipelineRunLimitValues>.Succeeded(given)
            : await PipelineRunLimits.Read(settings, request.TenantId, _logger, cancellationToken).ConfigureAwait(false);
        if (!limits.HasSucceeded(out var limitsValue) || limitsValue is not { } read)
            return limits.PassUp<PipelineRunClaimHold>();

        if (!pipeline.HasSucceeded(out var configuration))
        {
            // The cap and the claim key of a pipeline that could not be read are not known, so its run does not start as one that has none.
            return pipeline.PassUp<PipelineRunClaimHold>();
        }

        var claim = PipelineRunClaims.For(request, configuration, read, _logger);
        if (!claim.HasSucceeded(out var claimValue) || claimValue is not { } worked)
            return claim.PassUp<PipelineRunClaimHold>();

        var made = PipelineRunClaimRequests.Of(request, worked, (configuration as IClaimKeyPipelineConfiguration)?.ClaimKeyTemplate, environment.ApplicationName, slot.SlotName, _logger);
        if (!made.HasSucceeded(out var madeValue) || madeValue is not { } toClaim)
            return made.PassUp<PipelineRunClaimHold>();

        return await PipelineRunClaimHold.Acquire(
            scheduler is null ? claims : new ScheduledPipelineRunClaims(claims, scheduler), toClaim, claimHolder.Settings, clock, (span, token) => Task.Delay(span, clock, token), _logger,
            cancellationToken).ConfigureAwait(false);
    }
}
