using System.Collections.Generic;
using Fdw.Configuration;

namespace Fdw.Services.Pipelines.Tests.Scenarios;

/// <summary>The pipelines the base list would read, the names that are templates, and what the sweep asked (FDW-8810).</summary>
internal sealed class TemplateListStore(List<DomainConfiguration> rows, HashSet<string> templates)
{
    public List<DomainConfiguration> Rows { get; } = rows;

    public HashSet<string> Templates { get; } = templates;

    public List<(int Skip, int Take)> Batches { get; } = [];

    public List<string> Records { get; } = [];

    public string? Unreadable { get; set; }

    public int? FailBatchAt { get; set; }

    /// <summary>Gets or sets whether the stand-in leaves the read of the pipelines to the base list, which a list asked for a tag needs.</summary>
    public bool BaseReadsThePipelines { get; set; }
}
