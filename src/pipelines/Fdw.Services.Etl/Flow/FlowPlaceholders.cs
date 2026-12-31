using Fdw.Conventions;

namespace Fdw.Services.Etl.Flow;

/// <summary>The texts a flow's log lines show where a value is absent. None of them is ever a real code.</summary>
/// <remarks>Why declared here: FDW055 accepts a placeholder only as a [PlaceholderText] constant.</remarks>
[PlaceholderText]
internal static class FlowPlaceholders
{
    /// <summary>A failure that carries no coded message, named where its code would go.</summary>
    internal const string NoCode = "no code";
}
