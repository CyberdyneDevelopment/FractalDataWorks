# FDW-7988 dev proof: a pipeline that writes and reads a table it creates itself

For build-agent, after the framework half (FDW) and the reference half (reference-servicetypes) of FDW-7988 are both deployed to dev. Nothing
here is run by the session that wrote it. Calls go to the API host under `/api/v1`, as the scenarios of this folder do (see `README.md`), as the dev
administrator `admin` acting in the global tenant `fdw`. Every request this proof sends is audited in "Requests audited" below against the
1.7.0 dev database (devConfigurationDb, the live slot `a` of reference-api); read that table before the first run.

## What it proves

1. A pipeline whose first step creates two tables that are **not recorded** in its data store, whose middle stage reads one and writes the other
   with container components, and whose last step drops both, **starts and completes** when it is triggered.
2. It does so **twice in a row**, with a discovery of the store between the runs, and the store never records either table.
3. Each run looks the tables up itself (run 2 does not reuse run 1's).
4. With the setting `UnrecordedContainersInRuns` = `Refused`, the same trigger is **refused** naming the setting, and nothing is looked up.

## Set up (once)

- A data store over SQL Server on dev that the run role may read and write, here called `STORE`, with a recorded path whose name and path value
  are the schema `tmp` (`STORE` must hold the path record; create the schema `tmp` in the database if it is not there).
- `tmp` stated as a **working path** of `STORE` (the store update route's `workingPaths`). Without it the pipeline cannot be **saved**: its drop
  step names tables no step of the same script creates (FDW-7240). This is the save rule, not the run: it is unchanged by FDW-7988.
- The connection of `STORE` has schema discovery `MsSql` (not `None`).
- Check that nothing is recorded yet (configuration database of dev, devConfigurationDb):
  `SELECT COUNT(*) FROM data.DataContainer WHERE Name IN ('Fdw7988Landing','Fdw7988Copy') AND IsCurrent = 1` must be **0**.

## The pipeline `Fdw7988OwnTable` (POST `/pipelines/graph`)

Graph, `maxParallelRuns` 1, `overflowBehavior` `Refuse`, three stages:

| Component | Kind | Stage | Settings |
|---|---|---|---|
| `create` | Execute SQL step | 1 | data store `STORE`, script below (A) |
| `read` | Container source | 2 | data store `STORE`, path `tmp`, container `Fdw7988Landing`, batch size 100 |
| `write` | Container destination | 2 | data store `STORE`, path `tmp`, container `Fdw7988Copy`, load kind Insert; a row line `read` → `write` |
| `drop` | Execute SQL step | 3 | data store `STORE`, script below (B) |

(A) `CREATE TABLE tmp.Fdw7988Landing (Id INT NOT NULL PRIMARY KEY, Name NVARCHAR(50) NOT NULL); CREATE TABLE tmp.Fdw7988Copy (Id INT NOT NULL PRIMARY KEY, Name NVARCHAR(50) NOT NULL); INSERT INTO tmp.Fdw7988Landing (Id, Name) VALUES (1, N'one'), (2, N'two'), (3, N'three');`

(B) `DROP TABLE tmp.Fdw7988Copy; DROP TABLE tmp.Fdw7988Landing;`

Take the kind and setting names from `POST /pipelines/graph/describe` if they differ from the words above.

## Requests audited (devConfigurationDb, 2026-11-30)

The first three runs each stopped on one setup refusal (FDW-7988, runs proof-7988-run1, -run1b, -run1c): the trigger body lacked `triggerSource`,
then the run acted as `Admin` alone (scripts run only for the `DataEngineer` role), then as `DataEngineer` alone (it carries no data store
permission). Each rule below was read in the code and each grant in the dev database.

| Request or check | Rule (code) | What it needs | Given by |
|---|---|---|---|
| Trigger body | `UnifiedTriggerRequestValidator` (reference-servicetypes) | `triggerSource` is required and must be a `JobTriggerSourceTypes` name | `"triggerSource": "Manual"` |
| Run roles held by the caller | `RunRoleSelection.Refusal` (FDW) | every run role is one the caller holds in the tenant it acts in | `admin` holds `Admin`, `DataEngineer` (and `PasswordSignIn`) in `fdw` only (`authz.UserRole`); so the run acts from `fdw` |
| Step `create` and `drop` run SQL | `EtlGatewayService` `RoleRequired` (20983) | the role **name** `DataEngineer` among the run roles; no permission grants it | `DataEngineer` |
| `read` reads the store | `PipelineRunAuthority.ReachContainer` | `datastores:read` | `Admin` (also DataReader, DataWriter, Operator, User, Viewer) |
| `write` writes the store | `PipelineRunAuthority.ReachContainer` | `datastores:write` | `Admin` (also DataWriter, Operator) |
| The store's connection, read and written (FDW-8269) | `PipelineRunAuthority.ReachStoreConnection` | `connections:read` for a read, `connections:write` for a write | `Admin` (also DataWriter, Operator; read only: DataReader) |
| Create the setting's server record | `CreateServerSettingEndpointBase` (`POST /settings/server`), FDW-8232 | `settings/server:write`, acting in the global tenant; fields `settingName`, `settingValue`, `dataType` | `Admin` in `fdw` |
| Lock it and restore it | `SetPlatformInheritedSettingEndpointBase` (`PATCH /platform/settings/{name}`) | the server record must exist, else 404 `SETTINGS-32900` "The platform defines no setting" | after the `POST` above |

So the run roles are exactly `["Admin", "DataEngineer"]`, given by `admin` acting in `fdw`. `DataEngineer` alone carries no data store or
connection permission (only `scripts:*`); `Admin` alone fails the script steps. On dev no role the admin holds in a named tenant carries either,
so step 8 triggers from `fdw` too.

A 1.7.0 database holds **no** record of `UnrecordedContainersInRuns`, on purpose: with no record the declared value `Allowed` applies
(`UnrecordedContainerPolicy`), and nothing seeds it. The record is created only to change the value (step 8).

## Steps and what must be seen

1. `POST /etl/trigger/pipeline` `{ "pipelineName": "Fdw7988OwnTable", "triggerSource": "Manual", "runRoles": ["Admin", "DataEngineer"] }`
   → **200 or 202** with an `executionId` (before FDW-7988: refused, "container 'Fdw7988Copy' in path 'tmp' of data store 'STORE' is not visible
   to the caller").
2. Poll `GET /etl/executions/{executionId}` until it ends → **Completed**, **3 rows loaded**.
3. ETL host log for that run: two lines `UNRECORDED-11001` ("Run {executionId} looked up container ... held for this run only"), one for
   `Fdw7988Landing` and one for `Fdw7988Copy`, each with **this** run's id.
4. The SQL count of "Set up" → still **0**.
5. Discover `STORE` (`POST /datastores/-/discover` with the store's name and every discovery choice stated, refresh true) → succeeds; the SQL count
   → still **0** (the tables were dropped by step `drop`).
6. Trigger again (step 1) → **Completed**, **3 rows loaded**, and two new `UNRECORDED-11001` lines with the **second** run's id.
7. SQL count → still **0**.
8. All acting in the global tenant `fdw`:
   1. `GET /platform/settings` → `UnrecordedContainersInRuns` is not listed (no record), and
      `PATCH /platform/settings/UnrecordedContainersInRuns` `{ "value": "Refused", "locked": true }` → **404** `SETTINGS-32900`. Record that
      answer: it is what an administrator meets on a 1.7.0 host.
   2. `POST /settings/server` `{ "settingName": "UnrecordedContainersInRuns", "settingValue": "Refused", "dataType": "String",
      "description": "FDW-7988 dev proof" }` → **201**. (A 409 means the record exists already: go on.)
   3. `PATCH /platform/settings/UnrecordedContainersInRuns` `{ "value": "Refused", "locked": true }` → **200**, value `Refused`, locked.
   4. Trigger as in step 1 → **refused** at once (no run started): **400**, `upstreamCode` `ETL-20002`, and the detail states
      `UnrecordedContainersInRuns`: "container 'Fdw7988Landing' (or 'Fdw7988Copy') in path 'tmp' of data store 'Fdw7988Store' is not visible
      to the caller, and the setting 'UnrecordedContainersInRuns' keeps a run to recorded containers". A refusal without that setting in it (a
      role not held, a store not visible) is not this proof: stop and read it. The ETL log has an `UNRECORDED-11002` line (RefusedBySetting) and
      no `UNRECORDED-11001` line after the PATCH.
9. Put it back, acting in `fdw`: `PATCH /platform/settings/UnrecordedContainersInRuns` `{ "value": "Allowed", "locked": false }` → **200**.
   Trigger once more as in step 1 → **Completed**, 3 rows, two `UNRECORDED-11001` lines (the record now states `Allowed`, as the declared
   value did).

Record the execution ids, the log lines of steps 3, 6 and 9, the SQL counts, the 404 of step 8.1 and the refusal text of step 8.4 on FDW-7988.

If step 2 or 6 fails, read the run's failure and the ETL host's log first: `UNRECORDED-31003` is "the connection holds no such table" (the create
step did not run first, or the login cannot see the catalog row); `DATA-41011` is a connection whose discovery is `None`; `UNRECORDED-61004` a
connection kind that cannot look one table up; `UNRECORDEDUSE-72961` a setting that could not be read.
