using System;
using System.Collections.Generic;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Etl.Graphs.Building;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Services.Etl.Tests.Content;

/// <summary>FDW-11040: a run parameter does not choose which pipeline a step or an answer starts.</summary>
public sealed class UnboundSettingTests
{
    public static TheoryData<string, string> Settings() => new()
    {
        { "ExecutePipeline", "pipeline" },
        { "ExecutePipeline", "targets" },
        { "Ask", "continuation" },
    };

    [Theory]
    [MemberData(nameof(Settings))]
    public void TheSaveRefusesTheBinding(string componentType, string setting)
    {
        var graph = new GraphPipelineConfiguration
        {
            Name = "Nightly",
            Components = [Bound(componentType, setting)],
            Parameters = [new PipelineParameterConfiguration { Name = "Which", ParameterType = "String" }],
        };

        SettingBindingRules.Problems(graph).ShouldContain(problem => problem.Reason.Contains("cannot be chosen by a run", StringComparison.Ordinal));
    }

    [Theory]
    [MemberData(nameof(Settings))]
    public void ARunRefusesAStoredBinding(string componentType, string setting)
    {
        var values = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase) { ["Which"] = "Payroll" };

        var applied = BoundSettings.Apply(Bound(componentType, setting), values, NullLogger<UnboundSettingTests>.Instance);

        applied.IsSuccess.ShouldBeFalse();
    }

    private static PipelineComponentConfiguration Bound(string componentType, string setting) => new()
    {
        Name = "step",
        ComponentType = componentType,
        SettingBindings = [new PipelineComponentSettingBindingConfiguration { SettingName = setting, ParameterName = "Which" }],
    };
}
