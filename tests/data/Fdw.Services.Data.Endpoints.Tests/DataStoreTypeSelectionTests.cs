using System;
using Fdw.Services.Connections;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.TestDouble;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data.Endpoints.Tests;

/// <summary>
/// A data store's type comes from what its connection's kind offers, limited to the data store types this deployment registered.
/// </summary>
[Trait("Priority", "P1")]
[Trait("Category", "Configuration")]
public sealed class DataStoreTypeSelectionTests
{
    private const string ProbeStoreName = DataStoreTypeSelectionProbes.ProbeStoreName;
    private const string AbsentStoreName = DataStoreTypeSelectionProbes.AbsentStoreName;

    [Fact]
    public void AKindOffersOnlyTheDataStoreTypesThisDeploymentRegistered()
    {
        ConnectionTypes.ByName("ProbeTransport").SupportedDataStoreTypes.ShouldBe([ProbeStoreName]);
    }

    [Fact]
    public void AKindIsNotOfferedARegisteredTypeThroughANameThatDiffersOnlyInCase()
    {
        // FDW-3454: names compare with an explicit ordinal comparer; the probe kind also declares the registered type's name in other case.
        var offered = ConnectionTypes.ByName("ProbeTransport").SupportedDataStoreTypes;

        offered.ShouldNotContain(DataStoreTypeSelectionProbes.MiscasedStoreName);
        offered.ShouldContain(ProbeStoreName);
    }

    [Fact]
    public void AKindWithNoDeclarationAndNoDataStoreTypeOfItsOwnNameOffersNothing()
    {
        ConnectionTypes.ByName("ProbeNoStores").SupportedDataStoreTypes.ShouldBeEmpty();
    }

    [Fact]
    public void AStoreTakesTheKindsFirstOfferedTypeWhenTheRequestNamesNone()
    {
        var chosen = DataStoreTypeSelection.Select("Files", null, "ProbeTransport", NullLogger<DataStoreTypeSelectionTests>.Instance);

        chosen.HasSucceeded(out var chosenValue).ShouldBeTrue();
        chosenValue.ShouldBe(ProbeStoreName);
    }

    [Fact]
    public void ARequestMayNameAnOfferedTypeInAnyCase()
    {
        var chosen = DataStoreTypeSelection.Select("Files", "probefiles", "ProbeTransport", NullLogger<DataStoreTypeSelectionTests>.Instance);

        chosen.HasSucceeded(out var chosenValue).ShouldBeTrue();
        chosenValue.ShouldBe(ProbeStoreName);
    }

    [Fact]
    public void ARequestForATypeTheKindDoesNotOfferIsRefused()
    {
        DataStoreTypeSelection.Select("Files", "MsSql", "ProbeTransport", NullLogger<DataStoreTypeSelectionTests>.Instance).IsSuccess.ShouldBeFalse();
    }

    [Fact]
    public void ARequestForATypeThisDeploymentDidNotRegisterIsRefusedEvenWhenTheKindDeclaresIt()
    {
        DataStoreTypeSelection.Select("Files", AbsentStoreName, "ProbeTransport", NullLogger<DataStoreTypeSelectionTests>.Instance).IsSuccess.ShouldBeFalse();
    }

    [Fact]
    public void AKindThatOffersNothingRefusesAStoreWithAClearFailure()
    {
        DataStoreTypeSelection.Select("Files", null, "ProbeNoStores", NullLogger<DataStoreTypeSelectionTests>.Instance).IsSuccess.ShouldBeFalse();
    }

    [Fact]
    public void AKindThatIsNotRegisteredKeepsTheConnectionsImplementationName()
    {
        var chosen = DataStoreTypeSelection.Select("Files", null, "SomethingElse", NullLogger<DataStoreTypeSelectionTests>.Instance);

        chosen.HasSucceeded(out var chosenValue).ShouldBeTrue();
        chosenValue.ShouldBe("SomethingElse");
    }
}
