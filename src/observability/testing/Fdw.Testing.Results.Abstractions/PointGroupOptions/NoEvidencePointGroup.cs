using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Testing.Results.Abstractions.PointGroupOptions;

/// <summary>Scenarios whose newest run says nothing of the code: skipped, unknown, or no result at all.</summary>
[TypeOption(typeof(PointGroups), "NoEvidence")]
[ExcludeFromCodeCoverage]
public sealed class NoEvidencePointGroup : PointGroupBase
{
    /// <summary>Initializes a new instance of the <see cref="NoEvidencePointGroup"/> class.</summary>
    public NoEvidencePointGroup()
        : base("NoEvidence", 4, "Scenarios whose newest run says nothing of the code: skipped, unknown, or no result at all.")
    {
    }
}
