# Fdw.Services.Connections.Http

The HTTP connection: protocol-agnostic, reaching REST, OData, GraphQL or SOAP through an injected translator rather than a per-protocol connection.

A TypeCollection and its options — an extensible enum. Members are discovered at compile time and reachable by `ByName` / `ById` / `All`; a lookup that finds nothing returns a `NotFound` sentinel rather than null, so a caller never has to null-check a lookup.

A module initializer collects every `[TypeOption]` in every referenced assembly and dedupes them into the collection at load. Adding a member is a package reference plus a declaration — the collection itself is never edited.

## Commands the protocol does not map

The protocol maps Query, Insert, Update and Delete to requests. A command that expands into simpler ones (Upsert, BulkUpsert, BulkUpdate, and ConfigurationSave and ConfigurationRetire, which assemble their own result) has no translator here: `HttpTranslatorNotFound` reports it missing and `ConnectionBase` sends the requests it expands into, one after another.

An HTTP connection cannot open a transaction, so nothing rolls those requests back. When one fails, the requests before it stay done: an Upsert is a delete and an insert for each row, and a failed insert leaves its row deleted. The connection logs warning 11006 (`ConnectionLogger.ExpansionRunsWithoutTransaction`, naming the connection and the command) each time it runs an expansion this way. Connections that can open a transaction (MsSql, PostgreSql, Sqlite, FileSystem) run the same steps in one and roll it back on a failed step (FDW-3601). A pipeline load already refuses an Upsert to an HTTP record writer.

## Writes that are limited to some rows

No protocol here puts a write's filter or its soft-delete options in the request it builds: REST puts a filter in the address of a GET, GraphQL in the variables of a query, and SOAP nowhere. A delete or an update that has either is refused with `WriteRowsNotSent` (21022) and nothing is sent; sent without its limit it would reach the whole resource (FDW-10328). A write through a data set with a filter of its own is limited the same way. So is an Upsert, a BulkUpsert, a BulkUpdate or a BulkDelete on a protocol that expands it: its first request is a delete or an update with a filter on the key, so it is refused before anything is sent. SOAP sends such a command as one operation of its own and does not change. An insert, and a delete with `AllRows()`, are sent as before.

A protocol that does address the rows, for example by building the address of one row from its key, overrides `HttpProtocolBase.SendsWriteRows`.

## Collections

| Type | Kind | Purpose |
|---|---|---|
| `HttpAuthenticationTypes` | class | TypeCollection for HTTP security configurations. Each entry is both a TypeOption (identity + factory)… |
| `HttpConnectionLimitTypes` | class | TypeCollection of outbound connection limit options for Http connections. Mirrors… |
| `SoapSecurityProcessors` | class | TypeCollection for SOAP security processors. |

## Options (32 declared)

| Type | Kind | Purpose |
|---|---|---|
| `ApiKeySecurityConfiguration` | class | API key authentication configuration. The API key is passed in a request header (default: X-API-Key). |
| `ApolloFederationProtocol` | class | Apollo Federation compatible GraphQL protocol. |
| `BasicSecurityConfiguration` | class | HTTP Basic authentication configuration. |
| `BearerSecurityConfiguration` | class | Bearer token authentication configuration. Placeholder for future token-based authentication support. |
| `GraphQLProtocol` | class | Standard GraphQL protocol implementation. |
| `GraphQLSubscriptionsProtocol` | class | GraphQL protocol with subscription support via WebSocket. |
| `JsonApiProtocol` | class | JSON:API specification protocol implementation. |
| `MaxConcurrentRequestsType` | class | TypeOption for the MaxConcurrentRequests connection limit kind on Http connections. Controls max… |
| `MaxRequestRateType` | class | TypeOption for the MaxRequestRate connection limit kind on Http connections. Controls outbound request… |
| `MaxResponseSizeType` | class | TypeOption for the MaxResponseSize connection limit kind on Http connections. Caps the response payload… |
| `NoneSecurityConfiguration` | class | No security applied — pass-through configuration. |
| `NoneSoapSecurityProcessor` | class | No-op security processor that passes the envelope through unchanged. |
| `ODataProtocol` | class | OData-style REST protocol implementation. |
| `RequestTimeoutType` | class | TypeOption for the RequestTimeout connection limit kind on Http connections. Cancels outbound HTTP… |
| `RestProtocol` | class | Standard REST protocol implementation using common conventions. |
| `Soap11Protocol` | class | SOAP 1.1 protocol implementation. |
| `Soap12Protocol` | class | SOAP 1.2 protocol implementation. |
| `SourceMissingHttpEndpointCode` | class | Source configuration is missing HttpEndpoint — cannot resolve to a container. |

## Installation

```bash
dotnet add package Fdw.Services.Connections.Http --prerelease
```

## Dependencies

`Fdw.Commands.Data` · `Fdw.Commands.Data.Abstractions` · `Fdw.Configuration` · `Fdw.Data` · `Fdw.Data.Abstractions` · `Fdw.Data.DataContainers.Abstractions` · `Fdw.Data.DataNodes` · `Fdw.Data.DataSets` · `Fdw.Data.Files` · `Fdw.Data.Http` · `Fdw.Data.RowSources` · `Fdw.Data.RowSources.Abstractions` · `Fdw.Data.RowSources.FixedWidth.Abstractions` · `Fdw.MessageLogging.Abstractions` · `Fdw.Results` · `Fdw.Results.Abstractions` · `Fdw.Services` · `Fdw.Services.Abstractions` · `Fdw.Services.Connections` · `Fdw.Services.Connections.Abstractions` · `Fdw.Services.Connections.Http.Abstractions` · `Fdw.Services.Data` · `Fdw.Services.Data.Abstractions` · `Fdw.Services.SecretManagers` · `Fdw.Services.SecretManagers.Abstractions`

Build-time only (generators and analyzers, not runtime dependencies): `Fdw.Collections.SourceGenerators` · `Fdw.Configuration.SourceGenerators` · `Fdw.Data.SourceGenerators` · `Fdw.MessageLogging.SourceGenerators`

---

Part of **[FractalDataWorks](https://github.com/CyberdyneDevelopment/FractalDataWorks)** `1.0.0-rc.1`. Licensed under Apache-2.0.

<!-- generated from source at 4d75c3fab on 2026-08-04 by a script that is not kept; edit by hand, nothing regenerates it -->
