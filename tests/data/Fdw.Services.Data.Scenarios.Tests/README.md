# Fdw.Services.Data.Scenarios.Tests

The data option routes of FDW-5663 written as Gherkin scenarios (Reqnroll on xUnit v3). Scenarios are tagged with the story whose route they check (@FDW-5664, @FDW-5665, @FDW-5666) and the feature files carry @FDW-5663. They call a running host over HTTP; they name no FDW project and mock nothing.

A run writes a Cucumber Messages file to `report/cucumber_messages.ndjson` (reqnroll.json). TechCom reads that file.

## What a run needs (environment variables, none has a default; a missing one stops the scenario and names the variable)

| Variable | Meaning |
|---|---|
| FDW_SCENARIO_HOST | Base address of the host that serves the routes. |
| FDW_SCENARIO_HOST_WITHOUT_OPTIONS_TABLE | A host whose three DataOptions settings are NOT set, for the DATA-121670 scenario. |
| FDW_SCENARIO_DATASTORE, FDW_SCENARIO_PATH | The data store and path under which the containers below are declared. |
| FDW_SCENARIO_TOKEN_READ, _WRITE, _NONE | Bearer tokens of three people: datastores:read only, datastores:write, and neither. Never printed. |
| FDW_SCENARIO_VALUES_CONTAINER | A container dedicated to the column values scenarios whose column "Division" holds exactly the values listed in ColumnValues.feature's Background (the first step of each such scenario checks this and fails naming the difference). |

The option rows scenarios use two containers named "Teams" and "Players" under that data store and path, each with the columns "Division" and "Conference" (Teams) and "Name" (Players), and a data options table named by the host's three server settings. They remove every row they wrote.

## Test people and settings (every story's scenarios: `Fixture/people.sh`)

One script sets up and removes the people and checks the settings. build-agent runs it around a host run.

**What the run needs from the host owner, before the run:**

- A file holding a bearer token of an administrator who acts in the **global** tenant and may switch into the two tenants below. In each of them it creates and deletes users (`users:write`, `users:delete`) and roles, and reads and sets a role's permissions (`settings/role:read`, `:write`, `:delete`).
- The slugs of two tenants, neither the global nor the default tenant: `FDW_SCENARIO_TENANT`, where the scenario people act, and `FDW_SCENARIO_OTHER_TENANT`, for the people of another tenant. Rows of the global and the default tenant are read by every tenant, so a person of another tenant would find what the scenarios make there.
- The scenarios' data store and its connection must be readable from `FDW_SCENARIO_TENANT`: owned by it, by the global tenant or by the default tenant.
- A host that states the server setting `DescriptionLanguage`. The script stops without it and sets none.

**On dev** (checked 2026-11-29): the dev test administrator's token is the one file. It acts in the global tenant `fdw` and, switched into either tenant below, holds the five permissions above. Use `FDW_SCENARIO_TENANT=afc` and `FDW_SCENARIO_OTHER_TENANT=nfc`. The script looks up their ids with `GET /tenants`, because a rebuilt database gives the seeded tenants new ids (it did on 2026-11-29).

**Tenants of the people.** The settings person acts in the administrator's own (global) tenant: a server setting row is written under the tenant its writer acts in, and only a row of the global or default tenant is read by every tenant. The other-tenant people act in `FDW_SCENARIO_OTHER_TENANT` and everyone else in `FDW_SCENARIO_TENANT`. `create` checks that each sign-in lands in its tenant.

**The order of a run.** The token file and the people directory are mode 600 and 700, outside every git work tree.

```
export FDW_SCENARIO_HOST=<host>  FDW_SCENARIO_CONFIRM=<the same host>
export FDW_SCENARIO_PEOPLE_DIR=<an empty directory>            # mkdir -m 700
export FDW_ADMIN_TOKEN_FILE=<file>  FDW_SCENARIO_TENANT=<tenant slug>  FDW_SCENARIO_OTHER_TENANT=<tenant slug>
Fixture/people.sh create
for p in read write containers none settings lists configuration console secrets other-tenant other-tenant-lists glossary glossary-global maintenance maintenance-global; do
  v=${p^^}; export "FDW_SCENARIO_TOKEN_${v//-/_}=$(< "$FDW_SCENARIO_PEOPLE_DIR/token-$p")"
done
export FDW_SCENARIO_RUN_ROLE=scenario-lists-role
# ... the other variables below, then the run. If a token has expired: Fixture/people.sh token, then export again.
Fixture/people.sh remove
```

