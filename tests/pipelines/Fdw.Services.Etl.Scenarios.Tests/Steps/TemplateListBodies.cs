using System;

namespace Fdw.Services.Etl.Scenarios.Tests.Steps;

/// <summary>The request bodies of the templates list scenarios (FDW-8857).</summary>
internal static class TemplateListBodies
{
    // The version of a template is the moment it was fixed (ITemplatePipelineConfiguration.TemplateVersion is a DateTimeOffset), so the body states a date-time value.
    private static readonly DateTimeOffset Version = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);

    // The graph pipeline of the abstract scenarios with the three members that make it a template; the rest is what a graph pipeline states.
    internal static object Template(string name, Guid organization) => new
    {
        name,
        orgId = organization,
        implementation = "Graph",
        isEnabled = true,
        linkCapacity = 10,
        maxParallelRuns = 1,
        overflowBehavior = "Refuse",
        isTemplate = true,
        templateName = name,
        templateVersion = Version,
        components = new[] { AbstractPipelineBodies.Source() },
        links = Array.Empty<object>(),
        dropped = new[] { new { component = "read", node = "output" } },
        intendedFlows = Array.Empty<object>(),
    };

    internal static object Tag(string name, Guid organization) => new { name, ownerKind = "Organization", ownerId = organization };
}
