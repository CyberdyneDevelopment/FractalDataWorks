using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Workspaces.Results;

/// <summary>
/// A promotion of workspace items was refused: PromotionDependencyLeftBehind.
/// </summary>
/// <remarks>
/// HTTP 409. An item reads something the source owns that the promotion does not carry (FDW-8982); each one is listed, read through the kind's own reach.
/// </remarks>
[TypeOption(typeof(WorkspacesResultCodes), "PromotionDependencyLeftBehind", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class PromotionDependencyLeftBehindCode : WorkspacesResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="PromotionDependencyLeftBehindCode"/> class.</summary>
    public PromotionDependencyLeftBehindCode()
        : base(41001, "PromotionDependencyLeftBehind",
            ResultSeverities.ByName("Error"),
            "The {kind} '{label}' reads the {dependencyKind} '{dependency}', which workspace '{name}' owns and this promotion does not carry",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller why the promotion was refused: the message is written for them.</summary>
    /// <param name="details">The details formatted into the message.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
