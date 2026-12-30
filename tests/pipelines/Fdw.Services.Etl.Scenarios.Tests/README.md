# Fdw.Services.Etl.Scenarios.Tests

The end-to-end proof of FDW-7481 written as Gherkin scenarios (Reqnroll on xUnit v3): an evaluation with an escalation policy is set on a pipeline and on a
component through the API, judged when the pipeline runs, and acted on. The scenarios call a running host over HTTP; they name no FDW project and mock nothing.
**Their author has not run them: the first run is their test.**

A run writes a Cucumber Messages file to `report/cucumber_messages.ndjson` (reqnroll.json). TechCom reads that file. There is one scenario for each of the five
points of the item, tagged `@point-1` to `@point-5`.

## What a run needs (environment variables, none has a default; a missing one stops the scenario and states the variable)

With `FDW_SCENARIO_HOST` unset every scenario is skipped.

| Variable | Meaning |
|---|---|
| FDW_SCENARIO_HOST | Base address of the API host. It serves the evaluation and escalation routes and forwards the pipeline, run and execution routes to the ETL host; routes are called under `/api/v1`. |
| FDW_SCENARIO_TOKEN | Bearer token of one person (permissions below). Read at each call and written nowhere. |
| FDW_SCENARIO_ORGANIZATION | The **slug** of an active organization of the person's acting tenant at which the person may write pipelines (seeded dev: `default`, the organization the tenant seed makes). The scenario reads its id from `GET /organizations`, because a seeded organization's id is new after every rebuild. A new pipeline needs an organization: stated in `orgId`, or the one the person acts in; the dev test admin acts in none. |
| FDW_SCENARIO_DATASTORE | A data store over **SQL Server** that the run role may read. The pipelines are SQL sources; no table or fixture script is needed. |
| FDW_SCENARIO_RUN_ROLE | The names of the roles the person holds in the acting tenant, separated by commas, sent as the run's roles (`runRoles`, a list); together they must reach what the run reads. On dev the evaluation scenarios need `DataEngineer` (only it may run scripts) and the join scenarios need `Admin` (it holds `datasets:read` and `datastores:read`). |
| FDW_SCENARIO_NOTIFICATION | The name of a notification service the host holds, used by the policy's level. The dev seed has `DevConsole` (Console), which writes to the host log. |
| FDW_SCENARIO_WAIT_SECONDS | How long a scenario waits for a run to end, and for an alert or its level. Give at least three times the host's `EscalationAdvanceIntervalSeconds` (30 in the seed) and more than the 30 seconds of the stop scenario's second component. |
| FDW_SCENARIO_POLL_SECONDS | How long a scenario waits between two looks. |
| FDW_SCENARIO_SETTLE_SECONDS | How long a scenario waits for the hosts to catch up: the scenarios of points 2 and 3 wait it between making their escalation policy and starting their run, and the scenario with no evaluation waits it after its run before it looks for alerts (a run's history is judged after the run is recorded as ended). It must be longer than the ETL host's cache-change poll interval: the setting `CacheChangePollIntervalSeconds` that host reads from its effective settings, or, when none is stated, the 10 seconds `ConfigurationGatewayTypes.CacheChangePollInterval` declares (FDW-8238). |

## The policy routes (FDW-9493: `Features/PolicyRoutes.feature`)

The `/policies` routes on `FDW_SCENARIO_HOST`, as the person of `FDW_SCENARIO_TOKEN` (`evaluations:read`, `evaluations:write`): a policy is made, read back, listed,
changed (`PATCH /policies/{Id}`; a changed type is refused with `OPS-20030`), deleted (refused with `OPS-41010` while a rule refers to it; then `OPS-31010`), the
types are read, `?forEvaluationType=` keeps only the policies a rule of that evaluation type may fire, a rule whose policy cannot act on what its evaluation judges is
refused (`OPS-20023`), and a policy with no open hold releases none. Every policy is named `scn-<alias>-<id>` and the lists are narrowed to the scenario's own with
`?q=`; what a scenario made is removed at its end. Nothing is run, so no pipeline, data store or wait is needed. **Their author has not run them.**

## The evaluation routes (FDW-9546, FDW-9548: `Features/EvaluationRoutes.feature`)

The `/evaluations` routes on `FDW_SCENARIO_HOST`. The person of `FDW_SCENARIO_TOKEN` (`evaluations:read`, `evaluations:write`, and `pipelines:write` for the two scenarios that make a pipeline) does the following:
- makes a StopRun policy and a PipelineRun evaluation with the configuration `{"outcomes":[...]}`, reads it back whole, replaces it, and deletes it;
- is refused a configuration member the type does not take (`OPS-20020`), a replace that changes the type (`OPS-20030`), and an attachment of the PipelineRun evaluation at a component (`OPS-20021`);
- reads `GET /evaluations/subject-kinds`;
- turns an evaluation off with `PATCH /evaluations/{Id}/enabled`;
- reads `/subjects/Pipeline/{SubjectId}/evaluations` for an evaluation not yet judged, which has no last judgment.

Two scenarios call as a second person (FDW-9589 split them, so each refusal differs from the person of `FDW_SCENARIO_TOKEN` in one way only):

| Variable | What |
|---|---|
| FDW_SCENARIO_TOKEN_EVALUATIONS_READ | A person of the **same** tenant as `FDW_SCENARIO_TOKEN` who holds `evaluations:read` and not `evaluations:write` (`Fixture/people.sh` of the data scenarios, person `evaluations-read`). Never printed. |
| FDW_SCENARIO_TOKEN_OTHER_TENANT | A person of **another** tenant who holds `evaluations:read` and not `evaluations:write`. The data scenarios already use this person. Never printed. |

The person of the same tenant is refused `PATCH /evaluations/{Id}/enabled` with 403 and the code `RESTENDPOINTS-101000`, whose text states `evaluations:write`: only the grant differs, so the scenario fails if the grant check is missing. The person of another tenant reads the scenario's pipeline after point 2 of `EvaluationsOnAHost.feature` judged it `Fired`, and reads no last judgment: either it does not see the pipeline (404), or it sees it with none of this tenant's judgments. It holds `evaluations:read`, so a 403 fails the scenario.

`Features/EvaluationsOnAHost.feature` point 2 also reads the pipeline's evaluation "runs" after the run, and its last judgment must be Fired. It then reads the same pipeline as the person of `FDW_SCENARIO_TOKEN_OTHER_TENANT` (FDW-9589), so that scenario needs that variable too.

**Their author has not run them.**

## Abstract pipelines (FDW-8724: `Features/AbstractPipelines.feature`)

The intended-flow steps (add and remove a flow) call the **ETL host** itself, at `FDW_SCENARIO_ETL_HOST`: the API host has no proxy for those two routes. Every other step calls `FDW_SCENARIO_HOST`. The graph is replaced with `PATCH /pipelines/{name}/graph`.

Each scenario makes its own pipeline (`scn-abstract-<id>`) as the person above and removes it afterwards, abstract or real. They need `FDW_SCENARIO_HOST`, `FDW_SCENARIO_TOKEN`, `FDW_SCENARIO_ORGANIZATION` and `FDW_SCENARIO_DATASTORE` (the one component a real pipeline holds is a SQL source reading it); nothing is run, and the data store and data set the flows name need not exist. The start scenario calls `POST /etl/trigger/pipeline` and expects 400 with `PIPELINERUNS-20833`. **Their author has not run them.**

## A host that cannot sign in to its store (FDW-8826: `Features/UnreachableStore.feature`)

`GET /etl/pipelines/{name}/history` is called on an **ETL host in the standby role whose connection to its operational store (OpsDb) cannot sign in**, `FDW_SCENARIO_ETL_HOST_NO_SIGN_IN` (a live copy with that store does not start, FDW-8827; a standby copy does no start work), for a pipeline that host holds, `FDW_SCENARIO_PIPELINE` (the person of `FDW_SCENARIO_TOKEN` needs `pipelines:read`). The host's configuration store signs in, so the person is known and the pipeline is read; the proof rig's WindowsAuth connection against a SQL Server that takes no Kerberos is one such host. The scenario expects 502 with `MSSQL-71052`, no `MSSQL-22007`, and no connection string in the answer. Nothing is written. Two more scenarios (FDW-8827) ask `GET /health` of the live ETL host `FDW_SCENARIO_ETL_HOST` (200) and of a live-role ETL host the run started with its OpsDb unreachable, `FDW_SCENARIO_ETL_HOST_STORE_DOWN`, which must refuse the connection: nothing listens. **Their author has not run them.**

## A workflow started through its route (FDW-9167: `Features/WorkflowTrigger.feature`)

`POST /workflows/{Name}/execute` is called on the **ETL host**, `FDW_SCENARIO_ETL_HOST` (the API host forwards no such route), as the person of `FDW_SCENARIO_TOKEN`, who holds `pipelines:execute`. The route looks up no workflow by name: it records an execution item for the name it is given and answers 201 with its id and the code `OPS-11005` (`TriggerAccepted`) in `message`, so the scenario starts a workflow of a made-up name (`scn-workflow-<id>`) and reads the record back at `GET /etl/executions/{id}` on `FDW_SCENARIO_HOST`. The record stays: an execution is history. Needs `FDW_SCENARIO_HOST`, `FDW_SCENARIO_ETL_HOST`, `FDW_SCENARIO_TOKEN`, `FDW_SCENARIO_WAIT_SECONDS` and `FDW_SCENARIO_POLL_SECONDS`.

## What the person may do

`pipelines:write`, `pipelines:read`, `pipelines:execute`, `pipelines:delete`, `scripts:write` (a SQL source holds a script), `evaluations:write`,
`evaluations:read` (the /policies routes ask for `evaluations:read` and `evaluations:write` since FDW-9493; the escalation policy routes asked for `datasets:write`), `schedules:write`, `schedules:delete`, `organizations:read`, `escalation:read`, `escalation:acknowledge` (the clean-up resolves the alerts). The seeded role `Admin` holds all of them (databases-seed 07, 50 and 59).

## What this run sends and needs

Each request, in the order a scenario makes it, as read on fractaldataworks and reference-servicetypes `internal` on 2026-11-29. "Run" says what a dev run has shown.

| # | Request | Required members, and refusals read in the code | Permission | Must exist on dev | Run |
|---|---|---|---|---|---|
| 1 | `GET /organizations?skip&take` | none; a take over the host's limit is cut to it, not refused | `organizations:read` | the organization of `FDW_SCENARIO_ORGANIZATION`, active | not yet |
| 2 | `POST /pipelines/graph` | `name`, `isEnabled`, `linkCapacity`, `maxParallelRuns`, `overflowBehavior` (an OverflowBehaviors name), `implementation` (Graph), each component's `kind` and settings (SqlSource: `dataStore`, `script`, `maxRows`, `batchSize`); `orgId`, an active organization of the caller's tenant | `pipelines:write`; `scripts:write` for the script | the data store of `FDW_SCENARIO_DATASTORE` | passed |
| 3 | `POST /pipelines/get` | `name` | `pipelines:read` | | passed |
| 4 | `GET /pipelines/{name}/graph` | | `pipelines:read` | | passed |
| 5 | `POST /schedules` | `name`, `pipelineId`, `pipelineName`, `schedulerType` (Manual), `timeZoneId` (no default), `missedFireRule`, `isEnabled`, `runRoles` (roles the caller holds) | `schedules:write` | the role of `FDW_SCENARIO_RUN_ROLE` | passed |
| 6 | `POST /escalation/policies` | `name`, `isEnabled`, `maxEscalationLevel`, `cooldownMinutes`, `maxRetries`, `retryDelaySeconds`, a workflow or a schedule (FDW-8222); each level `name`, `delayMinutes`, `severity`, `notificationChannel` | `datasets:write` | the notification service of `FDW_SCENARIO_NOTIFICATION` | passed |
| 7 | `POST /evaluations` | `name`, `type` (an EvaluationTypes name), `isEnabled`, `firesOnEntry`; each rule's criteria `field` (one the type reports), `operator` (one the field's type takes), `value`, and `escalation` (a result policy); `escalationPolicy` for Alert; the PipelineRun type's `CountedOutcomes` | `evaluations:write` | | passed |
| 8 | `POST /evaluations/{name}/subjects/{kind}/{id}` | the subject kind of the evaluation's type; a component id is not checked to exist | `evaluations:write` | | passed |
| 9 | `GET /subjects/{kind}/{id}/evaluations` | | `evaluations:read` | | passed |
| 10 | `POST /etl/trigger/pipeline` | `pipelineName`, `triggerSource` (a registered source: Manual), `runRoles` (at least one, held by the caller in the acting tenant, reaching everything the pipeline reads) | `pipelines:execute` | | failed run 3 on `triggerSource`, now sent |
| 11 | `GET /etl/executions/{id}` | a 404 before the record exists is waited through | `pipelines:read` | | not yet |
| 12 | `GET /escalation/alerts?subjectKind&subjectName&take` | `state` and `open` not together (neither sent) | `escalation:read` | | not yet |
| 13 | `POST /escalation/alerts/{id}/resolve` | a signed-in person with a name; a resolved alert is refused (only open ones are sent) | `escalation:acknowledge` | | not yet |
| 14 | `DELETE /evaluations/{name}/subjects/{kind}/{id}` | | `evaluations:write` | | passed |
| 15 | `DELETE /evaluations/{name}` | | `evaluations:write` | | passed |
| 16 | `DELETE /escalation/policies/{id}` | before the schedule: the policy's schedule has a foreign key | `datasets:write` | | passed |
| 17 | `DELETE /schedules/{name}` | before the pipeline | `schedules:delete` | | passed |
| 18 | `DELETE /pipelines/{name}` | | `pipelines:delete` | | passed |

