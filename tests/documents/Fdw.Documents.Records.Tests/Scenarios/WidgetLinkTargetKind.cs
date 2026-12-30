using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Documents.Records.Abstractions.Links;
using Fdw.Services.Abstractions;

namespace Fdw.Documents.Records.Tests.Scenarios;

/// <summary>A link target kind only these scenarios declare (FDW-8979): the widget domain, whose provider the scenarios' cited domain stands in for.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(DocumentLinkTargetKinds), "Widget")]
public sealed class WidgetLinkTargetKind : DocumentLinkTargetKindBase
{
    /// <summary>Initializes a new instance of the <see cref="WidgetLinkTargetKind"/> class.</summary>
    public WidgetLinkTargetKind()
        : base("Widget")
    {
    }

    /// <inheritdoc />
    public override Citation Cites => Citation.Of("probe.Widget");
}
