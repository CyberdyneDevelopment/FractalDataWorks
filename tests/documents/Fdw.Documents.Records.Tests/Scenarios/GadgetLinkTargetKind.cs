using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Documents.Records.Abstractions.Links;
using Fdw.Services.Abstractions;

namespace Fdw.Documents.Records.Tests.Scenarios;

/// <summary>A link target kind only these scenarios declare (FDW-8979): the gadget domain, whose provider the scenarios' cited domain stands in for.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(DocumentLinkTargetKinds), "Gadget")]
public sealed class GadgetLinkTargetKind : DocumentLinkTargetKindBase
{
    /// <summary>Initializes a new instance of the <see cref="GadgetLinkTargetKind"/> class.</summary>
    public GadgetLinkTargetKind()
        : base("Gadget")
    {
    }

    /// <inheritdoc />
    public override Citation Cites => Citation.Of("probe.Gadget");
}