| Person (user `scenario_<person>` with `-` as `_`; role `scenario-<person>-role`) | Variable | Permissions | Added for |
|---|---|---|---|
| read | FDW_SCENARIO_TOKEN_READ | `datastores:read` | FDW-5663 |
| write | FDW_SCENARIO_TOKEN_WRITE | data stores, data sets, `connections:read`, container read, data views, tags (read, write, delete); no workspace permission, so the owning-workspace scenario's outsider changes a workspace only by its membership | FDW-5663, FDW-8007, FDW-8143, FDW-8144, FDW-9475 |
| containers | FDW_SCENARIO_TOKEN_CONTAINERS | `datastore-containers:read`, not `datastores:read` | FDW-8144 |
| none | FDW_SCENARIO_TOKEN_NONE | no role | FDW-5663, FDW-8146 |
| settings (the administrator's tenant) | FDW_SCENARIO_TOKEN_SETTINGS | `settings/server:read`, `:write` | FDW-8143, FDW-8145, FDW-8146 |
| lists | FDW_SCENARIO_TOKEN_LISTS | the nine lists: read, write, delete where there is a delete route; tags; `organizations:read`, to read the id of the organization a new pipeline is made in and that organization's roles (a tenant role's permissions hold at every organization of the tenant, so no membership is needed); for the lists that read every row: `schedules:read`, `notifications/lists:read`, `settings/server:read`, `configurations:read`, `quality/rules:read`, `datastores:read`, `categories:read`, `evaluations:read` (the policies, FDW-9493) | FDW-8145, FDW-8147 |
| configuration | FDW_SCENARIO_TOKEN_CONFIGURATION | connections and workspaces: read, write, delete; data sets (the transformation routes): read, write, delete; evaluations: read, write | FDW-8146 |
| promotion | FDW_SCENARIO_TOKEN_PROMOTION | `workspaces:read`, `:write`, `:delete`; `datastores:read`, `:write`, `:delete`; `connections:read`; `datasets:read`, `:write`, `:delete`; `data-views:read`, `:write`, `:delete`; `calculation-entities:read`, `:write`, `:delete` (the promotion scenarios: two workspaces, a data set and a data store each owns, the promotion between them; the owning-workspace scenarios also make a data view and a calculation; ConcurrentConfigurationWrites.feature sends its data set creates, promotions and updates as this person) | FDW-8982, FDW-9165, FDW-9475, FDW-9487 |
| console | FDW_SCENARIO_TOKEN_CONSOLE | `pipelines:read`, `:hold`, `:offer`, `:answer`; `users:read`; `settings/role:read`; the Studio's entry reads (`categories:read`, `configurations:read`, `messages:read`, `quality/rules:read`, `evaluations:read`, `schedules:read`, `workspaces:read`); the data set editors (`datasets:read`, `datasets:write`, `datastores:read`, `connections:read`). It edits a data set its tenant owns (on dev `AfcPlayers`, AFC's own); the setup makes no data set, no pipeline and no run that asks this person: an offer needs a pipeline on the host, an answer a run that asks this person. | 1.7.0 console screens (RUI-1487, RUI-1488) |
| other-tenant (second tenant) | FDW_SCENARIO_TOKEN_OTHER_TENANT | `datasets:read`, `datastores:read`, `datastore-containers:read`, `data-views:read`, `connections:read`, `evaluations:read` | FDW-8143, FDW-8144, FDW-8146 |
| secrets (the administrator's tenant) | FDW_SCENARIO_TOKEN_SECRETS | no role of its own: the seeded `Admin` role, held in the global tenant. The secret manager list asks `system:admin`, the platform administrator's policy, which no permission grants (`PermissionClaimsPreProcessor` answers it from the Admin role and the global-tenant claim). It also makes and searches the identities (FDW-9223): only a platform administrator states the secret an identity reads (SECRETMANAGER-20002 refuses any other), the identity is written in the global tenant the administrator acts in, and the identity list answers the tenants its caller reaches (FDW-9266), so the lists person does not reach it. It makes the tenants of NewTenantStartingRoles.feature, and for each one a person who is its first administrator. After the scenario it disables and deletes the tenant and then deletes the person (FDW-10579, FDW-11063). It is never a member of such a tenant, because disabling a tenant ends the sign-ins of its members. `remove` deletes the user; the seeded role stays | FDW-8147 |
| tenant-admin | FDW_SCENARIO_TOKEN_TENANT_ADMIN | no role of its own: the seeded `Admin` role, held in the scenarios' own tenant (`FDW_SCENARIO_TENANT`), not the global one, so not a platform administrator. The secret manager scenarios ask that it is refused the list and a seeded manager by its name (FDW-9246). `remove` deletes the user; the seeded role stays | FDW-9246 |
| operator | FDW_SCENARIO_TOKEN_OPERATOR | no role of its own: the seeded `Operator` role, held in the scenarios' own tenant. The route-scenario fixtures make and run a quality evaluation with it and ask that it is refused a pipeline evaluation. `remove` deletes the user; the seeded role stays | FDW-9867 |
| viewer | FDW_SCENARIO_TOKEN_VIEWER | no role of its own: the seeded `Viewer` role, held in the scenarios' own tenant. The route-scenario fixtures ask that it reads and runs quality evaluations, reads no other evaluation and changes none. `remove` deletes the user; the seeded role stays | FDW-9867 |
| datareader | FDW_SCENARIO_TOKEN_DATAREADER | no role of its own: the seeded `DataReader` role, held in the scenarios' own tenant. The route-scenario fixtures ask that it runs a quality check and reads its history and the counts with `datasets:read` alone, and creates none. `remove` deletes the user; the seeded role stays | FDW-9867 |
| glossary | FDW_SCENARIO_TOKEN_GLOSSARY | `categories:read`, `:write`, `:delete` (GlossaryTermCategoryScope.feature: the scenarios' tenant's own Glossary category) | FDW-9615 |
| glossary-global (the administrator's tenant) | FDW_SCENARIO_TOKEN_GLOSSARY_GLOBAL | `categories:read`, `:write`, `:delete`; `datastores:read`, `:write` (the glossary term routes' policies). It acts in the global tenant, so the category and terms it writes are shared and it reads every tenant's categories: it files a shared term under the scenarios' tenant's category and is refused (DATASETS-20016), then under its own shared category. The other-tenant person reads the glossary list | FDW-9615 |
| maintenance | FDW_SCENARIO_TOKEN_MAINTENANCE | `pipelines:read`, `:write`, `:delete`, `:execute`; `scripts:read`, `:write`; `schedules:read`, `:write`, `:delete`; `datastores:read`, `:write`; `connections:read`, `:write`; `organizations:read`; and the seeded `DataEngineer` role (MaintenanceOnASchedule.feature). It acts in the scenarios' own tenant, so its schedule may not maintain a store that a host declares | FDW-10373 |
| maintenance-global (the administrator's tenant) | FDW_SCENARIO_TOKEN_MAINTENANCE_GLOBAL | the same as `maintenance`, in the global tenant | FDW-10373 |
| other-tenant-lists (second tenant) | FDW_SCENARIO_TOKEN_OTHER_TENANT_LISTS | the read permissions of the nine lists; `schedules:read`, `tags:read`, `notifications/lists:read`, `organizations:read`, `quality/rules:read`, `evaluations:read`, `datastores:read` | FDW-8145, FDW-8147 |

A new user's first password is always marked must-change (`PasswordSignInMethod`), and a sign-in with it is refused (403, USER-51002). So `create` changes it at once through `POST /auth/password`, the anonymous route for a password that must be changed, and keeps only the new password. The host must serve that route. `create` reads each person's tenant from the `tenantId` claim of its token, not from `GET /tenants/current`, which asks `tenants:read`.

Every user also holds the seeded platform role `PasswordSignIn` (permission `signin:password`): the password sign-in flows require it, and a user without it is refused with 403 however correct the password. The `none` person holds only that role.

**A story that needs another person or permission** adds it to the script's `PEOPLE` and `perms_of`, adds its row here and says so in its own section.

- `create` records in the people directory each role and user it made. A second `create` changes no role, user or setting: it makes what is missing, sets a recorded role's permissions only where they differ, and signs the people in again.
- A role or user of one of these names that this directory did not create stops `create`. It is not changed, and `remove` does not delete it.
- **A server setting cannot be deleted** (no route removes one). `create` notes the record the host holds for `DescriptionSearchReach` in `reach-before`: that there is none, or its value and whether it is active (a record that is switched off, `isActive` false, is read as not stated; the settings reader skips it). `remove`, and the scenarios' after-hook, put back that record: the same value and the same active flag, written only when the record differs from what was found. A host that held no record ends with the record at `FDW_SCENARIO_DECLARED_REACH`, active (see the variable), written only when the record now differs from that and read back by `GET`; the after-hook fails the scenario if the read-back differs, and `remove` stops if it does. A `reach-before` in the old form (a bare value) stops `remove`: delete it, and the reach is left as it is. A switched-off record is not covered by the upgrade steps' calls except `PATCH /settings/server/DescriptionSearchReach` with `"isActive": true` (FDW-8356), so a cleanup writes `isActive` false only to put back a record it found switched off, and never to a record it found active or to a host that held none.
- `remove` deletes what the record lists, users first, and the files the script wrote. A second `remove` changes nothing.
- If the host's database was rebuilt between `create` and `remove`, the people can no longer sign in: `remove` says to delete `reach-before` and run it again.
- No token or password is printed, passed as an argument or kept anywhere but the mode-600 files.

The script has not been run against a host. Its own logic was run against a stand-in that answers the routes it calls.

## Features that change a shared row run alone

xUnit runs the features side by side on one host. A feature that changes a row other features read or use takes the tag `@nonparallelizable`: it starts after the
features without the tag have ended, and runs with no other. Today these are the description features (below) and `AppSwitches.feature`.

## The description features run one at a time

Every feature of FDW-7441 (the description and field searches) is tagged `@nonparallelizable`, and `reqnroll.json` turns that tag into
xUnit v3's `ReqnrollNonParallelizableFeatures` collection, which runs alone (`@xunit:collection` is ignored by the xUnit v3 generator).
They share the host's one `DescriptionSearchReach` server setting, and each writes descriptions the others read: run side by side on
1.7.0 dev (scen-desc-170) they set the setting at the same moment (a unique-key refusal, then 409) and deadlocked on the descriptions
read (503 MSSQL-81000). A new feature of FDW-7441 takes the tag too.

## A data set's owner (FDW-11065, FDW-11068: `Features/DataSetOwnerChange.feature`)

A person who may change data sets cannot give a data set of one workspace to another without the right to manage the first. It needs no person or permission of its own: `configuration` makes both workspaces and the data set, `write` (no `datasets:grant`) asks for the change, and `none` reads. It reads the `KindOrders` fixture of the data set kind scenarios (`Fixture/setup-kinds-data.sql`, `setup-kinds-configuration.sql`), `FDW_SCENARIO_DATASTORE` and `FDW_SCENARIO_PATH`. The scenarios of FDW-11068 give a data set to the organization of `FDW_SCENARIO_ORGANIZATION`, which `lists` finds; it is one of the scenarios' own tenant.

## Data set kinds (FDW-8007: `Features/DataSetKinds.feature`)

A data set gains and loses sources and its kind follows (FDW-6806, FDW-6807). The scenarios create their own data sets and delete them. They need a host that carries FDW-6807 and FDW-6808 (a join is sent with its list of column pairs), `FDW_SCENARIO_HOST`, `FDW_SCENARIO_TOKEN_WRITE` (the writer holds the data set permissions, `connections:read` and `datastores:delete`: `Fixture/people.sh`), `FDW_SCENARIO_DATASTORE` and `FDW_SCENARIO_PATH`.

A data set over two data stores is Federated. The scenarios that need the second one make it in a Given step through the API and delete it afterwards: a data store of their own over the connection of `FDW_SCENARIO_DATASTORE`, with the same path and the container `KindRegions`. So no second data store is seeded or configured, and no further secret is needed.

The routes are called under `/api/v1`. The fixture is `Fixture/setup-kinds-data.sql` (tables `KindOrders` rows 1 to 3, `KindCustomers` rows 1 and 2, `KindRegions` row 7, `KindClosed` row 9, all in the path's schema) and `Fixture/setup-kinds-configuration.sql`, removed by the two `teardown-kinds-*` scripts; it does not need the data option fixture. A failure forced in the middle of a move has no scenario: a running host gives no way to force one and no switch is built for it; `RecursiveCascadeSaveTests` (FDW-7136) holds it. A Federated data set does not page in the store, so the row route refuses a page of it (DATA-20004); its scenario records that refusal and reads no rows. The proof is that the kind follows the sources on a real host; rows from a Federated set on the row route are the product work of FDW-876 and FDW-884, not planned into 1.7.0 (release manager, 2026-11-29).

Nothing assumes tst. The run is started by TechCom's runner (TC-1578) or by build-agent, after the build, against the host named by the variables.

**Every request the seven scenarios send (audited 2026-11-29 after the first dev run, before the second).** Routes are under `/api/v1`; every request is sent as the writer (`FDW_SCENARIO_TOKEN_WRITE`). Read from FDW `internal` e2c6025fe1 and reference-servicetypes e3b37446 (the host's own validators). The first run (build-agent, 2026-11-29, `.worktree-gate/runs/20261129-155023-scen-8007-kinds-dev.log`, hosts on pack 6154) passed 1 of 7; the last column says what it showed and what changed.

| Request (step) | Route and verb as the endpoint declares them | Validator and endpoint refusals read | Permission | Rows it needs | First run, and the change |
|---|---|---|---|---|---|
| Create the data set (`a data set of one source over the orders container`) | `POST /datasets`, 201 (`CrudCreateEndpointBase`) | Host `CreateDataSetRequestValidator`: `name`, `version`, every field states `isFilterable`. FDW: `isNullable` and `isFilterable` chosen on a new field; the kind is derived from the sources | `datasets:write` | the data store and path of `FDW_SCENARIO_DATASTORE`/`_PATH`; containers `KindOrders`, `KindCustomers` with a key each (`setup-kinds-configuration.sql`); their tables (`setup-kinds-data.sql`) | 201 in all seven. The `OrderKey` field now states `isKey: true` (`CustomerKey` states `false`): see the row read |
| Read the data set (snapshot, kind, strategy) | `GET /datasets/{Name}` (`GetDataSetEndpointBase`, `ReadByBody` false) | host `DataSetNameRequestValidator`: name | `datasets:read` | the data set | 200 |
| Field history (snapshot) | `GET /datasets/{Name}/fields/{Field}/history` (`GetDataSetFieldHistoryEndpointBase`) | none beyond the data set and field existing | `datasets:read` | the data set | 200 |
| Change the sources (every `When` and `Given ... has gained`) | `PATCH /datasets/{Name}` (`CrudUpdateEndpointBase`) | Host `UpdateDataSetRequestValidator`: name; `version` only when sent. FDW: `ValidateKindParts` (a Simple set takes no joins and no combination; options only on Federated), `ValidateFederationStrategy` (an unknown strategy on a Federated set: DATASETS-20003), `DataSetLeftoverRules` (DATASETS-20042). Join members are `leftSource`, `rightSource`, `joinType`, `columns` of `leftField`/`rightField` (`DataSetJoinPayload`) | `datasets:write` | for the regions bodies, the second data store | 200 for join and union, 400 DATASETS-20042 as written, 200 for the full removal. The join's `ordinal` member is gone: `DataSetJoinPayload` has none and the route dropped it |
| Read rows (`reading the data set answers {int} rows`, `the person reads the data set a page at a time`) | `POST /data/{DataSetName}` with `skip` 0, `take` 50 (`QueryDataSetDataEndpointBase`) | `DataSetReadGate.Readable`: a kind that does not page in the store is refused (DATA-20004); `DataSetKeyOrder.For`: a page is read in the order of the data set's key fields, and a set that declares none is refused (DATA-20004); the order is never taken from the source container | `datasets:read` | `KindOrders` rows 1 to 3, `KindCustomers` 1 and 2, `KindRegions` 7 | 400 DATA-20004 "declares none" in the three scenarios that read (join, union, back to Simple): the data set declared no key field. Fixed by `isKey` on `OrderKey`. A Federated set is refused by its kind (FDW-876, FDW-884), so the Federated scenario now expects that refusal instead of 4 rows |
| Read the scenario data store (`a second data store ... holds the regions container`) | `POST /datastores/get` with `name` in the body (`GetDataStoreEndpointBase.ReadByBody`, FDW-978); no GET names one | host `DataStoreNameRequestValidator`: name. The answer gives `connectionName` only to a caller who holds `connections:read` | `datastores:read` | the scenario data store | 405: the step sent `GET /datastores/{name}`, a route the host has not served since 2026-11-01. Fixed |
| Create the second data store | `POST /datastores`, 201 (`CreateDataStoreEndpointBase`) | Host `CreateDataStoreRequestValidator`: `name` 3 to 128, `connectionName`. FDW: classification ids (none sent: NotYetClassified), datum type ids (none sent: NotYetTyped), `frameworkDataType` a `DataTypes` name (`Int32`), `storeType` one the connection offers (taken from the read answer), container refusals (file options, name, paging: none stated), Surrogate key on `Id` | `datastores:write` | the connection of the scenario store, readable from `FDW_SCENARIO_TENANT`; table `KindRegions` in the path's schema | not reached (the read before it failed) |
| Remove the data set (after the scenario) | `DELETE /datasets/{Name}`, 204 (`CrudDeleteEndpointBase`) | exists | `datasets:delete` | the data set | 204 (the passing scenario's clean-up) |
| Remove the second data store (after the scenario, after the data set) | `DELETE /datastores/{Name}`, 204 | exists | `datastores:delete` | the store | not reached |

What only a run can show: whether the host takes a second data store that declares a path of the same name and physical path over the same connection (`POST /datastores` reads no rule against it); whether the union of `KindOrders` and `KindCustomers` answers 5 rows (two of them share an `OrderKey`, which is the key a page is ordered by; one page of 50 holds them all); and the federated scenarios' kinds and refusals after the store is made.

## Closed containers (FDW-11100: `Features/ClosedContainers.feature`)

A data set over a container that asks for a permission gives no rows to a person who does not hold it. The scenarios use the data set kinds fixture and variables above. `KindClosed` in that fixture asks for `scenario:kind-closed`, a permission of no scenario person.

| Request | Permission |
|---|---|
| `POST /datasets`, `DELETE /datasets/{Name}` | `datasets:write`, `datasets:delete` |
| `POST /data/{DataSetName}` | `datasets:read` |
| `POST /schema/preview` with `dataSetName` | `datastores:write`, as the hosts ask |

## Description search (FDW-8143: `Features/DataSetDescriptionSearch.feature`)

The data set list finds a data set by its names, its description and the descriptions of its fields and samples. The scenarios create their own data sets over the kinds fixture (`KindOrders`) and delete them. They need a host that carries FDW-8143, states `DescriptionLanguage`, and, beside `FDW_SCENARIO_HOST`, `FDW_SCENARIO_DATASTORE`, `FDW_SCENARIO_PATH` and `FDW_SCENARIO_TOKEN_WRITE`:

| Variable | Meaning |
|---|---|
| FDW_SCENARIO_SETTLE_SECONDS | Required by the domain list scenarios (FDW-8145, FDW-8147): how long after the run last wrote `DescriptionSearchReach` a search waits before it asks, so that a host that answers a list for the host the setting was written on (the ETL host's pipelines, scripts and webhooks) has dropped its cached reach. A host drops a changed setting at its next cache-change poll, every `CacheChangePollIntervalSeconds` (the stated server setting, or the 10 the host declares at registration where none is stated; `GET /settings/server/CacheChangePollIntervalSeconds` says which), so set it to that number plus one. A whole number above zero; no wait when the run has written no reach. |
| FDW_SCENARIO_TOKEN_SETTINGS | A person who may read and change server settings: the scenarios set `DescriptionSearchReach` (and switch it on) and put back the record the host held (its value and active flag; a record cannot be deleted, so a host that held none ends with the record at `FDW_SCENARIO_DECLARED_REACH`, active). |
| FDW_SCENARIO_TOKEN_OTHER_TENANT | A person of another tenant who holds `datasets:read`. |
| FDW_SCENARIO_TOKEN_EVALUATIONS_READ | A person of the scenario people's own tenant who holds `evaluations:read` only (person `evaluations-read`, FDW-9589). The data scenarios do not use it: the ETL scenarios read it, for a refusal that differs from the writer by its grant alone. |
| FDW_SCENARIO_PART_LENGTH | The host's description part length (`DescriptionServiceTypes.PartLength`). The data set scenarios do not read it; the other stories' scenarios below do. |
| FDW_SCENARIO_DECLARED_REACH | **Required when the host held no record of `DescriptionSearchReach` when the run started**, and then only: the run owner's statement of the reach the host registers for it, which must equal what `DefaultDescriptionServiceType` declares (dev: `Everything`). No route returns the declared value, so the script and the hooks cannot read it from the host, and nothing stands in for it: with no record and the variable unset, `people.sh create` and `remove` stop and the first scenario that sets a reach fails, before anything is written. A record cannot be deleted, so the cleanup leaves the record the scenarios made at this value, active, which is how a host with no record behaves; it writes only when the record differs, then reads it back. The equality with the host's registration is checked by behavior, once per proof round: the clean run's baseline (a host with no record finds a word in a description, as the declared value says) must agree with this variable, and a baseline that disagrees fails the round. |
| FDW_SCENARIO_TWO_PARTS_DATASETS, _FIRST_DATASETS, _SECOND_DATASETS | For `@two-parts-fixture`: a data set whose description the fixture stored in two parts, its first part and its second part. The fixture splits a description, so the run knows what each part holds (a route-made description of two parts has its own scenario, which needs `FDW_SCENARIO_PART_LENGTH` and a host that states no `DescriptionMaximumLength` below it). Make a data set through the API with a description of at least 20 characters, within one part, whose first ten and last ten characters appear nowhere else in it, then run `Fixture/setup-list-two-parts.sql` with `DescriptionType=DataSet`, `Thing=<its name>` and `First=<the first part>` (at least 10 characters, and the rest at least 10). Set the three variables to the name, `First` and the rest. Restart the host after the script and after `teardown-list-two-parts.sql`. |
| FDW_SCENARIO_BROKEN_DATASET | For the `broken-parts` scenario: a data set whose description is in two parts, made as for `@two-parts-fixture` (its own data set, not that one), then broken with `Fixture/setup-search-broken.sql` (restart the host; `teardown-search-broken.sql` restores it). |

The scenarios change a server setting, so they run alone, in the same window as the other fixture runs. This story added the people `settings` and `other-tenant` (see Test people and settings). Neither the scripts nor the scenarios have been run by their author.

## Domain list description search (FDW-8145: `Features/DomainListDescriptionSearch.feature`)

The pipeline, script, webhook, calculation, notification, notification rule, role, permission and identity lists find a thing by its name and its
description, and a pipeline by a parameter's. The scenarios make their things through the create routes and delete them. Notification rules and
identities have no delete route: what a scenario makes of them stays on the host, a rule switched off and an identity nothing uses. Permissions have no
create route: their scenarios search a seeded permission. **Their author has not run the scenarios or the scripts: the first run is their test.**

They need a host that carries FDW-8145 and states `DescriptionLanguage`, with the routes under `/api/v1` (an API host that forwards the pipeline, script
and webhook routes to the ETL host serves them all), and, beside `FDW_SCENARIO_HOST`, `FDW_SCENARIO_DATASTORE`, `FDW_SCENARIO_TOKEN_SETTINGS` and
`FDW_SCENARIO_PART_LENGTH` (see the description search section):

| Variable | Meaning |
|---|---|
| FDW_SCENARIO_TOKEN_LISTS | A person with the read and write permissions of the nine lists (`pipelines`, `scripts`, `webhooks`, `calculation-entities`, `notifications`, `notifications/rules`, `settings/role`, `identities`), delete where there is a delete route, the right to link tags, and `organizations:read` (a new pipeline is made in an organization, stated in `orgId`). |
| FDW_SCENARIO_TOKEN_OTHER_TENANT_LISTS | A person of another tenant with the read permissions of the nine lists. |
| FDW_SCENARIO_RUN_ROLE | A role the person holds, stated as a webhook's run role. |
| FDW_SCENARIO_ORGANIZATION | The slug of the organization the scenario pipelines belong to (on dev `default`): `POST /pipelines/graph` refuses a pipeline that states no `orgId` when its maker acts in no organization (PIPELINEOWNER-20006). Its id is found with `GET /api/v1/organizations` as the lists person. |
| FDW_SCENARIO_NOTIFICATION | A console notification service the host holds, for the notification rules (the dev seed has `DevConsole`). |
| FDW_SCENARIO_SECRET_MANAGER | A secret manager the host holds, for the identities. No secret is read. |
| FDW_SCENARIO_CONNECTION_BODY | (see its row below) It must state `schemaDiscovery`, the name of a discovery option its connection type offers: the create route states no default and refuses the body with Connections-20001; the scenarios refuse a file without it by name. |
| FDW_SCENARIO_TAG | A tag that exists and that the person may link to pipelines and calculations. |
| FDW_SCENARIO_PERMISSION, FDW_SCENARIO_PERMISSION_WORD | A seeded permission (its stored name, without an organization prefix) and a word of its description that is not in its name or display name. |
| FDW_SCENARIO_TWO_PARTS_<LIST>, _FIRST_<LIST>, _SECOND_<LIST> | For `@two-parts-fixture`, with `<LIST>` ROLES, NOTIFICATION_RULES and PERMISSIONS: see `Fixture/setup-list-two-parts.sql`. |
| FDW_SCENARIO_BROKEN_<LIST> | For `@broken-parts`, with `<LIST>` PIPELINES, SCRIPTS, WEBHOOKS, CALCULATIONS, NOTIFICATIONS, NOTIFICATION_RULES, ROLES, PERMISSIONS and IDENTITIES: see `Fixture/setup-list-broken.sql`. |
| FDW_SCENARIO_HOST_WITHOUT_LANGUAGE | For `@no-language`: a host that states no `DescriptionLanguage`, accepting the token of FDW_SCENARIO_TOKEN_LISTS. |

The scenarios change a server setting, so they run alone, in the same window as the other fixture runs. This story added the people `lists` and `other-tenant-lists` and uses `settings` (see Test people and settings).

## Data store, container and data view description search (FDW-8144)

`Features/DataStoreDescriptionSearch.feature`, `Features/ContainerDescriptionSearch.feature` and `Features/DataViewDescriptionSearch.feature`. The scenarios create their own data stores (over the connection of `FDW_SCENARIO_DATASTORE`), data views (over a data set they make on the kinds fixture, `KindOrders`) and one tag, and delete them. They need a host that carries FDW-8144, states `DescriptionLanguage`, the kinds fixture, `Fixture/setup-search-containers.sql` (no route sets a container's description, so the fixture declares three containers and describes two), the variables of the description search above, and:

| Variable | Meaning |
|---|---|
| FDW_SCENARIO_TOKEN_CONTAINERS | A person who holds `datastore-containers:read` and not `datastores:read` (`Fixture/people.sh` makes one). |
| FDW_SCENARIO_BROKEN_DATASTORE | For `@broken-parts` of the data store feature: a data store whose name starts with `Z`, with a description longer than the part length, created through the API and broken with `Fixture/setup-description-broken.sql` (`Type=DataStore`). |
| FDW_SCENARIO_BROKEN_CONTAINER | For `@broken-container`: `SearchParts`, set only while `Fixture/setup-description-broken.sql` (`Type=DataContainer Thing=SearchParts`) is in force. |
| FDW_SCENARIO_BROKEN_VIEW, FDW_SCENARIO_BROKEN_VIEW_CHILD | For `@broken-parts` of the data view feature: such a data view, its name starting with `Z` (`Type=DataSet`), and a view made from it before it was broken, whose name does not hold the broken view's name. |

The `@broken-container` scenarios run only between `setup-description-broken.sql` (`Type=DataContainer Thing=SearchParts`) and its teardown, with the host restarted after the setup and after the teardown (step 7 below); the other container scenarios run outside that window, since they read the same containers. This story added the person `containers`, gave `write` the permissions `datastore-containers:read`, the data view permissions and `tags:read`, `tags:write` and `tags:delete` (the tagged scenario makes its tag for the first owner `GET /tags/owners` offers that person, so the host must offer at least one, links it and deletes it), and gave `other-tenant` `datastores:read`, `datastore-containers:read` and `data-views:read`. The scenarios change the search reach setting, so they run alone. Neither the scripts nor the scenarios have been run by their author.

**On a fresh database, in this order, before the three features (scen-desc-170 ran after a reset with step 4 missing, and every container scenario failed):**

1. The dev deploy and its seed, with `DescriptionLanguage` stated.
2. `Fixture/people.sh create` (the writer, the containers person, the settings person and the other-tenant person), then export their tokens.
3. `Fixture/setup-kinds-data.sql` on the data database, then `Fixture/setup-kinds-configuration.sql` on devConfigurationDb (`KindOrders`, which the data views' data set reads).
4. `Fixture/setup-search-containers.sql` on devConfigurationDb with the data store and path of `FDW_SCENARIO_DATASTORE`/`_PATH` (`SearchOwn`, `SearchParts`, `SearchBare`).
5. Restart the host: container declarations and description reads are cached.
6. Run the three features without the `@broken-parts` and `@broken-container` scenarios.
7. For the broken container: `Fixture/setup-description-broken.sql` with `Type=DataContainer Thing=SearchParts`, restart the host, set `FDW_SCENARIO_BROKEN_CONTAINER=SearchParts`, run only `@broken-container`, then `teardown-description-broken.sql` and restart. A host starts with a broken description (FDW-10803). The other broken windows, one at a time, take the same steps: `Type=DataStore` with `FDW_SCENARIO_BROKEN_DATASTORE` and `Type=DataSet` with the two `FDW_SCENARIO_BROKEN_VIEW` variables (a view made through the API with a description over the part length: the data view route takes it), running `@broken-parts` of that feature.

A container scenario's Background now looks for the three fixture containers first and fails naming `setup-search-containers.sql` when one is missing. Each `@broken-container` scenario needs `FDW_SCENARIO_BROKEN_CONTAINER` set to `SearchParts` and fails naming the variable without it, so neither runs silently outside its fixture.

**They must not run in parallel with any feature that changes `DescriptionSearchReach`** (all the description search features do; scen-desc-170 ran four stories in parallel and got 409s on the setting, 503 deadlocks and reach-dependent scenarios with the wrong answer). This is enforced by the `@nonparallelizable` tag on each `@FDW-7441` feature, with `generator.addNonParallelizableMarkerForTags` in `reqnroll.json`. fdw-descriptions:FDW-7981 owns that shared change and makes it for every description feature. Until it is on internal, a run selects one feature at a time.

Every request these scenarios send, checked against the endpoint's route, verb, permission and refusals on FDW internal (2026-11-29, after FDW-8007's
audit found the data store read wrong; only a run shows what the code does not):

| Request | Sent as | Permission | What the host checks |
|---|---|---|---|
| Read the scenario data store, a store's id or a path's id | `POST /datastores/get` `{name}` (read by body, FDW-978) | `datastores:read`; `connectionName` only with `connections:read` | 404 for an unknown store |
| Make a data store | `POST /datastores` (name, description, connectionName, storeType, isActive, paths with name, physicalPath, description, containers) | `datastores:write` | a known connection; frameworkDataType and datumTypeId known; a key's typeId a key type; a container has no description member |
| Describe a data store | `PATCH /datastores/{name}` `{description}` | `datastores:write` | paths left out stay as they are |
| Remove a data store | `DELETE /datastores/{name}` | `datastores:delete` | |
| The tag owners | `GET /tags/owners` | `tags:read` | answers `items` of kind, id, name; the host must offer one |
| Make, link and remove a tag | `POST /tags` (name, ownerKind, ownerId); `POST /tags/{name}/things/DataStore/{id}`; `DELETE /tags/{name}` | `tags:write`; `tags:write`; `tags:delete` | DataStore is a taggable kind; a link already there is refused |
| Make a data view | `POST /data-views` (name, displayName, description, subjectDataSetId, parentName) | `data-views:write` | a name of 2 to 63 letters, digits and dashes that no data set has; the subject data set exists, or the parent view does and the subject is empty or its data set |
| Describe and remove a data view | `PATCH /data-views/{name}` `{description}`; `DELETE /data-views/{name}` | `data-views:write`; `data-views:delete` | |
| A data set's id; remove it | `GET /datasets/{name}`; `DELETE /datasets/{name}` | `datasets:read`; `datasets:delete` | the data set and its sample are made by FDW-8143's steps (`DescriptionSearchCalls`) |
| The searched lists | `GET /datastores`, `GET /data-views`, `GET /datastore-containers`, `GET /datastores/{name}/containers`, `GET /datastores/{name}/paths/{pathId}/containers` | `datastores:read`; `data-views:read`; `datastore-containers:read`; `datastores:read`; `datastores:read` | `?match=` and `?id=` a list cannot read are refused |
| The search reach | FDW-8143's settings steps | the settings person | |

## Ranked field search by description (FDW-8149: `Features/FieldDescriptionSearch.feature`)

The catalog search finds data set fields and container fields by their descriptions in the query that ranks and counts them. The search finds by description in its own queries; the text of the fields it returns is one further read of that window. The behavior does not change
in this story, so these scenarios pass before and after it; the single query is proven by `RankedRowSearchTests` and `FieldDescriptionSearchSqliteTests` in
`Fdw.Services.Data.Tests`. The scenarios make their data sets (the FDW-8143 calls, on the kinds fixture) and data stores (the FDW-8144 calls, over the
connection of `FDW_SCENARIO_DATASTORE`) and delete them. They need what the FDW-8143 and FDW-8144 sections above need, and no other variable. The search
reach setting is not touched: it does not limit the catalog search. **Their author has not run them.**

Every request, checked against the endpoint's route, verb, permission and refusals on FDW internal (2026-11-30):

| Request | Sent as | Permission | What the host checks |
|---|---|---|---|
| Make a data set with a described field | `POST /datasets` (FDW-8143's `DescriptionSearchCalls.Create`) | `datasets:write` | as the FDW-8143 section states |
| Make a data store with a described or named field | `POST /datastores` (FDW-8144's `ListSearchCalls.CreateStore`, `Container` or `NamedField`) | `datastores:write` | the FDW-8144 table above; a field name of letters and digits |
| Search the fields | `GET /catalog/search?q=...&entityTypes=DataSetField` or `ContainerField`, `&take=` 50 or 1 | `datastores:read` (`SearchCatalogEndpointBase.ReadPolicy`) | a known kind (`CatalogKindSet`), `take` within `MaxPaginationSize` (1000 on dev), `skip + take` within the gateway's `KeyChunkSize` (1000); answers `items` (`name`, `description`) and `total` |
| The same as another tenant | the same route | `datastores:read` on the other-tenant person | rows of the first tenant are kept out by row-level security, the description rows included |
| Remove what was made | `DELETE /datastores/{name}`, `DELETE /datasets/{name}` | `datastores:delete`, `datasets:delete` | |

## Connection, evaluation, transformation and workspace list search (FDW-8146: `Features/ConfigurationListDescriptionSearch.feature`)

Those four lists find a thing by its name and by its own description. The scenarios create their own things (names beginning `ScenarioList`) and delete them. They need a host that carries FDW-8146 and states `DescriptionLanguage`, and, beside `FDW_SCENARIO_HOST` and `FDW_SCENARIO_TOKEN_SETTINGS`:

| Variable | Meaning |
|---|---|
| FDW_SCENARIO_TOKEN_PROMOTION | A person who holds `workspaces:read`, `:write` and `:delete`, `datastores:read`, `:write` and `:delete`, `connections:read`, `datasets:read`, `:write` and `:delete`, `data-views:read`, `:write` and `:delete`, and `calculation-entities:read`, `:write` and `:delete` (the promotion scenarios, FDW-8982; the data view and the calculation of the owning-workspace scenarios, FDW-9475). |
| FDW_SCENARIO_TOKEN_CONFIGURATION | A person who holds `connections:read`, `:write` and `:delete`, `evaluations:read`, `:write` and `:delete`, `datasets:read`, `:write` and `:delete` (the transformation routes) and `workspaces:read`, `:write` and `:delete`. |
| FDW_SCENARIO_TOKEN_OTHER_TENANT | A person of another tenant who holds `connections:read`, `evaluations:read` and `datasets:read`. |
| FDW_SCENARIO_TOKEN_NONE | A person with no permission: the one who must not find a private workspace. |
| FDW_SCENARIO_CONNECTION_BODY | A file holding the JSON body of `POST /api/v1/connections` for a connection this host accepts from a person who is not a platform administrator (it names no secret manager or key: a `credentials` object lists each credential field with an empty value, and the scenario sends a value of its own for each), without `name` and `description` (the scenario adds the name, and the description as `configuration.description`: the create and update requests have no description of their own) (the type, where it points and its discovery option). It states no secret that should not be in a file. |
| FDW_SCENARIO_PART_LENGTH | The host's description part length (`DescriptionServiceTypes.PartLength`). |
| FDW_SCENARIO_BROKEN_CONNECTION, _EVALUATION, _TRANSFORMATION, _WORKSPACE | For the `broken-parts` scenarios: a thing of each kind with a description of one part, created through the API and then broken with `Fixture/setup-list-broken.sql` (restart the host; `teardown-list-broken.sql` restores it). |

The create bodies are written from the routes' code: an evaluation of type `ComponentIo` with one rule that stops a run, a `Field` transformation of type `Trim`, a private closed workspace. The scenarios change a server setting, so they run alone, in the same window as the other fixture runs. `people.sh` creates none of these people. Neither the scripts nor the scenarios have been run by their author.

`Features/ConfigurationListFieldSearch.feature` (FDW-8168) finds a workspace by its display name and purpose and a connection by its environment. It needs the same host, people and variables. It sends a workspace's `displayName` and `purpose` in its create body and a connection's `environment` inside the `configuration` of the body that `FDW_SCENARIO_CONNECTION_BODY` holds. Its author has not run it.

`Features/ListWithoutImplementation.feature` (FDW-8294, FDW-8332) checks that a workspace, connection or data set with no implementation row fails only the list page that would show it, and only to a person who may see it. Its `@broken-parts` scenario checks the same of a data set whose description is broken. It needs the same host and people (the configuration person also links the fixture tag) and, made before the run:

| Variable | Meaning |
|---|---|
| FDW_SCENARIO_DAMAGED_WORKSPACE, FDW_SCENARIO_DAMAGED_WORKSPACE_ID | For `@damaged-workspace`: the name and id of a private, closed workspace that the person of FDW_SCENARIO_TOKEN_NONE neither owns nor is a member of, whose name sorts after `ScenarioList` (start it with `zz`), made through the API and then damaged with `Fixture/setup-member-without-implementation.sql` (`-v DomainTable=workspace.Workspace ImplementationTable=workspace.WorkspaceConfiguration LinkColumn=WorkspaceRowId Thing=<name>`; it prints the id). |
| FDW_SCENARIO_TAG | For `@damaged-connection`: the fixture tag, which no connection carries except the damaged one. |
| FDW_SCENARIO_DAMAGED_CONNECTION_ID | For `@damaged-connection`: the id of the damaged connection (the script prints it). One scenario takes the fixture tag off it and puts it back. |
| FDW_SCENARIO_DAMAGED_DATASET_ID | For `@damaged-dataset` (FDW-8332): the id of a data set of kind Simple (one data store source, as the scenarios' own) whose name sorts after `ScenarioSearch` (start it with `zz`), made through the API by the writer's tenant and then damaged with `Fixture/setup-member-without-implementation.sql` (`-v DomainTable=data.DataSet ImplementationTable=data.SimpleDataSetConfiguration LinkColumn=DataSetRowId Thing=<name>`; it prints the id). Before the run no data set but the scenarios' carries the fixture tag `FDW_SCENARIO_TAG`; the tagged scenario links it to the damaged data set and its own two, and the hook unlinks them. |
| FDW_SCENARIO_BROKEN_DATASET | Also read by the data set `@broken-parts` scenario of this feature: its name must sort after `ScenarioSearch` (start it with `zz`) so it is on the last page of a list of three. |

For `@damaged-connection` make a connection whose name sorts after `ScenarioList` (start it with `zz`), link the fixture tag to it, then damage it with the same script (`-v DomainTable=conn.Connection ImplementationTable=<its type's table, such as conn.MsSqlConnectionConfiguration or conn.HttpConnectionConfiguration> LinkColumn=ConnectionRowId Thing=<name>`). `LinkColumn` is the column of the implementation table that holds the domain row's RowId (FDW-8483: the connection and data set tables carry no `Id`, so the script no longer selects by it); a kind's table declares it in its foreign key to the domain table. Restart the host after the scripts and after `teardown-member-without-implementation.sql`, which takes the same variables. Neither the scripts nor the scenarios have been run by their author.

## The special windows in the job (FDW-10797)

The job `fdw-route-scenarios` runs the scenarios that read a damaged record, a missing setting or a table that cannot be read. Its input `category` is then a list of their categories only, joined by `|`. This one runs all nine:

`Category=two-parts-fixture|Category=damaged-workspace|Category=damaged-connection|Category=damaged-dataset|Category=broken-container|Category=options-table-not-named|Category=broken-parts|Category=unavailable-store|Category=no-language`

Each category runs in a window of its own, in the order of `jobs/route-scenarios/special-windows.txt`. `jobs/route-scenarios/special-windows.sh` makes the things of the window through the API, damages them with the scripts in `Fixture`, restarts the hosts, runs the category, puts everything back and restarts the hosts. A new special category gets a line in the first file and a function in the second.

The job leaves out every scenario tagged `@known-limit-<item>`. A window whose scenarios are all known limits is not run, and the result says so.

## Lists that read every row (FDW-8147: `Features/EveryRowListDescriptionSearch.feature`)

Filter the runs by tag, never by a list's name: `@broken-parts` is the ten broken-fixture scenarios (stop on `FDW_SCENARIO_EVERY_ROW_BROKEN_<LIST>_KEY`), `@no-language`
the ten with no description language (stop on `FDW_SCENARIO_HOST_WITHOUT_LANGUAGE`), `@categories` the two category scenarios, `@policies` the policy
scenario and `@secret-managers` the three secret manager scenarios (their names hold no list name, so a filter on a list's name leaves them out). The lists that answer a bare array (authentication flows, quality rules,
annotations) are read as the list itself.

`@unavailable-store` is one scenario (FDW-8484) and runs alone: restart the API host, start `Fixture/hold-organization-roles-lock.sql` in the background
(`-v Hold=00:03:00`, longer than the host's command timeout plus the scenario), then run the scenario with `FDW_SCENARIO_ORGANIZATION_ROLES_HELD` set to any
text, and let the script end: it rolls its transaction back and changes nothing. It also needs `FDW_SCENARIO_TOKEN_LISTS` and `FDW_SCENARIO_ORGANIZATION`.
Neither the script nor the scenario has been run by their author.

The schedule, tag, notification recipient list, server setting, theme, secret manager, authentication flow, organization role, evaluation and annotation
lists find a thing by its stored name and its own description, an evaluation also by a reference value's description and an annotation by a field's. The
scenarios make nothing and change no thing: each list's thing is one that exists on the host, described through its route where the route takes a
description and with `Fixture/setup-every-row-description.sql` where none does (a notification recipient list, a reference value, an annotation and its
fields). **Their author has not run the scenarios or the scripts: the first run is their test.** They need a host that carries FDW-8147 and states
`DescriptionLanguage`, `FDW_SCENARIO_TOKEN_SETTINGS` for the reach steps, `FDW_SCENARIO_HOST_WITHOUT_LANGUAGE` for the 61400 rows (see FDW-8145), and, for
each `<LIST>` of SCHEDULES, TAGS, NOTIFICATION_LISTS, SERVER_SETTINGS, THEMES, SECRET_MANAGERS, AUTHENTICATION_FLOWS, ORGANIZATION_ROLES, EVALUATIONS and
ANNOTATIONS, and of CATEGORIES and POLICIES for their own scenarios below:

| Variable | Meaning |
|---|---|
| FDW_SCENARIO_EVERY_ROW_<LIST>_NAME | The thing's stored name, which `?q=` is compared with (an organization role's stored name carries its organization). |
| FDW_SCENARIO_EVERY_ROW_<LIST>_KEY | The value the list shows the thing by: `name`, a server setting's `settingName`, an evaluation's `name`, an annotation's `dataSetName`. |
| FDW_SCENARIO_EVERY_ROW_<LIST>_WORD | A word of the thing's description that is in no name and in no other description on the host. |
| FDW_SCENARIO_EVERY_ROW_EVALUATIONS_CONTAINED_WORD, _ANNOTATIONS_CONTAINED_WORD | A word of a reference value's, or a field's, description, in nothing else. |
| FDW_SCENARIO_EVERY_ROW_BROKEN_<LIST>_NAME, _KEY | For the broken scenarios: another thing of the list, described in one part and then broken with `Fixture/setup-list-broken.sql`. |
| FDW_SCENARIO_ORGANIZATION | The slug of the organization whose roles are listed (on dev `default`); its id is found with `GET /api/v1/organizations` as the lists person, since a rebuild makes the id anew. The same organization owns the pipelines the FDW-8145 scenarios make. |
| FDW_SCENARIO_EVERY_ROW_CATEGORIES_PARENT_KEY | The name of the category directly above the categories fixture thing, which must not be found by its word. |
| FDW_SCENARIO_ANNOTATED_DATA_SET | The data set whose annotations are listed. |

`FDW_SCENARIO_TOKEN_LISTS` needs, beyond the nine lists of FDW-8145, `categories:read`, `evaluations:read` (the policies), `schedules:read`, `tags:read`, `notifications/lists:read`, `settings/server:read`,
`configurations:read`, `organizations:read`, `quality/rules:read`, `evaluations:read` and `datastores:read`; `FDW_SCENARIO_TOKEN_OTHER_TENANT_LISTS` needs the same reads in its own
tenant. `Fixture/people.sh` gives them (the table under "Test people and settings"). No organization membership is needed: a tenant role's permissions hold at
every organization of the tenant (`UserPermissions`), and on dev the lists person read the `default` organization's roles with `organizations:read` alone (200).
The secret manager list asks `system:admin`, the platform administrator's policy, which no permission grants, so it is read as `FDW_SCENARIO_TOKEN_SECRETS`, a person who holds the seeded Admin role in the global tenant.
Server settings, themes, secret managers and authentication flows are the platform's, which every tenant reads, so they have no row in the other-tenant
scenario. The category tree answers the categories found and every category above them, each saying whether it was `found`; its scenarios need
`categories:read` and the parent variable above. The policy list (FDW-9493, at `/policies`; the escalation policy
list and its route are gone) is read under `evaluations:read`, which also reads the policy descriptions, so it searches the name and the description. Its scenario
needs `evaluations:read` and a policy described with a word in nothing else: the seeded `DevFailureAlerts` and the word `on-call`.

Where each list finds and where it reads the text it shows: every list finds in the one query that reads its things; the text is read in that query, in one
further read of what the query found, or not at all.

| List | Finds | Its own text |
|---|---|---|
| Schedules | in the one query | not read: the list shows none (`ScheduleSummaryDto` has no description) |
| Tags | in the one query | in the same query |
| Notification recipient lists | in the one query (`NotificationLists`) | in one further read of what the query found |
| Server settings | in the one query | in one further read of what the query found: the provider's reads also serve the description language |
| Themes | in the one query | in one further read of what the query found (reference `ListThemesEndpoint`): the provider's reads also serve the tenant's theme |
| Secret managers | in the one query | not read: the list shows none |
| Authentication flows | in the one query | in one further read of what the query found: the provider's reads also serve every sign-in |
| Organization roles | in the one query | in the same query |
| Evaluations | in the one query | in the same query; the reference values' texts in one further read |
| Annotations | in the one query | not read: the list shows none (`DataSetAnnotationPayload` has no description) |
| Categories | in the one query, then the tree is read once | filled for what the search found and again with the tree, as before |
| Escalation policies | names only, in the one query | not read: the list shows none |

Every request these scenarios send, checked against the endpoint on the FDW-8147 branch (2026-11-30). They are all reads; the only refusals are the list
search's own (`ListSearch.Parse`: a `?match=` that is not contains, startsWith or exact, an `?id=` that is not a GUID), and the scenarios send none.

| Request | Route and verb as the endpoint declares them | Permission | What it needs |
|---|---|---|---|
| Schedules | `GET /schedules` (`ListSchedulesEndpointBase`, `CrudListEndpointBase` with its request) | `schedules:read` | answers `items`; the list's own filters are left out |
| Tags | `GET /tags` (`ListTagsEndpointBase`) | `tags:read` | answers `items` |
| Notification recipient lists | `GET /notifications/lists` (`ListNotificationListsEndpointBase`) | `notifications/lists:read` | answers `items` |
| Server settings | `GET /settings/server` (`ListServerSettingsEndpointBase`) | `settings/server:read` | answers `items` of `settingName` |
| Themes | `GET /themes` (reference `ListThemesEndpoint`, policy stated there) | `configurations:read` | answers `items`; needs the reference half |
| Secret managers | `GET /secret-managers` (`ListSecretManagersEndpointBase`) | `system:admin` | answers `items`; needs the reference half |
| Authentication flows | `GET /auth/flows` (`ListAuthenticationFlowsEndpointBase`) | `settings/server:read` | answers an array; needs the reference half |
| Organization roles | `GET /organizations/{OrganizationId}/roles` (`ListOrganizationRolesEndpointBase`; the reference endpoint states the policy) | `organizations:read`, then the read right at the organization (`IOrganizationScope`) | answers `roles`; takes no `?id=` (a role answers no id) |
| Evaluations | `GET /evaluations` (`ListEvaluationsEndpointBase`) | `evaluations:read` | answers a page of evaluations by `name` |
| Annotations | `GET /catalog/datasets/{DataSetName}/annotations` (`ListDataSetAnnotationsEndpointBase`) | `datastores:read` | the data set exists; answers an array by `dataSetName` |
| Categories | `GET /categories` (`GetCategoryTreeEndpointBase`) | `categories:read` | answers `categories`, a tree with `children`; with `?q=` or `?id=` the found categories and those above them, each with `found` |
| Policies | `GET /policies` (`ListPoliciesEndpointBase`, FDW-9493) | `evaluations:read` | answers a page of `items` by `name`; `?q=` searches the name and the description |
| The scenario organization | `GET /api/v1/organizations?skip=&take=100` | `organizations:read` (the lists person, from `people.sh` at c483bd7daa) | answers `items` with `slug` and `id`; read once per run |
| The search reach | FDW-8143's settings steps | the settings person | |

### Fixtures for the 13 scenarios of FDW-8145 that need them (dev runbook)

**Not run: read from the scripts, the scenario code and devConfigurationDb on 2026-11-30.** The other 74 scenarios of `DomainListDescriptionSearch.feature` passed on dev (scen-desc-8145-dev2). These 13 run LAST, after the other proofs, one group at a time, each with a restart of the hosts before it and after its teardown, because description reads are cached and the scripts write the descriptions table directly: **restart the API and ETL hosts** (all three dev hosts when in doubt).

Who makes the things: the lists person (`pipelines:write scripts:write webhooks:write calculation-entities:write notifications:write notifications/rules:write settings/role:write identities:write`, from `people.sh`). Names: start each with `FixtureTwo` or `FixtureBroken` so nothing else matches. A fixture thing's description is ONE part when made; the scripts then split or break it.

**Group 1: `@two-parts-fixture` (3 scenarios: roles, notification rules, permissions).** Make, as the lists person, with the routes and bodies the scenario's own `Make` uses (`Steps/DomainListCalls.cs`, `Steps/DomainListBodies.cs`):
- roles: `POST /api/v1/roles` `{"name":"FixtureTwoRole","displayName":null,"description":"Zkfirst01234SECONDpartStarts Qmlast56789","isTenantScoped":true}`;
- notification rules: `POST /api/v1/notifications/rules` `{"name":"FixtureTwoRule","description":"Nrfirst01234SECONDpartStarts Nrlast56789","isEnabled":false,"notificationServiceType":"Console","notificationServiceName":"<FDW_SCENARIO_NOTIFICATION>","severity":"Info"}`;
- permissions: no create route: use a seeded described permission other than FDW_SCENARIO_PERMISSION (`SELECT ThingName, [Text] FROM catalog.Description WHERE DescriptionType = 'Permission' AND IsCurrent = 1 AND IsDeleted = 0 AND Ordinal = 1`); its text is longer than ten characters and its first ten and last ten characters occur nowhere else in it; First is its first 12 characters and the second part the rest, read from that SELECT.
Then, against devConfigurationDb: `sqlcmd -S <server> -d devConfigurationDb -b -I -v DescriptionType=Role Thing=FixtureTwoRole First="Zkfirst01234" -i Fixture/setup-list-two-parts.sql`, the same with `DescriptionType=NotificationRule Thing=FixtureTwoRule First="Nrfirst01234"`, and `DescriptionType=Permission Thing=<the permission> First="<its first 12 characters>"`. Restart the hosts. Set `FDW_SCENARIO_TWO_PARTS_ROLES=FixtureTwoRole`, `FDW_SCENARIO_TWO_PARTS_FIRST_ROLES=Zkfirst01234`, `FDW_SCENARIO_TWO_PARTS_SECOND_ROLES="SECONDpartStarts Qmlast56789"`; the same three for `NOTIFICATION_RULES` (`FixtureTwoRule`, `Nrfirst01234`, `"SECONDpartStarts Nrlast56789"`) and `PERMISSIONS`. Run `--filter Category=two-parts-fixture` alone. Teardown: `Fixture/teardown-list-two-parts.sql` with the same `DescriptionType` and `Thing` for each, restart, delete the made things through their routes.

**Group 2: `@broken-parts` (9 scenarios: scripts, webhooks, calculations, notifications, notification rules, roles, permissions, pipelines, identities).** Make one thing per list as the lists person (the identity as the secrets person, a platform administrator, who alone gives an identity its secret reference and who lists the identities), with a ONE-part description, using the same `Make` bodies: `POST /api/v1/pipelines/graph` (needs the organization's id: `GET /api/v1/organizations`, the one whose slug is `FDW_SCENARIO_ORGANIZATION`, and `FDW_SCENARIO_DATASTORE`), `POST /api/v1/scripts`, `POST /api/v1/webhooks` (needs a pipeline name and `FDW_SCENARIO_RUN_ROLE`), `POST /api/v1/calculation-entities`, `POST /api/v1/notifications`, `POST /api/v1/notifications/rules`, `POST /api/v1/roles`, `POST /api/v1/identities/client-credentials` (needs `FDW_SCENARIO_SECRET_MANAGER`); permissions: a seeded described permission that is neither FDW_SCENARIO_PERMISSION nor the one of group 1. Break each: `sqlcmd ... -v DescriptionType=<Pipeline|SqlScript|WebhookTrigger|Calculation|Notification|NotificationRule|Role|Permission|Identity> Thing=<its name> -i Fixture/setup-list-broken.sql`; restart the hosts; set `FDW_SCENARIO_BROKEN_<LIST>` (PIPELINES, SCRIPTS, WEBHOOKS, CALCULATIONS, NOTIFICATIONS, NOTIFICATION_RULES, ROLES, PERMISSIONS, IDENTITIES) to each name. Run `--filter Category=broken-parts` alone. While a thing is broken, a list that SHOWS descriptions fails when its page holds it (Descriptions-91400): the other proofs must not run in that window. Teardown: `Fixture/teardown-list-broken.sql` with the same variables, restart, delete the things.

**Group 3: `@no-language` (1 scenario, identities).** Where a host's description language is stated: the server setting `DescriptionLanguage`, row `settings.ServerSetting` with its value in `settings.ServerSettingConfiguration` (on dev: `en-US`, active, stated in the default tenant, so every tenant reads it); read by `DescriptionService.Language()`, which refuses a search with `DescriptionLanguageNotStated` (Descriptions-61400) when the effective settings hold no active value. It is not in a file or appsettings. The scenario needs a host that states none; on dev that is the SAME host with the row switched off, for the one run. The setting is required, so no route switches it off (SETTINGS-22963, FDW-10803): run `sqlcmd -S <server> -d devConfigurationDb -b -I -i Fixture/setup-no-language.sql`, restart the hosts, set `FDW_SCENARIO_HOST_WITHOUT_LANGUAGE` to the same address as `FDW_SCENARIO_HOST`, run `--filter Category=no-language` alone (this scenario and the outline of ten lists), then run `Fixture/teardown-no-language.sql` and restart. The hosts start without a description language, and a change of another setting is taken. While the row is off, NO description can be written and every description search of every list fails with 61400: nothing else runs in that window.

**Not checked:** every script and sqlcmd line above has never run; the part names `Zk...`/`Nr...` are mine and assume the roles and rule routes accept a description of that length and that no other description holds those characters; for the permissions the First and Second values must be read from the SELECT, not guessed.

### Dev setup for the lists that read every row (FDW-8147)

**Not run: everything below was read from source and from devConfigurationDb on 2026-11-30; the first run is its test.** Run `Features/EveryRowListDescriptionSearch.feature` alone: it changes `DescriptionSearchReach`. The databases were rebuilt at 00:17 on 2026-11-30, and the values below were read again after it. A subset of lists runs by the example value in the generated test's name.

| List | The thing | How it exists on dev | What a run proves |
|---|---|---|---|
| Authentication flows | `TenantSwitch` (broken: `PasswordReference`) | seeded and described | the read of a stored, described row |
| Server settings | `DescriptionLanguage` (broken: `TagOwnerReadSize`) | seeded and described | the same |
| Themes | `Default`; the broken scenario needs a second theme | `Default` is seeded; the second is made through `POST /themes` (`configurations:write`): `{"name":"scenariosecond","displayName":"Scenario second","description":"<one-part text>"}`; a value left out takes the default theme's | the same; the second theme proves a write too |
| Secret managers | `MsSqlSecrets` (no broken one, see below) | seeded and described | found by its name and by its description, read by the platform administrator in the platform's scope; a tenant administrator is refused; the platform administrator's change of its command timeout lands under the same id |
| Categories | `nfl` under `football` | seeded and described | the same |
| Escalation policies | `DevFailureAlerts` | seeded and described | the same (names only) |

**Secret managers: the seeded fixture and a made one (FDW-8147, FDW-8410, FDW-9246).** The managers the platform seeds (`MsSqlSecrets`, `EnvSecrets`, `SqliteSecrets`) and their descriptions are rows of the system tenant, which row security (`security.fn_TenantFilter`, on the manager tables `security.SecretManagerPolicy` since FDW-9246) shows to the system context only. The secret manager list, get-by-name, update and delete routes read and write in the platform's scope when the caller is a platform administrator (Release-Supervisor's ruling on FDW-9246; `PlatformAdministratorScope`, the same test the reservation of a secret reference makes), so the fixture thing, the seeded `MsSqlSecrets` (`FDW_SCENARIO_EVERY_ROW_SECRET_MANAGERS_NAME`, `_KEY`, `_WORD`), is found by its name and by a word of its description. A tenant administrator (`FDW_SCENARIO_TOKEN_TENANT_ADMIN`) is refused the list and the manager (403, the routes' `system:admin` policy). The change scenario raises the seeded manager's stored `CommandTimeoutSeconds` by one second (600 when it states none), a setting read at use, so each run writes a new version and none shortens a timeout; the fixture must be an MsSql manager. The made one: the scenarios make a HashiCorpVault manager as `FDW_SCENARIO_TOKEN_SECRETS` through `POST /secret-managers`, with `Description` inside `configuration` and every member of the configuration stated (`DomainListBodies.SecretManager`: a placeholder address under `.invalid` that nothing calls, the Jwt auth method, which stores no secret of its own), under a name of its own and with a word of its own in the description; it takes the maker's tenant, so the list finds it by that word at the reach Everything and by nothing of it at the reach Names. HashiCorpVault is the one kind whose body takes a description. The delete after each scenario is a soft delete: the manager's row and its description rows stay on the host, marked deleted, and no route removes them, so each scenario makes a manager under a fresh name. The seeded `SqliteSecrets` is not used.

**One call outside the scenarios, for the limit of rows stamped with the system tenant (FDW-8147, FDW-8410).** As the platform administrator (`FDW_SCENARIO_TOKEN_SECRETS`), find the organization of the system tenant in `GET /api/v1/organizations` (on dev it is named `System`; its id is made anew by each rebuild), then `GET /api/v1/organizations/<its id>/roles?q=Reads`. Expected: 0 found, and no description on any role the list shows. The reason, which is a limit and not a failure: the descriptions of that organization's two roles are stamped with the system tenant, and the row policy of `catalog.Description` (`security.fn_TenantFilter`) shows a row of that tenant to no user session, so a search that reaches descriptions finds none of them although the roles are listed. The same call on another organization of the host (the roles share the texts "Defines the roles of the organization" and "Reads the organization") finds its roles. Record both answers.
| Tags | one tag | `POST /tags` (`tags:write`): `{"name":"<letters and digits>","ownerKind":"Organization","ownerId":"<the organization's id>","description":"<text with a word found nowhere else>"}`; `ownerKind` is Organization, Tenant or Workspace | a route-made row, description written by the route |
| Evaluations | one evaluation | `POST /evaluations` (`evaluations:write`): `{"name":"NflTeams:InReferenceSet","type":"QualityInReferenceSet","isEnabled":false,"firesOnEntry":false,"configuration":{"severity":"Info","fieldName":"Name","values":["<a value>"]},"rules":[],"description":"<text with a word found nowhere else>"}` (`name`, `severity`, `isEnabled` and `firesOnEntry` have no default; a body with a member its type does not take, or without one it requires, is refused, and the fixture's CHECK FAIL line prints the reason). A second evaluation of that name is refused, and `KEY` is the name | a route-made row, its description and its value written by the route |
| Evaluations, reference value | the text of the one value that evaluation allows | the value row is made by the create above (`values`; no route states a value's text); `setup-every-row-description.sql` with `DescriptionType=QualityInReferenceSetValue`, `ThingId=<the value's id, read from workflow.QualityInReferenceSetEvaluationValue by the evaluation's name>`, owner the evaluation | an inserted description, read through the contained-description search |
| Annotations | the annotation of one data set | `POST /catalog/datasets/{DataSetName}/annotations` (`datastores:write`): `{"dataSetName":"NflTeams"}` (only the data set name is required; owner, steward and classification are optional); then its description: `setup-every-row-description.sql` with `DescriptionType=DataSetAnnotation ThingId=<its id> ThingName=<the data set name>` (the annotation id: `SELECT Id FROM catalog.DataSetAnnotation WHERE Name = '<data set>' AND IsCurrent = 1`) | a route-made row with an inserted description |
| Annotations, field | one field entry of that annotation | `Fixture/setup-thing-annotation-field.sql`, then `setup-every-row-description.sql` | an inserted row |
| Notification lists | one list | `Fixture/setup-thing-notification-list.sql`, then `setup-every-row-description.sql` (`DescriptionType=NotificationList`): no route makes one | an inserted row |
| Schedules | one schedule | `Fixture/setup-thing-schedule.sql`, then `setup-every-row-description.sql` (`DescriptionType=Schedule`): the create route needs a pipeline, run roles and a time zone, and the request has no description | an inserted row; whether it reads back with no run-role row is not checked |
| Organization roles | one role | the six organizations' built-in roles share two texts, so `Fixture/setup-thing-role-text.sql` gives one of them a text with a word of its own; `FDW_SCENARIO_EVERY_ROW_ORGANIZATION_ROLES_NAME` is its stored name (`<organization id>:<role name>`), `_KEY` its role name | an existing role with an edited text, not a new role |

Values for the seeded things (checked after the rebuild; each word is in one current description of the table and in no server setting's name, and not checked against other domains' names):

```
FDW_SCENARIO_ORGANIZATION=default
FDW_SCENARIO_EVERY_ROW_AUTHENTICATION_FLOWS_NAME=TenantSwitch
FDW_SCENARIO_EVERY_ROW_AUTHENTICATION_FLOWS_KEY=TenantSwitch
FDW_SCENARIO_EVERY_ROW_AUTHENTICATION_FLOWS_WORD=Re-issues
FDW_SCENARIO_EVERY_ROW_BROKEN_AUTHENTICATION_FLOWS_NAME=PasswordReference
FDW_SCENARIO_EVERY_ROW_BROKEN_AUTHENTICATION_FLOWS_KEY=PasswordReference
FDW_SCENARIO_EVERY_ROW_SERVER_SETTINGS_NAME=DescriptionLanguage
FDW_SCENARIO_EVERY_ROW_SERVER_SETTINGS_KEY=DescriptionLanguage
FDW_SCENARIO_EVERY_ROW_SERVER_SETTINGS_WORD=copied into
FDW_SCENARIO_EVERY_ROW_BROKEN_SERVER_SETTINGS_NAME=TagOwnerReadSize
FDW_SCENARIO_EVERY_ROW_BROKEN_SERVER_SETTINGS_KEY=TagOwnerReadSize
FDW_SCENARIO_EVERY_ROW_THEMES_NAME=Default
FDW_SCENARIO_EVERY_ROW_THEMES_KEY=Default
FDW_SCENARIO_EVERY_ROW_THEMES_WORD=Built-in
FDW_SCENARIO_EVERY_ROW_SECRET_MANAGERS_NAME=MsSqlSecrets
FDW_SCENARIO_EVERY_ROW_SECRET_MANAGERS_KEY=MsSqlSecrets
FDW_SCENARIO_EVERY_ROW_SECRET_MANAGERS_WORD=non-bootstrap
FDW_SCENARIO_EVERY_ROW_CATEGORIES_NAME=nfl
FDW_SCENARIO_EVERY_ROW_CATEGORIES_KEY=nfl
FDW_SCENARIO_EVERY_ROW_CATEGORIES_WORD=National
FDW_SCENARIO_EVERY_ROW_CATEGORIES_PARENT_KEY=football
FDW_SCENARIO_EVERY_ROW_ESCALATION_POLICIES_NAME=DevFailureAlerts
FDW_SCENARIO_EVERY_ROW_ESCALATION_POLICIES_KEY=DevFailureAlerts
FDW_SCENARIO_EVERY_ROW_ESCALATION_POLICIES_WORD=on-call
FDW_SCENARIO_ANNOTATED_DATA_SET=NflTeams
```

The variables of the made things (`_TAGS_`, `_EVALUATIONS_` and `_EVALUATIONS_CONTAINED_WORD`, `_ANNOTATIONS_` and `_ANNOTATIONS_CONTAINED_WORD`, `_NOTIFICATION_LISTS_`, `_SCHEDULES_`, `_ORGANIZATION_ROLES_`, `_BROKEN_THEMES_`, and the broken ones of the lists that show a description) take the names, keys and words used above, in the order: make the thing, describe it, restart the host, set the variables, run. The `_KEY` of an evaluation is its name; of an annotation, the data set name; of a role, its role name; of a notification list, a schedule, a tag and a theme, the name. The two `Fixture/setup-list-broken.sql` runs for a thing described through a script use the `DescriptionType` of that thing.

**What an inserted row does not prove:** that a route writes it. The scenarios only read, so each still proves what the framework half changed: the one query that finds and the one read that shows. A row made through a route (tags, quality rules, annotations, the second theme) proves the same read, and that the create route and the search agree on the stored name and description.

## Domain query filter on a description (FDW-8148: `Features/DomainQueryDescriptionFilter.feature`)

`POST /{resource}/query` filters on a description with `Contains`, `StartsWith` or `Equal`, in the one query that reads the page. The scenarios query the roles, make their roles through the create route and delete them. They need a host that carries FDW-8148 and its reference half (the roles route declares its description with `QueryableField.Description`), states `DescriptionLanguage`, and the people `lists` and `other-tenant-lists` of `Fixture/people.sh` (`FDW_SCENARIO_TOKEN_LISTS`, `FDW_SCENARIO_TOKEN_OTHER_TENANT_LISTS`). No fixture script and no other variable. The search reach setting does not apply to a filter, so the scenarios leave it alone.

Every request the scenarios send, checked against the route before the first run:

| Request | Route (where declared) | Permission | Validator and body |
|---|---|---|---|
| Create a role | `POST /api/v1/roles` (`CreateRoleEndpointBase`) | `settings/role:write` (lists) | `CreateRoleRequestValidator`: `name`, `isTenantScoped` stated (`DomainListBodies.Role` sends both) |
| Delete a role | `DELETE /api/v1/roles/{name}` (`DeleteRoleEndpointBase`) | `settings/role:delete` (lists) | none |
| Query the roles | `POST /api/v1/roles/query` (`QueryDomainEndpointBase`, `ResourceName` `roles`) | `settings/role:read` (`QueryRolesEndpointBase.ReadPolicy`; lists and other-tenant-lists hold it) | no validator; body `filter` (field, operator, value, or logic and nodes), `sort` (field, direction), `includeTotal` |

## Abstract data stores (FDW-8723: `Features/AbstractDataStores.feature`)

Each scenario makes its own abstract data store (`AbstractPlan<id>`, one path `Planned` with one container) as the `write` person and removes it afterwards, connected or not. The scenario connection is the connection of `FDW_SCENARIO_DATASTORE`, read from that store's answer, so the `write` person needs `connections:read` (it holds it). The connect scenarios need that connection's store type to hold a Table container and not a File container (a SQL Server connection does), and nothing else from the host: no fixture rows, no setting.

## The fixture (`Fixture/`)

The scenarios need containers and an options table on the host's data store. `Fixture/` creates them. All four scripts are idempotent, take their names as
`sqlcmd -v` variables with no default, and were **written but not run** by their author; the field declarations copy the values the databases-seed set uses
for every field (DatumTypeId, ClassificationId, FrameworkDataType from the data type), and the declaration inserts follow the route owner's proof scripts. The first
run on a scratch ConfigurationDb is the test of them.

| Script | Where it runs | What it does |
|---|---|---|
| `setup-data.sql` | the DATA database the data store points at | creates the schema (if missing) and the tables `Teams` (Division, Conference), `Players` (Name), `ScenarioValues` (Division: East x3, West x2, North x4, South x1, Eastern Shore x5) and `ScenarioDataOption` (the options table: Id with no default, then the seven option row columns); grants a principal rights on them |
| `setup-configuration.sql` | ConfigurationDb | declares those four tables as containers of an existing data store and path with their fields and a Surrogate key on Id each (without a key every paged read refuses the container: databases-seed seed 38; the script stops if one has none) (Id of the options table is not system-provided) and adds the three DataOptions server settings that name `ScenarioDataOption` |
| `teardown-data.sql`, `teardown-configuration.sql` | the same two | remove them; the schema and the three settings are left (see the comments) |

```
sqlcmd -S <server> -d <data database>  -b -I -v Schema=<schema> DatabaseUser=<principal> -i Fixture/setup-data.sql
sqlcmd -S <server> -d <ConfigurationDb> -b -I -v DataStore=<data store> Path=<path>       -i Fixture/setup-configuration.sql
```

It assumes: the data store and a path named like the schema already exist; the host's connection signs in as the principal given; the host reads
settings after a restart if it caches them. Then set `FDW_SCENARIO_DATASTORE`, `FDW_SCENARIO_PATH` and `FDW_SCENARIO_VALUES_CONTAINER=ScenarioValues`.

**The dev window (Release-Supervisor, 2026-11-18).** The scenarios run on dev only, after the 1.6.0 dev deploy has passed and dev answers, in a window build-agent announces and never during a database reset. Every SQL script refuses any database but `devDataDb` or `devConfigurationDb` (it THROWs and `sqlcmd -b` stops). The setup scripts print the three DataOptions settings as they were (`OLD <name>=<value>`, `(none)` if absent) and change them to the fixture's; keep those lines, the teardown takes them as `-v OldDataStore=.. OldPath=.. OldContainer=..` and puts the settings back (or deletes the rows the setup added). **Restart the host after the setup and after the teardown**: settings and container declarations are cached. Only build-agent runs the setup, on a deploy-kind queue entry naming the repo and the window.

**What the fixtures do not create:** the administrators' tokens for `people.sh` (the host owner supplies them) and the other variables of a run. A token is never written into the repo, a message, an item or a commit. Nor can they create the second host the DATA-121670 scenario needs: that scenario is alone in `Features/DataOptionsTableNotNamed.feature`, tagged `options-table-not-named`, with no Background (a Background that lists or clears rows would itself be refused when the table is not named). Decision (Release-Supervisor, 2026-11-18): the project is NOT run twice. With a host named and no second host that scenario FAILS naming the missing variable `FDW_SCENARIO_HOST_WITHOUT_OPTIONS_TABLE` (it does not skip: a host was named, so a missing variable is a fault), and the report shows that reason. FDW-6792 asks for the second host; when it exists, set that variable to its address. The tag `options-table-not-named` also lets a run exclude or select the scenario; that Reqnroll turns the tag into a trait `dotnet test --filter` can select is not verified.

## Same-named containers in two paths are joined and stacked by path (FDW-8945: `Features/SameNamedContainerReads.feature`)

A Compound data set states the path of each source, and its join and its union read the container of that path; before FDW-8945 a join target and a union branch stated a name only, so a name two paths of one store hold was refused (`MSSQL-21030`, `CMDDATA-22035`). **Their author has not run them: the first run is their test.**

They need a host that carries the change, `FDW_SCENARIO_HOST`, `FDW_SCENARIO_TOKEN_WRITE` (the writer holds the data set permissions, `connections:read` and `datastores:delete`: `Fixture/people.sh`), `FDW_SCENARIO_DATASTORE` and `FDW_SCENARIO_PATH`, `FDW_SCENARIO_SAME_NAME_SCHEMA` (a second schema of the data database; the scenarios make a second path over it), and the fixture: `Fixture/setup-same-name-data.sql` on the data database (`KindSameRef` in both schemas with different rows, `KindSamePrice` in the first). Each scenario makes a data store of its own over the scenario connection, with the two paths, and removes it; no configuration script is needed. They are removed by `Fixture/teardown-same-name-data.sql`.

## Converted data sets read the same rows (FDW-8516: `Features/ConvertedDataSetRows.feature`)

A data set converted to a Graph data set reads the same rows, field for field, as before; a conversion that cannot keep something is refused by name and changes nothing. Before the fix a converted data set answered no field whose name differed from the column that fed it and no right-side field of a join (`PATCH /datasets/{Name}/convert` answered 200). **Their author has not run them: the first run is their test.**

They need a host that carries the fix, `FDW_SCENARIO_HOST`, `FDW_SCENARIO_TOKEN_WRITE` (the writer holds the data set permissions, `connections:read` and `datastores:delete`: `Fixture/people.sh`), `FDW_SCENARIO_DATASTORE` and `FDW_SCENARIO_PATH`, and the fixture, in this order: `Fixture/setup-convert-data.sql` on the data database (tables `KindConvLeft` and `KindConvRight`, five rows each), then `Fixture/setup-convert-configuration.sql` on devConfigurationDb (their containers, four columns and a key each), then a restart of the host. They are removed by the two `teardown-convert-*` scripts. They do not need the kinds fixture.

The scenarios make their own data sets (a Simple one that renames its columns to LId, LK1, LK2 and LV, a Compound one and a Federated one joining the two tables on K1 and K2, a Federated Full join whose two sides map K1, a Graph data set made by hand) and delete them, with the second data store the Federated ones read the right table from (`DataSetKindHooks`). Rows are compared as sets of canonical lines.

- **Scenarios 1 and 2** read the rows before and after the conversion (Simple: five rows; Compound: the two joined rows) and say the two reads are equal and equal to the rows the fixture holds under the data set's field names.
- **The stored filters scenario** (FDW-8657) states the filters `LK2 NotEqual "a"` and `LK1 NotEqual 4` on the Simple data set (the create route's `filters`, each with `fieldName`, `operator`, `value`, `dataType`) and must see the same rows before and after, and only the left row 2: the store leaves out row 4, whose K2 is null.
- **Scenario 3** (Federated) reads no rows before: the row route refuses a page of a Federated data set (DATA-20004). It states the two joined rows after the conversion.
- **Scenario 4** must see 400, DATASETS-20040 listing "the field 'K1' is mapped by both sides" and the data set still Federated.
- **Scenario 5** must see the five rows of a Graph data set made by hand, whose field `LId` is fed by the output field `Id`, as `LId` and `LV`.

| Request | Route's own checks | Permission |
|---|---|---|
| `POST /datasets`, `DELETE /datasets/{name}`, `POST /datastores/get`, `POST /datastores`, `DELETE /datastores/{name}` | as the kinds feature's table above | as there |
| `POST /datasets/graph` | as the Graph data set scenarios' table (`Features/GraphDataSetRead.feature`, ETL scenarios): fields out each fed by the one component; a ContainerSource with `dataStore`, `path`, `container`, `batchSize` and no `stage` | `datasets:write` |
| `PATCH /datasets/{Name}/convert` | `batchSize` stated (a request without it is refused: `DataSetsResultCodes.ValueRequired`); the conversion's own refusals, DATASETS-20040 | `datasets:write` |
| `POST /data/{DataSetName}` with `skip` 0, `take` 50 | `DataSetReadGate`, `DataSetKeyOrder` (the data sets state `LId` as their key) | `datasets:read` |

## A thing made with an owning workspace (FDW-9475: `Features/OwningWorkspace.feature`)

A create request may state the workspace that owns the new thing (`owningWorkspace`). The scenarios make a workspace that holds development work and one that accepts promotions as the promotion person (the promotion scenarios' Background), then make a data store that states the first as its owning workspace, and check the two read routes: `GET /workspaces/{Name}/resources` lists the store as `Owns` and leaves it out when narrowed to `Uses`, and `GET /workspaces/resources/DataStore/{id}/owners` answers that workspace as the only owner, so the default placement did not run. The writer (`FDW_SCENARIO_TOKEN_WRITE`, no workspace permission and no membership) stating the same private workspace is refused (403 or 404) and no store of that name is made. A relationship filter the routes do not know (`Holds`) answers 400. A calculation (`POST /calculation-entities`, the reference host's create) and a data view (`POST /data-views` over a data set the person makes first) made with the same stated workspace are each answered by `GET /workspaces/resources/{Calculation|DataView}/{id}/owners` with that workspace as the only owner; the data view is saved through the data set provider, which owns it as a `DataView`. Both routes are list routes and answer a page (`PaginatedResponse`), so the steps read its `items`. The writer (`FDW_SCENARIO_TOKEN_WRITE`) holds no workspace permission, so it may change a workspace only by its standing in it: `workspaces:write` would let a person change every workspace, the source too (`WriteWorkspaceQuestion`). The promotion person makes a third workspace, `Discoverable` with the join policy `AutoApprove` and the auto-approve role `Contributor` (a role that writes); the writer asks to join it (`POST /workspaces/{Name}/membership-requests`), is admitted as a Contributor, and attaches the store to it as `Owns`. That would move the store out of the source, which the writer may not change (no member of it, private and closed), so it is refused 403 with `Workspaces-100010` and the source stays the only owner. Five data view creates that state the source and five deletes of data sets in the person's default workspace are sent at once; every one must answer (201, or 200/204) before the 30 second command timeout. In run scn4 a stated create and a delete waited on each other until both answered 503. `PromotionHooks` removes the views, the calculation, the data sets, the store and the three workspaces. The scenarios carry no window tag, so the ordinary data window selects them.

They need a host that carries FDW-9475, `FDW_SCENARIO_HOST`, `FDW_SCENARIO_TOKEN_PROMOTION`, `FDW_SCENARIO_TOKEN_WRITE` and `FDW_SCENARIO_TOKEN_CONFIGURATION` (people of the same tenant), `FDW_SCENARIO_DATASTORE` and `FDW_SCENARIO_PATH`. The promotion person needs the data view and calculation permissions above (`Fixture/people.sh`); a fixture made before FDW-9475 lacks them and the two scenarios answer 403.

## Workspace creates and deletes sent together (FDW-9475, scn5: `Features/WorkspaceDeletes.feature`)

A workspace create saves the workspace's permissions (`workspaces/{id}:view` and `:query`) and their descriptions; a workspace delete removes them. In run scn5 a delete that retired a permission's description before its rows and a create of another workspace that wrote its permission's rows before its description each held the table the other read next (`catalog.Description`, `authz.PermissionConfiguration`), and SQL Server ended the delete as a deadlock victim (1205, answered 90004: the workspace gone, its permissions left). The fix (framework 95ad0f5964) makes a delete retire a member's own rows first, then its links, then what other domains keep about it, the order a save writes in.

The promotion person (`FDW_SCENARIO_TOKEN_PROMOTION`) makes 5 Private, Closed workspaces, each with a description that carries a word of its own, and checks each is found by that word and lists its two permissions. It then sends 5 workspace creates and the 5 deletes at once, for 3 rounds; each round deletes the workspaces the round before made, after checking them the same way. Every create must answer 201 and every delete 200 or 204, each before the 30 second command timeout. Then, for every deleted workspace, these routes show that nothing live is left:

- `GET /workspaces/{Name}` answers 404.
- `GET /workspaces?q=<its word>&match=contains`, the description search, as the promotion person, does not list it.
- `GET /permissions?q=workspaces/<id>&match=contains`, as the lists person (`FDW_SCENARIO_TOKEN_LISTS`, which holds `settings/role:read`, the route's policy), lists neither permission. This search matches the stored name, so it does not depend on the description reach.

The word search does depend on it: the host's `DescriptionSearchReach` must reach a workspace's own description (`Own` or `Everything`; the dev default is `Everything`). Under `Names` the check before the delete fails and says so.

No route shows a description row: every description search lists members, and a retired member is never listed, even if its description row stayed live. So what the delete's unit retires is asserted at the unit level: `RoleDeleteTests.DeletingARoleRemovesItsAssignmentsAndGrantsAfterTheRoleInOneUnit` (Fdw.Services.Authorization.Tests) runs a delete through `DomainConfigurationProviderBase` and asserts that the role's rows go first, then its assignments and grants, then its descriptions (`DeleteAbout("Role", <its id>)`), all in the one unit that commits. A permission's `RemoveReferences` is that same `DeleteAbout` of its own type (`PermissionDescriptionsTests`). The step class removes, after the scenario, every workspace it made and did not delete.

## Things scoped to an app and to an organization (FDW-10001: `Features/AppAndOrganizationScopes.feature`)

For a data set, a connection and a pipeline the scenarios put it in an app and take it out, read the apps it is in, and read its list narrowed to an app (`?app=`), to an organization (`?organizationId=`) and to both. A connection is also given to an organization and back to its whole tenant. They need `FDW_SCENARIO_HOST`, `FDW_SCENARIO_TOKEN_WRITE` (data sets), `FDW_SCENARIO_TOKEN_CONFIGURATION` (connections), `FDW_SCENARIO_TOKEN_LISTS` (pipelines and the organization's id), `FDW_SCENARIO_TOKEN_READ` (the person refused), `FDW_SCENARIO_DATASTORE`, `FDW_SCENARIO_PATH`, `FDW_SCENARIO_CONNECTION_BODY`, `FDW_SCENARIO_ORGANIZATION` and `FDW_SCENARIO_SETTLE_SECONDS`, and the kinds fixture (`KindOrders`). The seeded app Data Portal (databases-seed seeds 82 and 83) must be on for the scenarios' tenant.

The API host puts a pipeline in an app and the ETL host answers the pipeline list, so a pipeline's list is asked a second time after `FDW_SCENARIO_SETTLE_SECONDS` when the first answer is not the expected one: the ETL host learns of the change by its cache-change poll. A data set's and a connection's list must be right at once.

| Request | Permission |
|---|---|
| `GET /{datasets,connections,pipelines}/{Name}/apps` | `<resource>:read` |
| `PATCH /{datasets,connections,pipelines}/{Name}/apps/{App}` with `enabled` | `<resource>:write` |
| `GET /{datasets,connections,pipelines}?app=&organizationId=&id=` | `<resource>:read` |
| `PATCH /connections/{Name}/organization` with `organizationId`, or `wholeTenant` true | `connections:write` |

## The documents of a default workspace (FDW-10692: `Features/WorkspaceContentRoutes.feature`)

The scenario lists the Document items of the default workspace of the organization `FDW_SCENARIO_ORGANIZATION`, as the promotion person. The lists person (`FDW_SCENARIO_TOKEN_LISTS`) reads the organization's `defaultWorkspaceId`. The organization must have a document records store: the seed `59-seed-document-records-grant.sql` gives AFC's default organization one. The scenario uploads no document, because the seeds give no organization a file store.

## Things in a workspace (FDW-10412: `Features/WorkspaceScope.feature`)

The scenarios read the lists of data sets, connections and pipelines narrowed to one workspace (`?workspace=`), alone and with an app, and attach a connection to a workspace and detach it. They need the variables and the fixture of the section above, without `FDW_SCENARIO_TOKEN_READ`. The configuration person makes the workspaces; the write person and the lists person join one as a Contributor. After each scenario a hook deletes its workspaces.

| Request | Permission |
|---|---|
| `GET /{datasets,connections,pipelines}?workspace=&app=&id=` | `<resource>:read`, and the caller may view the workspace |
| `POST /datasets`, `POST /pipelines/graph` with `owningWorkspace` | `<resource>:write`, and the caller may change the workspace |
| `POST /workspaces/{Name}/resources`, `DELETE /workspaces/{Name}/resources/{Id}` | the caller may change the workspace |

## Apps of a tenant and of an organization (FDW-10296: `Features/AppSwitches.feature`)

The scenarios switch the seeded Data Portal off and on for the tenant `FDW_SCENARIO_TENANT` and for the organization `FDW_SCENARIO_ORGANIZATION`, by slug and by name, as the seeded tenant administrator (`FDW_SCENARIO_TOKEN_TENANT_ADMIN`). The features of the scoped things and of the workspaces put things in the same app, so this feature has the tag `@nonparallelizable` and runs alone (FDW-10669). After each scenario a hook switches the app on again, for the tenant first: an organization takes an app back only while its tenant has it.

| Request | Permission |
|---|---|
| `GET /tenants/{TenantId}/apps` | `tenants:read` |
| `PATCH /tenants/{TenantId}/apps/{App}` with `enabled` | `tenants:write` |
| `GET /organizations/{OrganizationId}/apps` | `organizations:read` |
| `PATCH /organizations/{OrganizationId}/apps/{App}` with `enabled` | `organizations:write` |
| `GET /users/me/apps` | a signed-in person |

## A maintenance pipeline on a schedule (FDW-10373: `Features/MaintenanceOnASchedule.feature`)

Two scenarios let the scheduler host fire an Interval schedule of a Maintenance pipeline. The pipeline works on `PlatformConfiguration`, the data store the hosts declare for the platform's configuration database.

- **The global tenant**: the run ends Completed, was started by the schedule, and has its two steps, `purge` and `statistics`, in run history under the record `No stage` (a run holds a record for each stage, and the steps are below it). The five old rows are gone and the two new ones are left. The purge takes two rows a batch, so it runs three batches.
- **Another tenant**: the pipeline gets the store from a run parameter, so the save accepts it and the ETL host decides when the schedule fires. The fire ends Failed with the reason, starts no run, and no row is deleted.

They need `FDW_SCENARIO_HOST`, `FDW_SCENARIO_ORGANIZATION`, `FDW_SCENARIO_DATASTORE`, `FDW_SCENARIO_PATH`, `FDW_SCENARIO_TOKEN_READ`, `FDW_SCENARIO_TOKEN_MAINTENANCE`, `FDW_SCENARIO_TOKEN_MAINTENANCE_GLOBAL`, `FDW_SCENARIO_WAIT_SECONDS` (the longest wait for one answer; the scheduler looks for new schedules once a minute, so more than 60) and `FDW_SCENARIO_POLL_SECONDS`.

The scheduler and ETL hosts must run, and the scheduler must be able to sign in to the ETL host. In the `fdw-route-scenarios` job that sign-in goes to the job's own token server (`jobs/route-scenarios/dispatch-tokens.py`).

The fixture, in this order, then a restart of the hosts:

| Script | Where it runs | What it does |
|---|---|---|
| `setup-maintenance-tables.sql` | devConfigurationDb | creates `scenario.MaintenanceGlobal` and `scenario.MaintenanceTenant`, one for each scenario, and fills them. Run it again before each run of the feature: the first scenario deletes rows |
| `setup-maintenance-view.sql` | devDataDb, on the same server | creates the table `ScenarioMaintenanceRows` and a trigger on each of the two tables that keeps it equal to them, then checks that a delete in each shows there. No route reads a table of a store that a host declares, and a view over another database is refused (FDW-10829), so the scenarios count the rows in this table |
| `setup-maintenance-configuration.sql` | devConfigurationDb | declares that table as a container of the scenario data store |
| `teardown-maintenance-view.sql`, `teardown-maintenance-configuration.sql` | the same two | remove them, in this order |

A trigger runs in the transaction of the delete and with its login, the ETL host's own. That login must be able to write in devDataDb. If the trigger fails, the delete fails too, so no delete stays unseen.

After each scenario a hook deletes its schedule, then its pipeline.

| Request | Permission |
|---|---|
| `GET /organizations` | `organizations:read` |
| `POST /pipelines/graph` with `implementation` Maintenance | `pipelines:write`, `scripts:write` and the data store's own permissions |
| `POST /pipelines/get`, `DELETE /pipelines/{Name}` | `pipelines:read`, `pipelines:delete` |
| `POST /schedules`, `DELETE /schedules/{Name}` | `schedules:write` and every run role held, `schedules:delete` |
| `GET /etl/executions?itemType=ScheduleFire`, `GET /etl/executions/{Id}/children` | `pipelines:read` |
| `GET /datastores/{Name}/paths/{PathName}/containers/{ContainerName}/fields/{FieldName}/values` | `datastores:read` |
