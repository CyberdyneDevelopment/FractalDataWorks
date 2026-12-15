# Fdw.Services.Multitenancy.Database

The database core of row-level security. A package of database files and MSBuild files only; it ships no assembly and depends on no code.

## What it holds

- the `security` and `tenant` schemas,
- the tables the tenancy functions read: `security.VisibilityGroup`, `tenant.TenantOrgAccess` and `tenant.UserTenantsConfiguration` (who belongs to which tenant and which visibility group a row belongs to). None has a foreign key or a policy of its own,
- `security.fn_TenantFilter` and `security.fn_TenantWriteFilter`, the filter and block predicates that nearly every package's row-level policy calls, and `security.fn_SharedWriteFilter`, the block predicate of a table whose rows are the whole server's (a shared row written by the system context or a member of the global tenant acting in it): `tenant.Tenants` and `settings.ServerSetting` (FDW-9426, FDW-8232). It moved here from `Fdw.Services.Settings` so that the tenant table in this package can use it.

## Why it is its own package

Every package that owns tables with a policy depends on the two functions, and the functions read the three tables. If those tables stayed in the packages whose code declares them (`Fdw.Services.Users` declares `UserTenantsConfiguration`, `Fdw.Services.Authorization` quotes `TenantOrgAccess`), the core would depend on those code packages, and so would everything else. `scripts/ownership` in the `databases` repo records the placement (`tenant.UserTenantsConfiguration` is a deliberate move) and checks that no package depends on itself.

## Using it

A package that owns tables with a policy references this package. A host's database project then builds these files into its dacpac through the mechanism of `Fdw.Schema.Database.Build`. The same files are still in `databases/ConfigurationDb` until FDW-6923.

---

Part of **[FractalDataWorks](https://github.com/CyberdyneDevelopment/FractalDataWorks)**. Licensed under Apache-2.0.
