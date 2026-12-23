namespace Fdw.Services.Multitenancy;

/// <summary>Where what surrounds a tenant is stored: its features, its roles and who is a member of it (FDW-9987).</summary>
/// <param name="DataStoreName">The configuration connection the tables are on.</param>
/// <param name="PathName">The schema they are in.</param>
/// <param name="Features">The table of the features switched on for a tenant.</param>
/// <param name="Roles">The table of the roles a tenant offers.</param>
/// <param name="Memberships">The table of the tenants a person is a member of.</param>
public sealed record TenantTables(string DataStoreName, string PathName, string Features, string Roles, string Memberships);
