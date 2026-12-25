using Fdw.Data.DataSets;
using Fdw.Services.Workspaces.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Tests.Ownership;

/// <summary>
/// FDW-8982: which workspace resource kinds can be promoted. A data set, a data store, a data container and a data path can; a data view cannot. A kind states it
/// itself, so the promotion's kind refusal (PromotionKindNotPromotable) and the console's Promote offer read what each kind says.
/// </summary>
public sealed class PromotableKindsTests
{
    [Fact]
    [Trait("Priority", "P1")]
    public void ADataSetADataStoreADataContainerAndADataPathCanBePromoted()
    {
        new DataSetItemType().CanBePromoted.ShouldBeTrue();
        new DataStoreItemType().CanBePromoted.ShouldBeTrue();
        new DataContainerItemType().CanBePromoted.ShouldBeTrue();
        new DataPathItemType().CanBePromoted.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    public void ADataViewCannotBePromoted()
    {
        new DataViewItemType().CanBePromoted.ShouldBeFalse();
    }
}
