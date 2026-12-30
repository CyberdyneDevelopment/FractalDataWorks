using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Connections;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Configuration;

namespace Fdw.Services.Data;

/// <summary>Supplies the data stores: a store whole, a page of stores as domain records, and whether the caller's tenant may change one (FDW-4636).</summary>
/// <remarks>
/// Endpoints and services take this interface, never <see cref="DataStoreConfigurationProvider"/> (FDW-4618 rule 4). It sits beside the class because
/// <see cref="DataStoreDomainConfiguration"/>, the record a page of stores is read as, lives in this project.
/// A store that exists is changed or deleted through <see cref="IDataStoreWrites"/>, which decides each path and container it touches at its
/// owner's scope or the store's (FDW-6968); this interface does not offer those writes, so nothing can make them unchecked.
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IDataStoreConfigurationProvider
    : IDomainConfigurationProvider<IDataStoreImplementationConfiguration>,
      IDomainRecordProvider<DataStoreDomainConfiguration>
{
    /// <summary>
    /// Answers whether the caller's tenant may change a data store that exists, without writing it (FDW-4459).
    /// </summary>
    /// <param name="storeId">The data store's durable Id.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>Success; a Forbidden failure that names the setting when the caller's tenant may not change it; another failure when the store or its tenant cannot be read.</returns>
    Task<Result> PermitWrite(Guid storeId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads the tenant a data store belongs to (FDW-6967).
    /// </summary>
    /// <param name="id">The data store's durable Id.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The tenant; a failure when the store or its tenant cannot be read.</returns>
    /// <remarks>
    /// Who owns a path or a container of the store is read as this tenant, so the answer does not depend on who asks. The parameter is <c>id</c>, as
    /// <see cref="IDomainConfigurationProvider.TenantOf"/> states it, so the one method that answers both has one name for it (CA1725, FDW-8979).
    /// </remarks>
    Task<Result<Guid>> TenantOf(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Reads the tenants of several data stores in one read, whatever their number (FDW-8015).</summary>
    /// <param name="storeIds">The data stores' durable Ids.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>Each store's tenant by its Id; a failure when the rows cannot be read or one of the stores has no current row the reader can see.</returns>
    Task<Result<IReadOnlyDictionary<Guid, Guid>>> TenantsOf(IReadOnlyCollection<Guid> storeIds, CancellationToken cancellationToken = default);

    /// <summary>The question <see cref="PermitWrite"/> asks, for a tenant already read: whether the caller's tenant may change a data store of that tenant (FDW-8015).</summary>
    /// <param name="ownerTenantId">The tenant the data store belongs to.</param>
    /// <param name="cancellationToken">Cancels the read of the setting.</param>
    /// <returns>Success; a Forbidden failure that names the setting when the caller's tenant may not change it; another failure when the setting is declared nowhere.</returns>
    Task<Result> PermitWriteOf(Guid ownerTenantId, CancellationToken cancellationToken = default);

    /// <summary>The visibility group that stands for exactly these organizations, made when none does yet; null for no organizations.</summary>
    /// <param name="organizationIds">The organizations whose members may see a store, besides the global tenant's.</param>
    /// <param name="cancellationToken">Cancels the read and the write.</param>
    /// <returns>The group's Id, null for no organizations, or a failure when the groups cannot be read or the group cannot be made.</returns>
    Task<Result<Guid?>> VisibilityGroupOf(IReadOnlyCollection<Guid> organizationIds, CancellationToken cancellationToken = default);

    /// <summary>The organizations a visibility group stands for; none for no group.</summary>
    /// <param name="visibilityGroupId">The group, or null.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The organizations, or a failure when the groups cannot be read.</returns>
    Task<Result<IReadOnlyList<Guid>>> OrganizationsSeeing(Guid? visibilityGroupId, CancellationToken cancellationToken = default);
}
