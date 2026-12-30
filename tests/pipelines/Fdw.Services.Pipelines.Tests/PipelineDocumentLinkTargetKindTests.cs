using Fdw.Documents.Records.Abstractions.Links;

namespace Fdw.Services.Pipelines.Tests;

/// <summary>The pipelines package declares its link target kind, citing the pipeline domain's container (FDW-8979, FDW-8973).</summary>
public sealed class PipelineDocumentLinkTargetKindTests
{
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Documents")]
    public void ThePipelineKindIsDeclaredAndCitesItsDomainsContainer()
    {
        var kind = DocumentLinkTargetKinds.ByName("Pipeline");

        kind.ShouldNotBeSameAs(DocumentLinkTargetKinds.NotFound);
        kind.Cites.Container.ShouldBe("pipe.Pipeline");
    }
}
