using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Etl.Results;

/// <summary>
/// The start of a run was refused because a data set the run reads or writes is one a run does not read, or does not write (FDW-8269).
/// </summary>
/// <remarks>
/// <para>
/// Each kind of data set states what a run reads and writes through it. A Variation is read through the data route, which resolves its chain, and a run's
/// read refuses it (<c>DataSetVariationNotExecutable</c>); a Graph data set with no graph yet is refused by its read (<c>GraphDataSetNotBound</c>); a load
/// writes a data set through its one source, and a Graph or a Variation has none. The start refuses such a run with this code: the same failure the read
/// or the load gives, earlier and coded, before anything runs.
/// </para>
/// <para>
/// 20007 (ValidationFailed): the pipeline and the data set are the caller's configuration, so the answer is a 400 that states the data set and why. Its
/// severity is Warning, as <see cref="PipelineRunRefusedCode"/>'s is.
/// </para>
/// </remarks>
[TypeOption(typeof(EtlResultCodes), "PipelineRunDataSetNotRunnable", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class PipelineRunDataSetNotRunnableCode : EtlResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="PipelineRunDataSetNotRunnableCode"/> class.</summary>
    public PipelineRunDataSetNotRunnableCode()
        : base(20007, "PipelineRunDataSetNotRunnable",
            ResultSeverities.ByName("Warning"),
            "Pipeline '{PipelineName}' cannot run as {RunRoles}: data set '{DataSet}' is not {Use} by a run: {Reason}",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller why the run was refused: the message is written for them.</summary>
    /// <param name="details">The details formatted into the message.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
