# 12-05 Authorization

This guide covers the FDW RBAC (Role-Based Access Control) authorization system. The authorization layer is provider-agnostic -- any authentication provider that populates `ClaimsPrincipal` (JWT, Entra ID, Cognito, etc.) automatically works with the database-backed permission checks.

## Architecture

```
Authentication Provider (JWT, Entra, Cognito, etc.)
        | produces
ClaimsPrincipal (UserId, Roles, Claims)
        | adapted by
ClaimsPrincipalAuthenticationContext → IAuthenticationContext
        | consumed by
FrameworkPermissionHandler (ASP.NET Core AuthorizationHandler)
        | calls
IFrameworkAuthorizationService.Authorize(context, resource, action)
        | reads from
Permission/Role/RolePermission/UserRole configuration providers
        ← authz.Permission / authz.Role / authz.RolePermission / authz.UserRole
          (ConfigurationDb, read via IConfigurationGateway)
```

## Permission Model

Permissions follow a `{resource}:{action}` naming convention:

| Resource | Actions | Examples |
|----------|---------|---------|
| connections | read, write, delete | `connections:read` |
| datastores | read, write, delete | `datastores:write` |
| datasets | read, write, delete | `datasets:delete` |
| pipelines | read, write, execute | `pipelines:execute` |
| schedules | read, write, delete | `schedules:read` |
| users | read, write, delete | `users:write` |
| configurations | read, write | `configurations:read` |

## Role Hierarchy

Three built-in roles with hierarchical permissions:

| Role | Direct Permissions | Effective (via inheritance) |
|------|-------------------|---------------------------|
| **Viewer** | 7 read permissions | 7 total |
| **Operator** | 7 write/execute permissions | 14 total (inherits Viewer reads) |
| **Admin** | 6 delete/config-write permissions | 20 total (inherits Operator + Viewer) |

Hierarchy is implemented via `ParentRole` on `RoleBase`. The `GetEffectivePermissions()` method walks the parent chain to aggregate all permissions.

## Hosting Integration

Add authorization to the fluent builder:

```csharp
builder.AddFrameworkServiceTypes(loggerFactory, types =>
{
    types.AddSecretManagers()
         .AddConnections()
         .AddDataStores(ds => ds.RegisterMsSql())
         .AddDataSets()
         .AddAuthentication()
         .AddAuthorization()   // ← Registers FDW RBAC bridge
         .AddEtlPipelines()
         .AddDataGateway();
});
```

`AddAuthorization()` registers:
- `FdwAuthorizationPolicyProvider` -- dynamically creates policies for `fdw:{resource}:{action}` patterns
- `FrameworkPermissionHandler` -- bridges ASP.NET Core authorization to `IFrameworkAuthorizationService`
- `DefaultAuthorizationService` -- reads permissions and roles from database via `IOptionsMonitor`

## Endpoint Authorization

Endpoints use the `Policies()` method with `fdw:{resource}:{action}` format:

```csharp
public override void Configure()
{
    Get("/api/v1/connections");
#if DEVELOP
    AllowAnonymous();
#else
    Policies("connections:read");
#endif
}
```

The `#if DEVELOP` guard allows unauthenticated access during local development while Release builds enforce authorization.

### Verb-to-Action Mapping

| HTTP Verb | Action | Example Policy |
|-----------|--------|----------------|
| GET / list | read | `connections:read` |
| POST (create) / PUT (update) | write | `connections:write` |
| DELETE | delete | `connections:delete` |
| POST (trigger/execute) | execute | `pipelines:execute` |

### Endpoints That Stay AllowAnonymous

These endpoints never require authorization:

- `TokenEndpoint` -- login (produces JWT)
- `RefreshTokenEndpoint` -- token refresh
- `HealthEndpoint` -- health check
- `PublicDataEndpoint` -- public demo data
- `NflEndpoints` -- public NFL statistics

## Adding Custom Permissions

### 1. Create a Permission TypeOption

```csharp
[ExcludeFromCodeCoverage]
[TypeOption(typeof(Permissions), "myresource:read", RestrictToCurrentCompilation = true)]
public sealed class MyResourceReadPermission : PermissionBase
{
    public MyResourceReadPermission()
        : base(21, "myresource", "read", "mdi-icon", "Info", "Read my resources") { }
}
```

