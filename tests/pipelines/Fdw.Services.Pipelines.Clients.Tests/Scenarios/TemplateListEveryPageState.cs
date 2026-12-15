using Fdw.Results;
using Fdw.Services.Pipelines.Clients.Abstractions;

namespace Fdw.Services.Pipelines.Clients.Tests.Scenarios;

/// <summary>What one scenario of TemplateListEveryPage.feature holds between its steps (FDW-8831).</summary>
internal sealed class TemplateListEveryPageState
{
    /// <summary>Gets what the host answers, by the request it is asked: the path and query, without the leading slash.</summary>
    public Dictionary<string, (int Status, string Body)> Answers { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets the requests the host was asked, in order.</summary>
    public List<string> Asked { get; } = [];

    public IGenericResult<IReadOnlyList<PipelineSummaryResponse>>? Listed { get; set; }
}
