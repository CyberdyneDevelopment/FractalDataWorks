using System;
using FluentValidation.TestHelper;
using Fdw.Services.Connections;
using Fdw.Services.Connections.TestDouble;
using Fdw.Services.Connections.Validation;
using Fdw.Services.Data.DataStores;
using Shouldly;
using Xunit;

namespace Fdw.Services.Connections.Tests.Validation;

/// <summary>
/// The save of an abstract data store (FDW-8723): it has no connection and may plan any kind of container; a store of every other type needs a connection,
/// and the type it becomes when it is connected judges its containers.
/// </summary>
public sealed class AbstractDataStoreValidationTests
{
    private readonly DataStoreConfigurationValidator _validator = new();

    private static DataStoreImplementationConfiguration Store(string implementation, Guid? connectionId, string containerType) => new()
    {
        Id = Guid.NewGuid(),
        Name = "Plan",
        Implementation = implementation,
        ConnectionId = connectionId,
        Paths =
        [
            new DataPathConfiguration
            {
                Id = Guid.NewGuid(),
                Name = "Planned",
                PathValue = "dbo",
                Containers = [new DataContainerConfiguration { Id = Guid.NewGuid(), Name = "Orders", TypeId = containerType }],
            },
        ],
    };

    [Theory]
    [InlineData("Table")]
    [InlineData("File")]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataStores.FDW8723")]
    public void AnAbstractStoreWithNoConnectionSavesWithAnyKindOfContainer(string containerType)
    {
        _validator.TestValidate(Store(AbstractDataStoreType.OptionName, null, containerType)).ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataStores.FDW8723")]
    public void AnAbstractStoreThatStatesAConnectionIsRefused()
    {
        var result = _validator.TestValidate(Store(AbstractDataStoreType.OptionName, Guid.NewGuid(), "Table"));

        result.ShouldHaveValidationErrorFor(store => store.ConnectionId).WithErrorMessage("An abstract data store has no connection; connect it to give it one");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataStores.FDW8723")]
    public void AStoreOfARealTypeWithNoConnectionIsRefused()
    {
        var result = _validator.TestValidate(Store(DataStoreTypeSelectionProbes.ProbeStoreName, null, "Endpoint"));

        result.ShouldHaveValidationErrorFor(store => store.ConnectionId).WithErrorMessage("A data store of this type is reached through a connection; state one");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataStores.FDW8723")]
    public void ConnectingAStoreWhoseTypeCannotHoldItsPlannedContainerIsRefusedNamingTheContainer()
    {
        // The probe store type holds Endpoint containers only, so the planned Table is one it cannot hold.
        var result = _validator.TestValidate(Store(DataStoreTypeSelectionProbes.ProbeStoreName, Guid.NewGuid(), "Table"));

        var refusal = result.Errors.ShouldHaveSingleItem();
        refusal.PropertyName.ShouldEndWith("TypeId");
        refusal.ErrorMessage.ShouldContain("Orders");
    }
}
