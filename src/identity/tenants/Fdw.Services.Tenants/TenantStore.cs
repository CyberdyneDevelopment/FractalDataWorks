using System;
using Fdw.Services.Configuration;

namespace Fdw.Services.Tenants;

/// <summary>Where the tenants are stored. The host's multitenancy option registers it, because the option knows; <see cref="TenantTypes"/> refuses to start a host without one.</summary>
/// <param name="Place">Says where the tenants are, asked the first time a row is read.</param>
/// <param name="Tables">Says where the features, the roles and the memberships are, asked the first time one is read.</param>
public sealed record TenantStore(Func<ConfigurationPlace> Place, Func<TenantTables> Tables);