Not checked from the code, only a run shows them: that the run role reaches the data store (the trigger judges it against the role's grants on dev);
that the data store answers the scripts (`WAITFOR`, the failing `CAST`); that the live copy sends a level within the wait; that a stop rule ends the run
`Cancelled` with its reason in the run's message; and that a failed component's code reaches the alert's message as `resultCode = <code>`.

## What the hosts need

- The API host and the ETL host of one tier, running 1.7.0 with the framework change of FDW-8120 (a graph states its components' ids), on databases that hold the
  1.7.0 shape.
- The host settings `EscalationAdvanceIntervalSeconds` and `EscalationNotificationPriority` (both seeded).
- **The live copy** of the host that advances alerts. A level is sent by a background pass, and only the copy whose slot role is live runs it; against a standby
  copy the scenarios of points 2 and 3 wait for the level and fail.
- The notification service stated in `FDW_SCENARIO_NOTIFICATION`.

## How delivery of the notification is seen

The alert's `currentLevel` becomes 1 only after the level's notification service has taken the send, so the scenarios check the level. A second witness, read by
the person running, is the host's log line `Alert <id> reached level 1 of policy '<policy>' and sent it through '<channel>'` (event 11023); with a Console service
the notification itself is in the same log.

## What a scenario makes and removes

A graph pipeline, a schedule of it that is manual and off, an escalation policy scoped to that schedule, the evaluations and their attachments, each with a
name of the scenario's own. Afterwards it resolves the alerts, detaches and deletes the evaluations, then deletes the policy, the schedule and the pipeline; whatever cannot be removed is listed in the failure. The alerts and the run
records stay.

## Limits of what exists today, not the design

- The only figures a pipeline reports are its runs' failures in a row and its waits. The pipeline rule here is "consecutive failures equals 0", so it fires on a
  successful run.
- Component figures exist for data-flow components only, so the failing-connection scenario uses a SQL source whose query fails when it runs.
- An escalation policy is refused unless it states a workflow or a schedule, although an alert finds its policy by name and nothing reads that scope; so each
  scenario makes a schedule only to give the policy one (FDW-8222).
- A policy written on the API host is not known to the ETL host until that host's next cache-change poll; a rule that fires on it in that window finds no policy, and its alert is lost (FDW-8238). Points 2 and 3 therefore wait `FDW_SCENARIO_SETTLE_SECONDS` before their run.
- The two consequences of one run read the policy as different callers: a component's rule is judged during the run as the run's person, a pipeline's run-history rule after the run as a system identity of the run's tenant (PipelineRequestProcessor.ExecuteAs and the PipelineFailureReporter call after it). Both may read every policy row; they keep separate cached copies of the policy list.
- On dev no one role serves every scenario: only `DataEngineer` may run scripts, and it does not carry `datasets:read`, which the file join's run needs; `Admin` carries that and may not run scripts. `FDW_SCENARIO_RUN_ROLE` takes several roles for that reason (a run may act with more than one). Whether `Admin,DataEngineer` serves both kinds in one run has not been run yet.
- **A renamed component is a new one: it loses the evaluations attached to it** (an update keeps a component by its name).
- No route answers what a pipeline's `Evaluate` answers: a host runs a pipeline with `Execute`, where the same judging happens. `Evaluate`'s own answer is proven by
  the framework scenarios in `Fdw.Services.Etl.Tests`.
- Attaching does not check that a component id exists, and deleting a pipeline does not release the evaluations attached to the pipeline itself (FDW-8128); the
  scenarios detach before they delete.

## Running

```
dotnet test public/tests/pipelines/Fdw.Services.Etl.Scenarios.Tests
```

The run is started by TechCom's runner or by the build owner, after the build, against the host the variables state. Nothing assumes a tier.

## Joins answered by the server's text-case setting (FDW-8053: `Features/FileJoinTextCase.feature`, `Features/GraphJoinTextCase.feature`)

Each server states whether its in-memory joins ignore case when they match text: the server setting `InMemoryJoinIgnoresCase` (declared value true).
Two joins on the ETL host answer by it, each shown both ways. **Their author has not seen them pass: the first passing run is their test.**

- **The file join** (`@setting-true`, `@setting-false`). A file connection joins in memory, and asks the setting only when two key texts differ in case
  alone. Through the API host, each scenario makes a file data store over the fixture folder with the containers `JoinOrders` and `JoinRegions`, and a
  data set that joins each order to the region whose code is the order's region (an inner join in one data store, so a Compound data set). Then a graph
  pipeline whose one `DataSetSource` component `read` reads the data set.
- **The merge join** (`@merge-true`, `@merge-false`). Over the same file data store, a graph pipeline reads each file with a `ContainerSource`
  (`orders`, `regions`) and merge-joins them in the component `join`, inner, on `Region` and `Code`. A file store does not join in the store, so the
  planner leaves the join in memory.

Each scenario states the setting (`PATCH /settings/server/InMemoryJoinIgnoresCase`, acting in the global tenant; on a server that holds no record of the setting this PATCH creates it from its declaration, where `PATCH /platform/settings` would answer 404 `SETTINGS-32900`) and waits `FDW_SCENARIO_SETTLE_SECONDS` for the hosts to see the
change. It then runs the pipeline on the ETL host and reads the run's tracking.

**What it must see.** The orders are 1 `East`, 2 `west` and 3 `North`; the regions are `East` and `WEST`.

| Scenario | Setting | Run | Rows passed on (`read`, or `join`) |
|---|---|---|---|
| `@setting-true`, `@merge-true` | `true` | `Completed` | 2 (orders 1 and 2: `west` found `WEST`) |
| `@setting-false`, `@merge-false` | `false` | `Completed` | 1 (order 1 only) |

3 rows would be a join that was not run. The faults this item guards against show as a failed run: `INMEMORYJOIN-22952` (the setting could not be
read), `22953` (not a Boolean), `22956` (a record with no value row), or `CONNECTIONS-91993` (the file connection was built without the join policy).
The setting's own debug line (`INMEMORYJOIN-22950`) is below the ETL host's log level, so the row counts are the evidence.

**Which framework the hosts run decides what a run can show.** On the hosts deployed on 2026-11-28 (framework 6f0a365fee), the join setting is read
through the inherited settings. The ETL host's schema does not declare `OrganizationSetting` (FDW-8233), so that read fails on every run: both joins
fail with `INMEMORYJOIN-22952`, and the host log says "The organization settings could not be read". That is FDW-8233, not this proof. The proof
needs hosts on framework 2a8f76bc3c or later, where the join setting is read from the server setting provider alone, or hosts whose schema declares
the organization settings (FDW-8233). The person running states the framework head in the run's report.

**Afterwards** each scenario deletes the pipeline (the shared hook), the data set and the data store, and puts the setting back: what the server
stated before, or `true` when it stated nothing.

### What the run needs, beside the variables above

| Variable | Meaning |
|---|---|
| FDW_SCENARIO_FILE_CONNECTION | A file connection both hosts hold. On dev: `LocalFs` (root `/var/lib/fdw/sources/` on VM 104). |
| FDW_SCENARIO_FILE_PATH | A folder under that connection's root holding the two fixture files, e.g. `fdw8053-file-join`. It is also the data store path's name. |
| FDW_SCENARIO_TOKEN_SETTINGS | A person who may read and change server settings (`settings/server`). Never printed. |
| FDW_SCENARIO_SETTLE_SECONDS | Here also the wait after the setting changes: more than the hosts' `CacheChangePollIntervalSeconds` (10 when not stated). |

`FDW_SCENARIO_HOST`, `FDW_SCENARIO_TOKEN`, `FDW_SCENARIO_ORGANIZATION`, `FDW_SCENARIO_RUN_ROLE` (on dev: `Admin`), `FDW_SCENARIO_WAIT_SECONDS`
and `FDW_SCENARIO_POLL_SECONDS` are those above. The person of `FDW_SCENARIO_TOKEN` also needs `datastores:write`, `datastores:delete`,
`datasets:write`, `datasets:read` and `datasets:delete`. The run's roles must read the data set, the data store and the file connection
(`datasets:read`, `datastores:read`, `connections:read`).

### What these scenarios send, read against each route

| Request | Route's own checks the body meets |
|---|---|
| `POST /datastores` | store type `FileSystem`; containers of type `File`, format `Csv`; each field's `frameworkDataType` (`String`); a Natural key per container. Passed on dev. |
| the file containers' delimited choices | the delimited reader (`DelimitedRowSourceType`) takes `HasHeader`, `ContinueOnError`, `ContainsQuotedFields`, `Trim` and `Separator` from the container and refuses a container that leaves one out (`RowFormatChoices`, "states no ... for its Delimited rows"). The containers state `hasHeader` true, `continueOnError` false, `containsQuotedFields` false, `trim` false; the Csv format states the separator (`ContainerComposition.BuildMetadata`), and the create route refuses a container's own separator for Csv. The route accepts the other three for the Delimited family (`DataStoreContainerBuilder.ChoiceFamilies`). The writer's choices are not needed: nothing writes to the files. |
| `POST /datasets` | the reference validator requires `version` (FDW-8230, a known limit; `1.0` is sent); every field states `isFilterable` and its `dataType`; the join is sent as `leftSource`, `rightSource`, `joinType`, `columns` (`DataSetJoinPayload`); each mapping states its `ordinal`. Passed on dev. |
| the data set's sources | each states `connectionName` as well as its data store, a valid request. The read takes the connection from the data store; the run's access check judges the store's own connection since FDW-8247 (2a99fa83c5), which proves a store-only source with its own scenario. Before that fix a source without the name was refused `connection ''`. This proof is about the join, so it keeps stating the name. |
| `GET`/`PATCH /settings/server/InMemoryJoinIgnoresCase` | `settings/server:read` and `:write`; `GET` answers 404 while the server states no row (the scenario then keeps "stated nothing"); the first `PATCH` of a declared setting creates the row. |
| `POST /pipelines/graph` | `orgId` (from the organization's slug); every setting is one the component's kind takes (`dataSet`, `batchSize`; `dataStore`, `path`, `container`, `batchSize`; `leftKeys`, `rightKeys`, `joinKind`, `rightPrefix`, `batchSize`); `stage` on each. |
| `POST /etl/trigger/pipeline` | `triggerSource` `Manual`; `runRoles` from `FDW_SCENARIO_RUN_ROLE`, whose roles must reach the data set, the store and the connection. |
| `GET /etl/executions/{id}`, `GET /etl/executions/{id}/tracking` | `pipelines:read`. |
| `DELETE /datasets/{name}`, `DELETE /datastores/{name}` | `datasets:delete`, `datastores:delete`; the data set first, then the store. |

What only a run can show: that the run roles' grants on dev cover the file connection, and that the tracking states `rowsOut` for the two components.

### Setting it up on dev (build-agent)

Copy `Fixture/file-join/JoinOrders.csv` and `Fixture/file-join/JoinRegions.csv` into `/var/lib/fdw/sources/fdw8053-file-join/` on VM 104, a folder
the hosts' user owns. A file data store addresses a container as `<path>/<container>.csv`. Then, with the variables set:

```
dotnet test public/tests/pipelines/Fdw.Services.Etl.Scenarios.Tests --filter "FullyQualifiedName~FileJoin|FullyQualifiedName~MergeJoin"
```

(Reqnroll gives each generated test class its feature's title, "A file join answers ..." and "A pipeline's merge join answers ...", so the filter
matches those two and nothing else in the project.)

The scenarios change a server setting, so they run alone, not beside the scenarios of the data project; within this project every test runs one at a time (`Steps/RunsOneAtATime.cs`), because the file join and the merge join features change the same setting and xUnit would otherwise run the two features at once (dev run 6 started one of each in the same second, each under the other's value). The fixture
folder may stay; nothing else the run makes does.

### What it proves and what it does not

It proves on a running ETL host that a file join and a pipeline's merge join read the server's setting both ways, from the platform store the API
host writes, and that the ETL host learns of a change without a restart. A lookup component is not shown; it takes its answer from the same place
as the merge join (`FlowBuildContext.JoinIgnoresCase`). It reads the platform value only: a tenant's or organization's value is not read, by design.

## A data set whose source states only its data store (FDW-8247: `Features/StoreOnlySource.feature`)

A source of a data set is read from the data store it states, on the connection that serves that store; it need not state a connection of its own.
The start of a run judged the connection name the source states, so a run of such a data set was refused `connection '' is not visible to the caller`
(ETL-20002). From the fix, the start judges the store and the store's own connection. **Red on dev until the hosts run the fix; its author has not run it.**

The scenario reuses the file join's data store (the same fixture, variables and set-up, above) and its pipeline, run and row counts. It makes a Simple
data set over `JoinOrders` whose one source states `dataStoreName`, `pathValue` and `containerName` and **no `connectionName`**, then a graph pipeline
whose `DataSetSource` component `read` reads it.

| Request | Route's own checks the body meets |
|---|---|
| `POST /datasets` | `version` (`1.0`, FDW-8230); each field states `isFilterable` and `dataType`; one source, so the data set is Simple: no `sourceCombination` and no `joins` (both refused on a Simple one, `DataSetQueryHelper.ValidateKindParts`); `sourceKind`, `priority`, `supportsPredicatePushdown` stated (FDW-3931); each mapping states its `ordinal`. `connectionName` is not sent: the save does not require it (`DataSetQueryHelper.MapSource`). |
| the rest | as the file join's table above. |

**What it must see:** the run ends `Completed`, the data set is `Simple`, and the source `read` passed on 3 rows (orders 1, 2 and 3). A run refused at
the start with `connection ''` is the fault, unfixed. The run's roles must reach the data set, the store and the file connection (`datasets:read`,
`datastores:read`, `connections:read`), and the person of the token must see that connection.

```
dotnet test public/tests/pipelines/Fdw.Services.Etl.Scenarios.Tests --filter "FullyQualifiedName~ADataSetWhoseSourceStatesOnlyItsDataStore"
```

It changes no setting, so it may run beside the other scenarios. Afterwards FileJoinHooks deletes the data set and the store; the shared hook deletes the pipeline.

## A value for the whole server is written only from the global tenant (FDW-8232: `Features/ServerWideWrites.feature`)

A server setting and the default theme are in force for every tenant, so only a person acting in the global tenant writes them. A named tenant's
administrator holds `settings/server:write` and `configurations:write` in its tenant (the shared Admin role), and is refused with a code; nothing is
stored. **Their author has not run them: the first run is their test.**

| Scenario | What it does | What it must see |
|---|---|---|
| `@server-setting-new` | the tenant administrator `POST /settings/server` `Fdw8232Probe` | 403 with `SETTINGS-102950`; the global person's `GET /settings/server/Fdw8232Probe` answers 404 |
| `@server-setting-shared` | the tenant administrator `PATCH /settings/server/InMemoryJoinIgnoresCase` | 403 with `SETTINGS-102950`, not a 500 from the database |
| `@server-setting-global` | the global person sets `InMemoryJoinIgnoresCase` to `false` | the tenant administrator reads `false` |
| `@theme-default-move` | the tenant administrator `POST /themes/<another>/default` | 403 with `THEMES-102951`; the default theme is unchanged |
| `@theme-default-update` | the tenant administrator `PATCH /themes/<the default>` | 403 with `THEMES-102951` |
| `@theme-create-taken` | the global administrator `POST /themes` with the default theme's name (no request validator on the route; the name check answers first) | 409 with `UITHEMESANSWERS-40001`, the code the mapper gives a taken name |
| `@theme-default-global` | the global person makes another theme the default | the tenant administrator reads it as the default |

Afterwards each scenario puts back the setting (what the server stated, or `true`) and the default theme. A run in a named tenant reading the platform
value is shown by the file join scenarios above when `FDW_SCENARIO_TOKEN` acts in a named tenant.

| Variable | Meaning |
|---|---|
| FDW_SCENARIO_TOKEN_SETTINGS | A person acting in the **global** tenant who may read and change server settings and themes (`settings/server`, `configurations`). |
| FDW_SCENARIO_TOKEN_TENANT_ADMIN | A person acting in a **named** tenant who holds `settings/server:read`, `settings/server:write`, `configurations:read` and `configurations:write` there (on dev: the Admin role in a named tenant). Never printed. |

A freshly built host holds the seeded theme only. The two scenarios that move the default (`@theme-default-move`, `@theme-default-global`) make their own second theme when the server holds one only (`POST /themes` `ScenarioSecondTheme` from the global tenant, 201) and their hook takes it away after putting the default back (`DELETE /themes/ScenarioSecondTheme`); a server that already holds another theme is left as it is, and nothing the scenario did not make is removed.

The host needs fractaldataworks holding FDW-8232 (the provider refusals) and, for the database backstop, ConfigurationDb with
`security.fn_SharedWriteFilter` and `security.fn_ThemeDefaultWriteFilter` (the dacpac, or databases `scripts/migrations/FDW-8232-shared-writes.sql`).
The host start and the seed set passing under the new predicates is the deploy's own check, and `FDW-8232-shared-writes-proof.sql` proves the
predicates as each session kind. The host must hold a second theme to move the default to.

## A Graph data set saved, read back and read by a run (FDW-8269, FDW-8295: `Features/GraphDataSetRead.feature`)

The dev proof of FDW-8295's Graph half (a Graph data set saved and read with its children; before the fix every Graph save and every read with children
failed on the federation options list) and of FDW-8269's Graph walk (the start of a run judges the store, container and connection a Graph data set's
component reads). **Its author has not run it: the first run is its test.**

Over the file join's data store (the same fixture, variables and set-up as above), the Background validates and saves a Graph data set with one
ContainerSource component `orders` over `JoinOrders` and the fields out `Id` and `Region`, each fed by `orders`.

- **Scenario 1** reads it back with its graph, then a graph pipeline whose `DataSetSource` component `read` reads it runs to its end.
  It must see: one component, `orders`; two fields out; `fieldsOutComponent` `orders`; the run `Completed`; the data set's kind `Graph`; and `read`
  passing on 3 rows (orders 1, 2 and 3).
- **Scenario 2** starts the same kind of pipeline with a role that does not carry `connections:read`.
  It must see: 400, the body saying `connections:read` (ETL-20002: "the roles do not carry connections:read, which reading connection '<file
  connection>' of data store '<store>' needs"), and no run recorded. A 400 that says the caller does not hold the role is the person missing it, not this proof.

| Request | Route's own checks the body meets | Permission |
|---|---|---|
| `POST /datasets/graph/validate` | the same draft check as the save (GraphDataSetValidator.Draft): answers 200 with `isValid` and every problem with its path; the step fails with the whole answer when `isValid` is false | `datasets:write` |
| `POST /datasets/graph` | fields out: each states `dataType` (a DataTypes name: `String`), `isNullable` and `isFilterable` (MapField, GraphDataSetDefinitions.Fields), `fedByComponent` and `fedByField` together; component: kind `ContainerSource` (not a refused kind), settings `dataStore`, `path`, `container`, `batchSize` only, **no `stage`** (a data set graph refuses it, GraphDataSetComponents.UnsupportedSettings); `fieldsOutComponent` and `fieldsOutOutput` together, every field fed by that component; soundness: the container resolves in that path of the store (GraphDataSetCheck), no field out unfed; `version` stated; no category, so none is looked up; the caller is a named user (OwnerUnresolved otherwise) | `datasets:write` |
| `GET /datasets/graph/{name}/graph` | reads the whole aggregate (components, fields out) | `datasets:read` |
| `GET /datasets/{name}` | the kind (`implementation`) | `datasets:read` |
| `POST /pipelines/graph`, `POST /etl/trigger/pipeline`, `GET /etl/executions/{id}` and `/tracking` | as the file join's table above | as above |
| `POST /etl/trigger/pipeline` (scenario 2) | `runRoles` from `FDW_SCENARIO_RUN_ROLE_WITHOUT_CONNECTIONS`; the person must hold the role (RunRoleSelection), and the start judges before any run record exists (FDW-6520), so nothing is closed | `pipelines:execute` |
| `DELETE /datasets/{name}`, `DELETE /datastores/{name}` | FileJoinHooks: the data set first, then the store | `datasets:delete`, `datastores:delete` |

### What the run needs, beside the file join's variables

| Variable | Meaning |
|---|---|
| FDW_SCENARIO_RUN_ROLE (scenario 1) | roles that reach the data set, the file store and its connection: `datasets:read`, `datastores:read`, `connections:read`. On dev: `Admin`. |
| FDW_SCENARIO_RUN_ROLE_WITHOUT_CONNECTIONS (scenario 2) | ONE role the person of `FDW_SCENARIO_TOKEN` holds in the acting tenant that carries `datasets:read` and `datastores:read` and NOT `connections:read`. On the 1.7.0 seeds (54g): `Viewer` or `User`. DataReader does not qualify, because it now carries `connections:read`. Give the person the role if they do not hold it. |

```
dotnet test public/tests/pipelines/Fdw.Services.Etl.Scenarios.Tests --filter "FullyQualifiedName~AGraphDataSetIsSavedReadBack"
```

It changes no setting, so it may run beside the other scenarios. Afterwards FileJoinHooks deletes the data set and the store; the shared hook deletes the
pipelines.

## A Federated data set that states no strategy (FDW-8481: `Features/FederatedDataSetRead.feature`)

The host proof that a pipeline reads a Federated data set which states no federation strategy: neither gateway factory passed the registered settings, so
every such read was refused. **Its author has not run it: the first run is its test.**

Over the file join's fixture, variables and set-up: two file data stores over the same file connection, and a data set that unions `JoinOrders.Region` of the
first with `JoinRegions.Code` of the second. It must see: the run `Completed`; the data set's kind `Federated`; no `federationStrategy` on it; and `read`
passing on 5 rows (three orders, two regions). The strategy the read ran under is not shown by any route; the in-process scenarios of
`Fdw.Services.Data.Tests` (`Federation/FederatedReadThroughAGateway.feature`) prove which setting applies.

| Request | Route's own checks the body meets | Permission |
|---|---|---|
| `POST /datastores`, twice | as the file join's store, each with its own name | `datastores:write` |
| `POST /datasets` | two sources in two stores, `sourceCombination` `Union`, no `joins`, every source mapping the one field (SourceCombinationRules) | `datasets:write` |
| `GET /datasets/{name}` | the kind (`implementation`) and `federationStrategy` | `datasets:read` |
| `POST /pipelines/graph`, `POST /etl/trigger/pipeline`, `GET /etl/executions/{id}` and `/tracking` | as the file join's table above | as above |
| `DELETE /datasets/{name}`, `DELETE /datastores/{name}` | FileJoinHooks: the data set first, then both stores | `datasets:delete`, `datastores:delete` |

```
dotnet test public/tests/pipelines/Fdw.Services.Etl.Scenarios.Tests --filter "FullyQualifiedName~APipelineReadsAFederatedDataSet"
```


## A Graph data set answers a field under its own name (FDW-8516: `Features/GraphDataSetRenamedField.feature`)

The pipeline half of FDW-8516's proof; its API half (a converted Simple, Compound and Federated data set reads the same rows before and after) is `Fdw.Services.Data.Scenarios.Tests`, `Features/ConvertedDataSetRows.feature`. **Its author has not run it: the first run is its test.**

Over the file join's data store (the same fixture, variables and set-up as above), the Background saves a Graph data set with one ContainerSource component `orders` over `JoinOrders`, and the fields out `OrderId` (fed by the output field `Id`) and `Region`. The one scenario runs a graph pipeline whose `DataSetSource` component `read` reads it and whose `Filter` component `keep` keeps the rows whose `OrderId` is `"2"`.

It must see: the run `Completed`, `read` passing on 3 rows and `keep` passing on 1. Before the fix `OrderId` was null in every row, so `keep` passed on 0. Requests as the Graph data set scenarios above send them, plus the Filter tool's `filterExpression` (a tool's settings are the members of its stage, GraphPayloadReader.ReadToolStage).

## Rights at a save (FDW-11040: `Features/RightsAtASave.feature`)

Two people play against the person of `FDW_SCENARIO_TOKEN`, who also needs `schedules:write`, `workspaces:write` and the roles of `FDW_SCENARIO_RUN_ROLE`, and whose pipelines
are placed in the default workspace. Both are people of `Fixture/people.sh` of the data scenarios:

| Variable | What |
|---|---|
| FDW_SCENARIO_TOKEN_PIPELINE_MANAGER | Same tenant; `pipelines:read`, `pipelines:write`, `workspaces:write` (person `pipeline-manager`). Holds no role of `FDW_SCENARIO_RUN_ROLE`. Never printed. |
| FDW_SCENARIO_TOKEN_PIPELINE_WRITER | Same tenant; `pipelines:read`, `pipelines:write` (person `pipeline-writer`); member of no workspace. Never printed. |

They also need `FDW_SCENARIO_HOST`, `FDW_SCENARIO_ORGANIZATION` and `FDW_SCENARIO_DATASTORE`. The host forwards the pipeline, schedule, workspace and removal routes. Each scenario
removes its schedule, pipeline and workspace. **Their author has not run them.**

## A run that is refused (FDW-11076: `Features/RunContentAfterAChange.feature`; FDW-11088: `Features/TurnedOffPipelines.feature`)

They use `FDW_SCENARIO_HOST`, `FDW_SCENARIO_TOKEN`, `FDW_SCENARIO_ORGANIZATION`, `FDW_SCENARIO_DATASTORE` (a SQL Server store, because the slow scripts use `WAITFOR`),
`FDW_SCENARIO_RUN_ROLE`, `FDW_SCENARIO_WAIT_SECONDS` (above 60: two runs of 30 seconds follow each other) and `FDW_SCENARIO_POLL_SECONDS`. The person of the token approves
runs, answers requests and writes pipelines, schedules, webhooks, evaluations and policies. The kept question also needs:

| Variable | What |
|---|---|
| FDW_SCENARIO_ASK_RULE | A notification rule that tells the person of the token. |
| FDW_SCENARIO_ASK_POLICY | An answer policy of the tenant. |
| FDW_SCENARIO_ASK_CALL | A call that policy lists as `NeedsPerson`. |

No route adds a call to an answer policy, so the run that runs these states rows that the database holds.

The schedule rows expect the refused fire to leave a run record with `PIPELINERUNS-20835`. What a schedule records is RST-2224's to settle; if it records the refusal in
another place, the step `the start is refused because the pipeline is off` changes with it. They require RST-2214 and RST-2224. **Their author has not run them.**

## The record of a failed run (FDW-11119: `Features/FailedRunRecord.feature`)

A pipeline whose one SQL source fails on the server is run by the person of `FDW_SCENARIO_TOKEN`, and the run is then read by a second person.

| Variable | What |
|---|---|
| FDW_SCENARIO_TOKEN_PIPELINES_READ | A person of the **same** tenant as `FDW_SCENARIO_TOKEN` who holds `pipelines:read` only (`Fixture/people.sh` of the data scenarios, person `pipelines-read`). Never printed. |
