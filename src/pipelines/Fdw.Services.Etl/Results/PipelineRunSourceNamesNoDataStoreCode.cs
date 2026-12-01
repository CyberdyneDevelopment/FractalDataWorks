using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Etl.Results;

/// <summary>
/// The start of a run was refused because a source of a data set the run reads or writes states no data store (FDW-8247).
/// </summary>
/// <remarks>
/// <para>
/// A source is read only from the data store it states, on the connection that serves that store: the Simple, Compound and Federated reads and a
/// load all address the source's container through its data store, and none uses a connection name the source states. A source with no data store
/// therefore cannot be read, whatever else it states, and the start refuses it instead of judging a connection the read never touches.
/// </para>
/// <para>
/// 20006 (ValidationFailed): the data set is the caller's configuration, so the answer is a 400 that states the source and the data set. Its severity is
/// Warning, as <see cref="PipelineRunRefusedCode"/>'s is: a start refused for what the caller configured is not a fault of the host.
/// </para>
/// </remarks>
[TypeOption(typeof(EtlResultCodes), "PipelineRunSourceNamesNoDataStore", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class PipelineRunSourceNamesNoDataStoreCode : EtlResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="PipelineRunSourceNamesNoDataStoreCode"/> class.</summary>
    public PipelineRunSourceNamesNoDataStoreCode()
        : base(20006, "PipelineRunSourceNamesNoDataStore",
            ResultSeverities.ByName("Warning"),
            "Pipeline '{PipelineName}' cannot run as {RunRoles}: source '{Source}' of data set '{DataSet}' states no data store, and a source is read only from the data store it states",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller why the run was refused: the message is written for them.</summary>
    /// <param name="details">The details formatted into the message.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
