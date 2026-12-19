using System;
using Fdw.Services.Connections.Validation;
using Fdw.Services.Data.Abstractions;
using FluentValidation.TestHelper;
using Shouldly;
using Xunit;

namespace Fdw.Services.Connections.Tests.Validation;

/// <summary>
/// FDW-9984: a foreign key cites the key it references by that key's id and by nothing else, so a store with a foreign key that states none is refused when it is written.
/// </summary>
[Trait("Category", "Validation")]
public sealed class DataStoreForeignKeyIdValidatorTests
{
    private readonly DataStoreConfigurationValidator _validator = new();

    private static DataStoreImplementationConfiguration Store(string keyType, Guid? referencedKeyId)
        => new()
        {
            Id = Guid.NewGuid(),
            Name = "Platform",
            ConnectionId = Guid.NewGuid(),
            Implementation = "MsSql",
            Paths =
            [
                new DataPathConfiguration
                {
                    Id = Guid.NewGuid(),
                    Name = "data",
                    PathValue = "data",
                    Containers =
                    [
                        new DataContainerConfiguration
                        {
                            Id = Guid.NewGuid(),
                            Name = "Orders",
                            TypeId = "Table",
                            Keys = [new DataContainerKeyConfiguration { Id = Guid.NewGuid(), Name = "FK_Orders_Customer", TypeId = keyType, ReferencedKeyId = referencedKeyId }],
                        },
                    ],
                },
            ],
        };

    [Fact]
    [Trait("Priority", "P0")]
    public void AForeignKeyThatStatesNoReferencedKeyIdIsRefusedWithTheKeyAndTheField()
    {
        var result = _validator.TestValidate(Store("Foreign", null));

        var refusal = result.Errors.ShouldHaveSingleItem();
        refusal.PropertyName.ShouldEndWith("ReferencedKeyId");
        refusal.ErrorMessage.ShouldContain("FK_Orders_Customer");
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void AForeignKeyThatStatesAnEmptyReferencedKeyIdIsRefused()
    {
        _validator.TestValidate(Store("Foreign", Guid.Empty)).Errors.ShouldHaveSingleItem().PropertyName.ShouldEndWith("ReferencedKeyId");
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void AForeignKeyThatStatesTheIdOfItsTargetIsAccepted()
    {
        _validator.TestValidate(Store("Foreign", Guid.NewGuid())).Errors.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void AKeyThatReferencesNothingNeedsNoReferencedKeyId()
    {
        _validator.TestValidate(Store("Surrogate", null)).Errors.ShouldBeEmpty();
    }
}
