using System;
using System.Linq;
using FluentValidation;
using Fdw.Data.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Builders;
using Fdw.Validation;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Connections.Validation;

/// <summary>
/// Validator for <see cref="DataStoreImplementationConfiguration"/>.
/// </summary>
public sealed class DataStoreConfigurationValidator : FdwConfigurationValidator<DataStoreImplementationConfiguration>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="DataStoreConfigurationValidator"/> class.
    /// </summary>
    public DataStoreConfigurationValidator()
    {
        RuleFor(x => x.Name)
            .IsValidName(200);

        // An abstract store (FDW-8723) is planned with no connection and is given one by its connect route, which makes it real; every other store type
        // is reached through one. The store type declares which it is, so no rule matches on a type's name.
        When(x => DataStoreTypes.ByName(x.Implementation).IsAbstract, () =>
        {
            RuleFor(x => x.ConnectionId)
                .Null()
                .WithMessage("An abstract data store has no connection; connect it to give it one");
        }).Otherwise(() =>
        {
            RuleFor(x => x.ConnectionId)
                .NotNull()
                .WithMessage("A data store of this type is reached through a connection; state one")
                .NotEqual(Guid.Empty)
                .WithMessage("A valid ID is required");
        });

        When(x => x.Description is not null, () =>
        {
            RuleFor(x => x.Description!)
                .HasNoControlCharacters();
        });

        // The store's working areas (FDW-6394): each a valid name, and no name stated twice whatever its case.
        RuleForEach(x => x.WorkingPathRows)
            .SetValidator(new DataStoreWorkingPathConfigurationValidator());

        RuleFor(x => x.WorkingPathRows)
            .Must(rows => rows.Select(row => row.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() == rows.Count)
            .WithMessage("A working area is named once; two rows state the same name");

        // A container is checked when its store is written, by the rule the builders ask too (FDW-6428): it states a type, the type is registered, and the store's
        // data store type holds it. A store whose data store type is not registered is refused elsewhere (the selector), so only the type the container states is checked then.
        RuleFor(x => x)
            .Custom(ContainerTypeProblems);

        // A foreign key cites the key it references by that key's id and by nothing else (FDW-9984): one that states none is refused when its store is written.
        RuleFor(x => x)
            .Custom(ForeignKeyProblems);
    }

    private static void ForeignKeyProblems(DataStoreImplementationConfiguration store, ValidationContext<DataStoreImplementationConfiguration> context)
    {
        for (var path = 0; path < store.Paths.Count; path++)
        {
            for (var container = 0; container < store.Paths[path].Containers.Count; container++)
            {
                var keys = store.Paths[path].Containers[container].Keys;
                for (var key = 0; key < keys.Count; key++)
                {
                    if (keys[key].ReferencedKeyId is null || keys[key].ReferencedKeyId == Guid.Empty)
                    {
                        if (KeyTypes.ByName(keys[key].TypeId) is { IsReference: true })
                            context.AddFailure($"Paths[{path}].Containers[{container}].Keys[{key}].ReferencedKeyId", $"Foreign key '{keys[key].Name}' states no ReferencedKeyId, the id of the key it references");
                    }
                }
            }
        }
    }

    private static void ContainerTypeProblems(DataStoreImplementationConfiguration store, ValidationContext<DataStoreImplementationConfiguration> context)
    {
        var storeType = DataStoreTypes.ByName(store.Implementation);
        var storeTypeKnown = !ReferenceEquals(storeType, DataStoreTypes.NotFound);

        for (var path = 0; path < store.Paths.Count; path++)
        {
            for (var container = 0; container < store.Paths[path].Containers.Count; container++)
            {
                var configuration = store.Paths[path].Containers[container];
                var refused = storeTypeKnown
                    ? DataContainerTypeRule.Check(configuration, storeType, NullLogger<DataStoreConfigurationValidator>.Instance)
                    : DataContainerTypeRule.Stated(configuration, NullLogger<DataStoreConfigurationValidator>.Instance);

                if (refused.IsFailure)
                {
                    foreach (var message in refused.Messages)
                        context.AddFailure($"Paths[{path}].Containers[{container}].TypeId", message.Message);
                }
            }
        }
    }
}
