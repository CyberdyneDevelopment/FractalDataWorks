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
    private readonly bool _declaresTenant;

    /// <summary>Initializes a new instance of the <see cref="DomainConfigurationCommand{TDomain}"/> class.</summary>
    /// <param name="tableName">The domain table this reads and writes.</param>
    public DomainConfigurationCommand(string tableName) : this(tableName, declaresTenant: false)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="DomainConfigurationCommand{TDomain}"/> class.</summary>
    /// <param name="tableName">The domain table this reads and writes.</param>
    /// <param name="declaresTenant">Whether the domain's provider declares that the table has a <c>TenantId</c> column (<see cref="IConfigurationTableCarriesTenant"/>).</param>
    public DomainConfigurationCommand(string tableName, bool declaresTenant) : base(tableName)
    {
        _declaresTenant = declaresTenant;
    }

    /// <inheritdoc/>
    internal override bool TableCarriesTenant => _declaresTenant || base.TableCarriesTenant;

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

    /// <summary>
    /// Builds the read of the current members a text finds: those it names, those whose slug it is where the domain's record carries a slug, and the one whose id it is
    /// where the record holds its tenant.
    /// </summary>
    /// <param name="dataStoreName">The data store to read from.</param>
    /// <param name="pathName">The path within the data store.</param>
    /// <param name="text">The name, the slug or the id.</param>
    /// <param name="systemTenant">
    /// The tenant a system context carries, when the read runs under one, so this tenant-owned table is limited to that
    /// tenant's own and the shared rows (<see cref="ConfigurationCommandBase{TConfig}.SystemTenantScope"/>, FDW-10867). Null
    /// leaves the read as it was.
    /// </param>
    /// <remarks>
    /// Two tenants may each have a member of one name, so the id is what tells them apart (FDW-10677).
    /// <para>
    /// For a read only. A write finds the row it changes by its name (<c>Get</c> by name), never by this: a save under a name that is another
    /// member's slug would land on that member.
    /// </para>
    /// </remarks>
    public IDataCommand Find(string dataStoreName, string pathName, string text, Guid? systemTenant = null)
    {
        var id = IdIn(text);
        if (!HasSlug && id is null) return Get(dataStoreName, pathName, text, asOf: null, systemTenant);

        var query = new QueryCommandBuilder<TDomain>(dataStoreName, pathName, TableName).BeginOrGroup().Where(NameColumn, text);
        if (HasSlug) query = query.Where(nameof(ISluggedDomainConfiguration.Slug), text);
        if (id is { } memberId) query = query.Where(IdColumn, memberId);
        return AddTenantCondition(ApplyVersionFilter(query.EndGroup(), asOf: null), systemTenant, TableCarriesTenant).Build().Command;
    }

    /// <summary>Gets a value indicating whether the domain's record carries a slug.</summary>
    internal static bool HasSlug => typeof(ISluggedDomainConfiguration).IsAssignableFrom(typeof(TDomain));

    /// <summary>The id a text is, where the domain's record holds its tenant; null otherwise.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The id, or null.</returns>
    internal static Guid? IdIn(string text)
        => typeof(ITenantOwnedDomainConfiguration).IsAssignableFrom(typeof(TDomain)) && Guid.TryParse(text, out var id) ? id : null;
}
