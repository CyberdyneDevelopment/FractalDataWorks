using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration.Logging;

namespace Fdw.Services.Configuration;

// Which member a save by name may write over (FDW-10939), and an update by name under a system context (FDW-10946).
public abstract partial class DomainConfigurationProviderBase<TImplementationConfiguration, TDomain>
{
    /// <summary>Refuses a write that would replace another tenant's member because of its name alone.</summary>
    /// <remarks>
    /// A record that carries the Id of the member is that member and is written. So is every record of a domain whose table has no tenant, and of one whose record holds its
    /// tenant: there the member was looked for in the record's own tenant.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> SaveTarget(
        TDomain? holder, Guid recordId, string name, ConfigurationWriteScope unit, CancellationToken ct)
    {
        if (holder is null or ITenantOwnedDomainConfiguration || recordId == holder.Id || !_commands.TableCarriesTenant)
            return Result.Succeeded();

        var fields = await DomainRowFields(holder.Id, unit, ct).ConfigureAwait(false);
        if (!fields.HasSucceeded(out var values)) return fields.PassUp();

        if (values is null)
            return Failure.From(
                DefaultConfigurationProviderLog<DomainConfigurationProviderBase<TImplementationConfiguration, TDomain>>.DomainRowNotFound(_logger, typeof(TImplementationConfiguration).Name, holder.Id.ToString()));

        var tenant = RowIdentifier(new ConfigurationRow(values), nameof(ITenantOwnedDomainConfiguration.TenantId), holder.Id, "the row states no tenant");
        if (!tenant.HasSucceeded(out var holderTenant)) return tenant.PassUp();

        return IsTheWriters(holderTenant, unit.ActiveTenant)
            ? Result.Succeeded()
            : Failure.From(DefaultConfigurationProviderLog<DomainConfigurationProviderBase<TImplementationConfiguration, TDomain>>.NameHeldInAnotherTenant(
                _logger, typeof(TImplementationConfiguration).Name, name, holder.Id, holderTenant));
    }

    // The platform's own tenants write each other's rows, and a context without a tenant is the platform's.
    private static bool IsTheWriters(Guid holderTenant, Guid? writerTenant)
        => holderTenant == writerTenant
            || (PlatformTenants.Owns(holderTenant) && (writerTenant is not { } writer || PlatformTenants.Owns(writer)));
}
