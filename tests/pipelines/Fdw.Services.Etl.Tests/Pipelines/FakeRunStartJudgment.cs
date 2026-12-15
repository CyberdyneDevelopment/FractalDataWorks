using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Pipelines.Abstractions;

namespace Fdw.Services.Etl.Tests.Pipelines;

/// <summary>
/// The judgment of what a started pipeline reaches, as a fake (FDW-8530): it records each start it was asked about with the pipeline read for it, and answers what the test says (success
/// until told otherwise).
/// </summary>
internal sealed class FakeRunStartJudgment : IPipelineRunStartJudgment
{
    /// <summary>Gets the starts judged, in order, each with the pipeline the starter read.</summary>
    public List<(PipelineRunStart Start, IPipelineImplementationConfiguration Pipeline)> Judged { get; } = [];

    /// <summary>Gets or sets what the judgment answers.</summary>
    public IGenericResult Answer { get; set; } = GenericResult.Success();

    /// <inheritdoc />
    public Task<IGenericResult> Judge(PipelineRunStart start, IPipelineImplementationConfiguration pipeline, CancellationToken cancellationToken = default)
    {
        Judged.Add((start, pipeline));
        return Task.FromResult(Answer);
    }
}
