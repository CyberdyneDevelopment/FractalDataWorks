using System;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>What a maintenance scenario made and saw.</summary>
internal sealed class MaintenanceState
{
    private Permission? _person;
    private Guid? _pipelineId;
    private ExecutionRecord? _fire;
    private ExecutionRecord? _run;

    internal string Pipeline { get; } = $"ScenarioMaintenance{Guid.NewGuid():N}";

    internal string Schedule { get; } = $"ScenarioMaintenanceSchedule{Guid.NewGuid():N}";

    internal bool PipelineMade => _pipelineId is not null;

    internal bool ScheduleMade { get; set; }

    internal Permission Person
    {
        get => _person ?? throw new InvalidOperationException("The scenario does not say who maintains the data store.");
        set => _person = value;
    }

    internal Guid PipelineId
    {
        get => _pipelineId ?? throw new InvalidOperationException("The scenario uses the maintenance pipeline before it makes one.");
        set => _pipelineId = value;
    }

    internal ExecutionRecord Fire
    {
        get => _fire ?? throw new InvalidOperationException("The scenario checks a fire before its schedule fires.");
        set => _fire = value;
    }

    internal ExecutionRecord Run
    {
        get => _run ?? throw new InvalidOperationException("The scenario checks a run before it finds one.");
        set => _run = value;
    }
}
