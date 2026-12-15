# Fdw.Services.Users.Tests

Unit tests and Reqnroll scenarios of the users domain and its routes. They run in the test process and need no host.

## Overlapping changes to a user (FDW-8366)

`OverlappingUserChanges.feature` runs the real users domain, credential service and audience routes over a stand-in store. The stand-in keeps what is saved and retires a version only while it is the current one, and a scenario can have another host change the user just before or just after the version is read. It has no transactions or locks. `RealMsSqlUserChangeTests` (`tests/connections/Fdw.Data.MsSql.Tests`) covers those on a real SQL Server. It is skipped unless `FDW_TEST_MSSQL_CONNECTION` holds the connection string of a login that may create a database and view the server's state.

PostgreSQL and SQLite are **not proven** for these changes: no test here runs them on either.

## The proof of a user's audience on a host (FDW-8366)

No scenario sends these requests: they are sent by hand, or by the build owner, to a deployed host. **Not run yet.** They need:

- the framework, the reference half (which adds the two audience routes, the sign-in claim and `audienceTenantId` in `GET /users/me`) and a host that declares `AudienceTenantId`, on a database that has the column;
- a platform administrator (the Admin role in the global tenant) with `users:write`, `users:read` and `users:delete`, and the id of a tenant that is not the test users' own;
- two test users in one tenant, each with a password, a role that holds `users:read` (`GET /users/me` requires it), and any permission the host's API key service requires of a key (`RequiredUserKeyPermission`, `RequiredAgentKeyPermission`). Dev's values have not been read.

Never print a token, a key or a password, and never write one in an item, a commit or a log.

**Every request the proof sends (audited 2026-11-30 from the source).** Paths are as the routes declare them; send them under the host's route prefix. Read from this repository, and for the reference host from reference-servicetypes ce9e1072, which has the two audience endpoints. Neither endpoint adds a refusal to its base's. The host's one validator for these requests is for the type `UserScopedRequest` (`IdOrName` is not empty), which the audience `DELETE` and the `DELETE` of a user use; the other requests here with a `{user}` segment have request types of their own.

| Request | Refusals read | Who may send it | What it needs or shows |
|---|---|---|---|
| `POST /auth/password`, body `username`, `currentPassword` and `newPassword`, once for each new test user | one 400 with the same text for all of these: the user cannot be read or is not found, the current password is not proved, or the new password cannot be stored. It answers 204 when the password is changed | anyone | a new user's first password must be changed before the first sign-in: until then the login answers 403 with `passwordChangeRequired` |
| `POST /auth/login`, body `username`, `password` and `flowName` | **`flowName` is required, and there is no default flow**; a flow that cannot be selected; a first password not changed yet (403); a sign-in the flow refuses | anyone | `PasswordLogin` answers an access token. `PasswordSession` sets a session cookie and answers no access token: keep the cookie in a private file. Both flows must be on the host |
| `POST /users/{user}/keys`, body `kind` (`agent`, then `user`) and `label`; for each test user, 201 | the user exists; the caller may manage its keys; the kind is one the host holds (USERSENDPOINTS-21051, 400) | the user itself, or someone who administers the account; no permission policy on the route | the raw key is in this answer only |
| `PATCH /users/{user}/audience`, body `tenantId`; the first user only, 204 | not a platform administrator (USERSENDPOINTS-100013, 403); no tenant or an empty one (21055, 400); a tenant the platform does not hold, or an unknown user (404 each); a change that cannot be recorded (91053), or sign-ins that cannot be ended (91054): stored, but answered as a failure; the user changed at the same time (CMDDATA-42023 or SERVICES-41062, 409): nothing is stored, so send it again | `users:write` and a platform administrator | the tenant; the host registers `IAdministrativeAudit` and `ITokenRevocationStore` |
| `GET /users/me` with the first user's access token and session cookie from **before** the change; then the same for the second user | the first user's are refused, 401 | `users:read` | the second user's still answer 200: only the changed user's sign-ins end. The keys of both still answer 200 |
| `GET /users/me` with each user's agent key and token, and with the access token (`PasswordLogin`) and the session cookie (`PasswordSession`) of sign-ins made **after** the change | no user id in the caller's claims; the user, its role assignments, one of its roles or its memberships cannot be read or found | `users:read` | `audienceTenantId` is the tenant given on all four for the first user, and null on all four for the second. Only the cookie shows that a session keeps the claim; `tenantId` is each user's own tenant |
| `PATCH /users/{user}/audience` as a tenant's administrator who holds `users:write`, for a user of its own tenant | 403, USERSENDPOINTS-100013 | - | the stored audience does not change |
| `DELETE /users/{user}/audience`, 204, then `GET /users/me` with the first user's agent key, and with its access token and cookie from before the `DELETE` (they carried the tenant) | as for `PATCH`, without the tenant's; the token and the cookie are refused, 401 | as for `PATCH` | with the key, `audienceTenantId` is present and null: within the host's cache poll (10 seconds unless it states another). After a new sign-in it is null too |
| `DELETE /users/{user}/keys/{keyId}` for each key, with the kind in the query (`?kind=agent` or `?kind=user`), 204 | the kind is one the host holds (USERSENDPOINTS-21044, 400) | as for minting | the keys are gone |
| `DELETE /users/{user}` for both users, 204 | a user that is not found (USERSENDPOINTS-31014, 404), or one the provider does not delete | `users:delete` | the test users are gone |

