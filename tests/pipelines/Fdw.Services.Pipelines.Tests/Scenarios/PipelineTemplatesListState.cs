using System.Collections.Generic;
using Fdw.Configuration;
using Fdw.Results;
using Fdw.Services.Abstractions;

namespace Fdw.Services.Pipelines.Tests.Scenarios;

/// <summary>What one scenario of PipelineTemplatesList.feature holds between its steps (FDW-8810).</summary>
internal sealed class PipelineTemplatesListState
{
    /// <summary>Gets or sets the size of a batch the paging settings give; none when they state none.</summary>
    public int? Batch { get; set; }

    public TemplateListStore? Store { get; set; }

    /// <summary>Gets or sets the tags the request asks for; none when it asks for none.</summary>
    public IReadOnlyList<string> Tags { get; set; } = [];

    /// <summary>Gets the answers of the list, by the skip each was asked from; the last one asked is also <see cref="Last"/>.</summary>
    public Dictionary<int, IGenericResult<ConfigurationPage<DomainConfiguration>>> Pages { get; } = [];

    public IGenericResult<ConfigurationPage<DomainConfiguration>>? Last { get; set; }
}
