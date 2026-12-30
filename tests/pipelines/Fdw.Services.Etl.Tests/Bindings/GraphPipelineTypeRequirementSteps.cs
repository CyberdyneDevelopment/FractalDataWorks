using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Services.Abstractions;
using Fdw.Services.Etl.Graphs;
using Microsoft.Extensions.Logging.Abstractions;
using Reqnroll;
using Xunit;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>The steps of GraphPipelineTypeRequirements.feature (FDW-3865, FDW-4488, FDW-4588, FDW-6244, FDW-7323, FDW-9495): the requirements the real option declares.</summary>
[Binding]
internal sealed class GraphPipelineTypeRequirementSteps
{
    private IReadOnlyList<(string Service, string? Code)> _required = [];

    // A service as the feature writes it: its name, and a generic one's arguments in angle brackets.
    private static string Written(Type service) => service.IsGenericType
        ? $"{service.Name[..service.Name.IndexOf('`', StringComparison.Ordinal)]}<{string.Join(", ", service.GetGenericArguments().Select(Written))}>"
        : service.Name;

    [When("the requirements of the graph pipeline type are read")]
    public void TheRequirementsAreRead() =>
        _required = [.. new GraphPipelineType().Requirements.Select(requirement => (Written(requirement.Service), requirement.Message(NullLogger<ServiceRequirement>.Instance).Code))];

    [Then("they are exactly these, each with its code:")]
    public void TheyAreExactly(DataTable table) =>
        Assert.Equal(
            table.Rows.Select(row => (row["service"], (string?)row["code"])).OrderBy(pair => pair.Item1, StringComparer.Ordinal),
            _required.OrderBy(pair => pair.Service, StringComparer.Ordinal));
}
