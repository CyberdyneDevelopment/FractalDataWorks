using System;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Configuration;

namespace Fdw.Services.Configuration;

/// <summary>
/// The commands over a domain table.
/// </summary>
/// <typeparam name="TDomain">
/// The domain's record: <see cref="DomainConfiguration"/> for a domain that shows no fields in its
/// list, or a record derived from it that adds the fields its list shows.
/// </typeparam>
/// <remarks>
/// One class for every domain. A domain table is the same four columns whatever it is called, plus at
/// most the fields its list shows, which the record type declares, so the only thing that varies is
/// the name -- which is an argument, not a type. Constructed by the provider with the table it was told
/// to read, rather than resolved as a TypeOption: a singleton could carry one table name, and there
/// are thirty-one of them.
/// </remarks>
public sealed class DomainConfigurationCommand<TDomain> : ConfigurationCommandBase<TDomain>
    where TDomain : DomainConfiguration
{
    /// <summary>Initializes a new instance of the <see cref="DomainConfigurationCommand{TDomain}"/> class.</summary>
    /// <param name="tableName">The domain table this reads and writes.</param>
    public DomainConfigurationCommand(string tableName) : base(tableName)
    {
    }

    /// <summary>Builds the read of the current member of one tenant that has a name, for a domain whose record holds its tenant (FDW-9990).</summary>
    /// <param name="dataStoreName">The data store to read from.</param>
    /// <param name="pathName">The path within the data store.</param>
    /// <param name="name">The member's name.</param>
    /// <param name="tenantId">The tenant the member belongs to.</param>
    public IDataCommand GetInTenant(string dataStoreName, string pathName, string name, Guid tenantId)
        => ApplyVersionFilter(
                new QueryCommandBuilder<TDomain>(dataStoreName, pathName, TableName)
                    .Where(NameColumn, name)
                    .Where(nameof(ITenantOwnedDomainConfiguration.TenantId), tenantId),
                asOf: null)
            .Build()
            .Command;

    /// <summary>Builds the read of the current members a text finds: those it names and, where the domain's record carries a slug, those whose slug it is.</summary>
    /// <param name="dataStoreName">The data store to read from.</param>
    /// <param name="pathName">The path within the data store.</param>
    /// <param name="nameOrSlug">The name or the slug.</param>
    /// <remarks>
    /// For a read only. A write finds the row it changes by its name (<c>Get</c> by name), never by this: a save under a name that is another
    /// member's slug would land on that member.
    /// </remarks>
    public IDataCommand Find(string dataStoreName, string pathName, string nameOrSlug)
        => typeof(ISluggedDomainConfiguration).IsAssignableFrom(typeof(TDomain))
            ? ApplyVersionFilter(
                    new QueryCommandBuilder<TDomain>(dataStoreName, pathName, TableName)
                        .BeginOrGroup()
                            .Where(NameColumn, nameOrSlug)
                            .Where(nameof(ISluggedDomainConfiguration.Slug), nameOrSlug)
                        .EndGroup(),
                    asOf: null)
                .Build()
                .Command
            : Get(dataStoreName, pathName, nameOrSlug);
}