### 2. Add to Role

Add the permission to the appropriate role's `Permissions` property.

### 3. Seed Database

Insert into `authz.Permission` and `authz.RolePermission` tables.

### 4. Apply to Endpoint

```csharp
Policies("myresource:read");
```

## Database Tables

| Table | Schema | Purpose |
|-------|--------|---------|
| `authz.Permission` | authz | Permission definitions (resource + action) |
| `authz.Role` | authz | Role definitions with system flag |
| `authz.RolePermission` | authz | Maps roles to permissions |
| `authz.UserRole` | authz | Maps users to roles |

## Owned Data Store Paths and Containers

A workspace can own a path or a container of a shared data store (`POST` gives an owner and `DELETE` releases it, on the item's owner routes). A write of an owned item (change, add, delete, and giving or releasing an owner on those routes) is decided in one place, `IDataStoreItemOwnership`, in this order:

| # | Caller | Outcome | Recorded |
|---|--------|---------|----------|
| 1 | The owner of the workspace, or a member of it whose role writes | Allowed | No |
| 2 | Signed in to the global tenant and holds `datastores:override-owner` (the platform administrator's override) | Allowed, after the store's cross-tenant check | Always |
| 3 | Anyone the workspace's write rule refuses | Refused | No |
| 4 | Anyone else the workspace's write rule admits without membership (a holder of `workspaces:write`, such as a tenant's Administrator, Operator or Data Writer) | The setting `DataStoreOwnerNonMemberWrite` decides | Per the setting |

The same decision covers every other way of changing who holds what a workspace owns:

| Change | Route | A member, for this change, is |
|--------|-------|-------------------------------|
| Detach an owned path or container from the workspace | detach on `/workspaces/{Name}/resources` | the owner, or a membership that writes |
| Close the workspace, which releases what it owns | `PATCH /workspaces/{Name}` | the owner, or a membership that writes |
| Delete the workspace, which releases what it owns | `DELETE /workspaces/{Name}` | the owner, or a membership that writes |
| Add a member | `POST /workspaces/{Name}/members` | the owner, or a membership that writes or manages members |
| Raise a member's role | `PATCH /workspaces/{Name}/members/{MemberId}` | the same |
| Approve a request to join | `POST /workspaces/{Name}/membership-requests/{RequestId}/approve` | the same |
| Open joining without an approval, or change the role it gives | `PATCH /workspaces/{Name}` (join policy `AutoApprove`) | the same |

Each is asked after the route's own rule, and only for a workspace that owns a path or a container; a workspace that owns none is unchanged. A release is decided for every owned item before anything changes: if one is refused, nothing is released and the workspace is neither closed nor deleted. A detach, a close and a delete are each one write: if it fails, nothing is released and the workspace is neither closed nor deleted. A write whose answer is lost on the way back, by a dropped connection for one, is reported as failed although the database may have applied it: read the workspace to see what it holds. What the audit shows for a change that failed, and what an entry does not prove, is under "The record" below. Adding a member passes the decision whatever the role, a role that neither writes nor manages included. A request to join is not itself asked; see what this does not cover, below.

**A workspace left with no members, under `Refuse`:** the workspace's owner user always keeps standing and that membership cannot be removed. If that account is gone and no other member writes or manages, only the platform administrator's override can change, release or add a member, each use is recorded, and the items stay owned. A workspace whose join policy is `AutoApprove` still takes whoever asks to join (below).

`datastores:write` alone never writes an owned item. A path or container nobody owns is decided by the store's rule (`datastores:write` and the cross-tenant check). Who may read an item is not affected.

Every path and container answer states the `owner` and what the caller may do about it (`maySetOwner`, `mayReleaseOwner`, `ownerChangeByOverride`, `ownerChangeRecorded`), asked of the same decision: under `Record` and `Allow` a non-member the workspace rule admits is answered `true`, under `Refuse` `false`. `ownerChangeRecorded` says before the person acts that the change will be in the audit: for the override, and for a non-member under `Record`. When the caller's rights cannot be decided, the read fails with `DATA-71763`.

### A pipeline run that writes an owned item

A run that writes into a path or a container a workspace owns is judged at the owner's scope when it is started (FDW-8482). After the run's roles are found to reach every data set, data store and connection of the pipeline, the decision above is asked, in the same order, once for each owner among what the run writes, as the identity the run will act with. A refusal refuses the start, so no row is written, and it is the decision's own: `DATA-101763` under `Refuse`, naming the setting.

| A run started | Acts, and is judged, as |
|---------------|-------------------------|
| By a person | That person, with the run roles and their permissions |
| By a schedule with a run-as grant | The grant's person, with the run roles and their permissions |
| By a schedule without one, by a webhook trigger, or by a service | The pipeline's tenant run, with the run roles and their permissions. It is a member only where one of those roles is a member of the workspace |

A run is asked the decision as a run: the owner's workspace rule, which asks a non-member for `workspaces:write`, is not asked, because whether the run's roles may write the store (`datastores:write` and `connections:write`) was judged before. So a run that is no member and holds no override is answered by `DataStoreOwnerNonMemberWrite` alone: `Record` starts it and records it, `Allow` starts it, `Refuse` refuses the start.

A run writes the containers its components write, the source container of each data set it writes, and the stage containers of its loads. A table that an owned path does not record yet, and the run creates, is the path owner's. A container nobody owns is judged by the run's roles at the store's scope, as before.

**A pipeline another run starts** (an Execute pipeline step, or a member of an orchestration node) is judged the same way, by the same judgment, when it is started (FDW-8530). The pipeline is read whole, its run values are read as the run reads them, and what it reaches is judged against the roles of the run that starts it, as that run acts: its tenant, its run roles and the person it acts as. A pipeline that reaches a data set, data store or connection the roles do not carry, or a container whose owner's decision refuses the run, is not started, and the step or node that started it fails with the refusal. The roles of a started pipeline are those of its starter: the judgment neither widens nor narrows them. A host that runs pipelines registers the judgment with its run services (`PipelineRunAuthority`, `IPipelineRunStartJudgment`); a starter built without it refuses every start.

Ownership is judged once, when the run is started: a change of an owner, a member or the setting takes effect for the next run, and a run held for approval was judged when it was asked for. **Not judged:** what the statement of an Execute SQL step writes, because the step states no container.

**What this does not cover:** giving a user a role that is already a member of the workspace, or a per-workspace permission, is done in role management under its own permissions. That is a limit and not a gap in the setting, because whoever manages roles can also give themselves the override permission.

**Nor does it cover a request to join a workspace that approves by itself.** A request to join a workspace whose join policy is `AutoApprove` is approved without this decision, whoever set the policy: it may have been set before the workspace was given a path or a container, or by someone who was no member while the setting was `Record` or `Allow`. Setting that policy, or changing the role it gives, on a workspace that already owns one is asked (the table above). So look at a workspace's join policy before giving it ownership, and under `Refuse` review the join policy of the workspaces that already own data.

### Where to find the permission, the setting and the record

| What | Where |
|------|-------|
| The override permission, `datastores:override-owner` ("Override Data Store Owners") | Role management: the permissions of a role. The Admin role holds it; it acts only for a caller signed in to the global tenant. |
| The setting | The platform settings and the tenant settings (below) |
| The record | `GET /audit/changes` |

### The setting `DataStoreOwnerNonMemberWrite`

| Value | A non-member's write (row 4) | When to choose it |
|-------|------------------------------|-------------------|
| `Record` (default) | Is made and recorded in the administrative audit. If the record cannot be kept, the write is not made. The other changes in the table above are made and recorded the same way. | Nobody loses access, and every change from outside a workspace is on the record. |
| `Allow` | Is made. Nothing records it. | You do not need to know who changed a workspace's data from outside it. |
| `Refuse` | Is refused with a message that states the setting, and so is every other change in the table above. Only members and the platform override change an owned item or release it, and make the changes in the table above that give standing in its workspace. | What a workspace owns is for its members. Standing can still be given in the two ways the setting does not cover, above. |

The value is written exactly as above. Any other text fails the write and the message lists the choices.

### Where to set it

The first of these that states a value applies, for the tenant of the workspace that owns the item:

| Level | How | Who |
|-------|-----|-----|
| Tenant | `PATCH /tenants/{TenantId}/settings/DataStoreOwnerNonMemberWrite` with `{"value": "Refuse", "locked": false}` | `tenants:write` in that tenant, or a platform administrator. Needs a platform value to exist, and is ignored while the platform's is locked. |
| Platform | Acting in the global tenant. `PATCH /platform/settings/DataStoreOwnerNonMemberWrite` with `{"value": "Record", "locked": false}` states it, and creates the platform's record where there is none (none is seeded); `"locked": true` stops every tenant from changing it. While the record is switched off the route answers 409 `SETTINGS-42902`: `PATCH /settings/server/DataStoreOwnerNonMemberWrite` with `{"isActive": true}` (`settings/server:write`) makes it active | Platform administrators (anyone else is refused with 403) |
| Host | `ServiceTypeDefaults.Override(DataStoreOwnerWriteOption.Instance, SettingDefinitions.DataStoreOwnerNonMemberWrite, "Refuse")` while the host registers its services; applies where no platform value is set | Whoever builds the host |
| Default | `Record`, declared by `DataStoreOwnerWriteOption` | Applies where none of the above states a value |

No seed row is needed. The settings lists show a setting only once the platform has a value for it, so this one appears there after its record is created (the platform route, above), and without a description unless one is added.

An organization's value of this setting is not read. A change takes effect on the next write; no restart is needed. A setting that cannot be read fails the write: the default is never used in place of a value that could not be read.

### The record

Recorded writes appear at `GET /audit/changes`, one entry for each path or container, written before the change: the actor, the time, the store, path, container, owning workspace, and the definition before and after.

| Write | Change kinds (`Add`, `Change`, `Delete`, `Assign`, `Release`, `Run`) | Level |
|-------|--------------------------------------------------------------|-------|
| Platform override | `DataStoreOwnerOverride…` | Platform |
| Non-member under `Record` | `DataStoreNonMemberWrite…` | Tenant |
| Standing given by the platform override (`MemberAdd`, `RoleRaise`, `RequestApprove`, `AutoApproveOpen`) | `WorkspaceOwnerOverrideGrant…` | Platform |
| Standing given by a non-member under `Record` | `WorkspaceNonMemberGrant…` | Tenant |

A release by a detach, a close or a delete is recorded as `Release`, one entry for each path or container. An entry for standing states the workspace, who was given it and the role.

A run to be recorded has one entry of kind `…Run` for each owned item it writes, written before the start is accepted and stating the pipeline, the run roles, the item and its owner. It states that the run was admitted to write the item, not that it wrote rows: a start refused afterwards, or a run that fails, leaves the entry as it is. A start whose record cannot be kept is refused.

An entry whose change then answered a failure is followed by a second entry with `Failed` on the end of the kind. Where that second entry cannot itself be written, this is logged, the change still answers its own failure, and the first entry stands alone. A change that ends by throwing instead of answering gets no second entry, and a write whose answer was lost on the way back gets one although the database may have applied it: an entry with no `Failed` one after it is not proof that the change was made, nor is a `Failed` one proof that it was not.

## Plugin Architecture

The authorization layer is decoupled from authentication. Any provider that populates `ClaimsPrincipal` works:

1. **JWT** (built-in) -- extracts `sub`, `name`, `role` claims
2. **Entra ID / Azure AD** -- populates ClaimsPrincipal via OIDC
3. **AWS Cognito** -- populates ClaimsPrincipal via JWT
4. **Custom** -- any provider implementing ASP.NET Core authentication

The `ClaimsPrincipalAuthenticationContext` adapter extracts:
- `UserId` from `sub` / `nameidentifier` / `name` claims
- `Username` from `name` claim
- `Roles` from `role` claims
- `ExpiresAt` from `exp` claim

## Service-to-Service Communication

`InternalApiKeyMiddleware` handles trust between services (reference-etl, reference-scheduler). This is separate from user authorization -- it validates the `X-Internal-Api-Key` header for service-to-service calls. See [12-04 Security Hardening](12-04-Security-Hardening.md).
