using System;
using Fdw.Data.DataSets;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Tests.DataOwners;

/// <summary>FDW-8785: a data set whose owner is a workspace is put in that workspace by the write that makes it, never in the creator's default workspace first.</summary>
public sealed class DataSetPlacementNeedsTests
{
    private static DataSetConfigurationProvider Provider()
        => new(
            NullLogger<DataSetConfigurationProvider>.Instance, new Mock<IConfigurationGatewayProvider>().Object, "PlatformConfiguration", "data", "DataSet", new UnavailablePlacement(),
            new Mock<IDescriptionWriter>(MockBehavior.Strict).Object, new Mock<IDescriptionReader>(MockBehavior.Strict).Object,
            new Mock<IDescriptionQueries>(MockBehavior.Strict).Object,
            new Mock<Fdw.Services.Data.Transformations.ITransformationAttachmentProvider>(MockBehavior.Strict).Object,
            new Lazy<IDataStoreConfigurationProvider>(() => new Mock<IDataStoreConfigurationProvider>(MockBehavior.Strict).Object), new UnavailableAppLinks());

    private static SimpleDataSetConfiguration OwnedBy(string kind)
    {
        var set = new SimpleDataSetConfiguration { Name = "Sales" };
        DataSetOwners.Set(set, new DataSetOwner(kind, Guid.NewGuid()));
        return set;
    }

    [Theory]
    [InlineData("User", true)]
    [InlineData("Organization", true)]
    [InlineData("Workspace", false)]
    public void ADataSetIsPlacedUnlessItsOwnerIsAWorkspace(string kind, bool placed)
        => Provider().Needs(OwnedBy(kind)).ShouldBe(placed);

    [Fact]
    public void ADataSetWithNoOwnerIsPlaced()
        => Provider().Needs(new SimpleDataSetConfiguration { Name = "Sales" }).ShouldBeTrue();

    [Fact]
    public void AVariationIsNeverPlacedWhoeverOwnsIt()
        => Provider().Needs(new VariationDataSetConfiguration { Name = "Scoped", OwnerWorkspaceId = Guid.NewGuid() }).ShouldBeFalse();
}