`GET /users/me` answers the **claim**, never the stored user. If it read the stored user, the proof would pass for a key that carried nothing.

### The same with `TenantAdministratorsSetOwnAudience` on (FDW-8386)

**Not run yet.** The setting is `Users:Default:TenantAdministratorsSetOwnAudience` (as an environment variable, `Users__Default__TenantAdministratorsSetOwnAudience`). It is off unless a host states `true`. It is read once, when the host registers, so a change needs a new start. A value that is neither true nor false stops the registration.

**Run this on a scratch host and database, never on a host that serves a slot:** it needs a changed setting and a start with each value.

Who sends the requests decides what they prove:

- **The tenant's administrator** holds the Admin role, is signed in to the tenant the user is homed in, and has `users:write`. **Someone with the Admin role in the global tenant is a platform administrator.** They may set any audience whatever the setting is, so their requests prove nothing about it.
- **Check the code as well as the status.** A caller without `users:write` is answered 403 by the route's permission, before the setting is looked at. The refusals below are USERSENDPOINTS-100013.

`T` is the tenant of the first user and of its administrator. `X` is another tenant that the platform holds. The first user starts with no audience. "Stored" is that user's current `AudienceTenantId`, read from the scratch database; read no other column of its row. Send these in order:

| Setting | Request | Answer | Stored after |
|---|---|---|---|
| off | the tenant's administrator: `PATCH`, `T` (**the control**: the same request, caller and user as in the next row but one) | 403, 100013 | none |
| on | the tenant's administrator: `PATCH`, `X` | 403, 100013 | none |
| on | the tenant's administrator: `PATCH`, `T` | 204 | `T` |
| on | the tenant's administrator: `DELETE` | 204 | none |
| on | a member of `T` who has `users:write` and not the Admin role: `PATCH`, `T` | 403, 100013 | none |
| on | a platform administrator: `PATCH`, `X` | 204 | `X` |
| on | the tenant's administrator: `PATCH`, `T`, then `DELETE` | 403, 100013, both times | `X` |
| on | the tenant's administrator: `PATCH`, `X`, for a user homed in `X` | 403, 100013; or 404, 31016, if the caller cannot see that user | that user's is unchanged |
| on | a platform administrator: `DELETE` | 204 | none |
| `perhaps` | start the host | it does not start | - |
