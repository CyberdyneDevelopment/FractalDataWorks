using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Workspaces.Results;

/// <summary>
/// The caller may not update a data set they asked to promote.
/// </summary>
/// <remarks>
/// HTTP 403. The caller may not update the data set, so cannot change who owns it by promoting it (FDW-8982): the same action the data set update route asks, <c>datasets:write</c>, or the grant of it on this one data set, <c>datasets/{id}:write</c>.
/// </remarks>
[TypeOption(typeof(WorkspacesResultCodes), "DataSetUpdateNotPermitted", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class DataSetUpdateNotPermittedCode : WorkspacesResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="DataSetUpdateNotPermittedCode"/> class.</summary>
    public DataSetUpdateNotPermittedCode()
        : base(100009, "DataSetUpdateNotPermitted",
            ResultSeverities.ByName("Error"),
            "The caller may not update the data set '{label}', so cannot promote it from workspace '{name}'",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller why the promotion was refused: the message is written for them.</summary>
    /// <param name="details">The details formatted into the message.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
