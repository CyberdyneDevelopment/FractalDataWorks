using System;
using System.Collections.Generic;
using Fdw.Commands.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Pipelines;
using Fdw.Services.Pipelines.Clients.Abstractions;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>What one scenario of a component's id holds.</summary>
internal sealed class ComponentIdentityScenario
{
    public GraphPipelineConfiguration Stored { get; } = new() { Name = "load" };

    public GraphPipelineConfiguration? Written { get; set; }

    public GraphPayload? Read { get; set; }

    public List<Guid> Stated { get; } = [];

    public PipelineServiceConfigurationProvider? Domain { get; set; }

    public ConfigurationWriteScope? Unit { get; set; }

    public List<(IDataCommand Command, DataStoreTarget Target)> Sent { get; } = [];

    public IReadOnlyList<Guid> Removed { get; } = [Guid.Parse("81200000-0000-4000-8000-000000000001"), Guid.Parse("81200000-0000-4000-8000-000000000002")];

    public IGenericResult? Released { get; set; }
}
