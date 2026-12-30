using Fdw.Documents.Records.Abstractions.Links;

namespace Fdw.Services.Connections.Tests;

/// <summary>The packages that own a data set, a data store and a workspace declare their link target kinds, each citing the container of its own domain (FDW-8979).</summary>
public sealed class DocumentLinkTargetKindDeclarationTests
{
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Documents")]
    public void TheDataSetKindIsDeclaredAndCitesItsDomainsContainer()
    {
        var kind = DocumentLinkTargetKinds.ByName("DataSet");

        kind.ShouldNotBeSameAs(DocumentLinkTargetKinds.NotFound);
        kind.Cites.Container.ShouldBe("data.DataSet");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Documents")]
    public void TheDataStoreKindIsDeclaredAndCitesItsDomainsContainer()
    {
        var kind = DocumentLinkTargetKinds.ByName("DataStore");

        kind.ShouldNotBeSameAs(DocumentLinkTargetKinds.NotFound);
        kind.Cites.Container.ShouldBe("data.DataStore");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Documents")]
    public void TheWorkspaceKindIsDeclaredAndCitesItsDomainsContainer()
    {
        var kind = DocumentLinkTargetKinds.ByName("Workspace");

        kind.ShouldNotBeSameAs(DocumentLinkTargetKinds.NotFound);
        kind.Cites.Container.ShouldBe("workspace.Workspace");
    }
}
