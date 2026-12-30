# The aegis domain

Aegis: its abstractions, configuration and MCP server.

This folder, `public/src/ai/aegis/`, holds the domain's fractaldataworks projects; its tests are under `public/tests/ai/aegis/`, and its reference-servicetypes implementations under `reference-servicetypes/public/src/ai/aegis/`.

## Projects

fractaldataworks:

- `Fdw.Aegis`: Aegis Gateway: deterministic approval policy evaluation and secret-below-the-boundary injection.
- `Fdw.Aegis.Abstractions`: Contracts for the Aegis Gateway deterministic approval and secret-broker: ApprovalRequest/Verdict, VerdictDispositions, IApprovalPolicyEvaluator, and AegisResultCodes.
- `Fdw.Aegis.Configuration`: ManagedConfiguration POCOs for the Aegis Gateway approval-policy domain (the AegisCommand domain's PreApproved/AdHoc implementations and their children, plus the ApprovalPolicyTypes collection). Mirrors Fdw.Data.Configuration/Fdw.Services.Connections so Fdw.Services.Data can reference it without a package cycle.
- `Fdw.Aegis.McpServer`: The Aegis Gateway's stdio MCP tool surface and host wiring: deterministic approval-policy evaluation and secret-below-the-boundary injection. The entry point that hosts it lives in reference-servicetypes.

reference-servicetypes:

- `FdwReferenceAegis.McpServer`: Standalone stdio MCP server exposing the Aegis Gateway's deterministic approval-policy evaluation and secret-below-the-boundary injection. Its configuration (declared connections, AegisCommand rows, secret managers) is read through a declared FileSystem connection.

## Seams

The public interfaces and abstract bases the domain's `.Abstractions` projects declare, most used across the repo first:

- `AegisResultCodeBase` (Fdw.Aegis.Abstractions)
- `IApprovalPolicyConfiguration` (Fdw.Aegis.Abstractions)
- `VerdictDispositionBase` (Fdw.Aegis.Abstractions)
- `IApprovalPolicyEvaluator` (Fdw.Aegis.Abstractions)
- `IVerdictDisposition` (Fdw.Aegis.Abstractions)

## Rules that matter here

- No fallbacks: a `??` never falls back to a value that could be a real one, and a missing value fails with a MessageLogging error and a failed result. Allowed: a null logger, `?? string.Empty`, `?? []`, `??=` on a field or local, a chain of failure results or messages, a `[PlaceholderText]` constant, a `[PlatformDefault]` member, and a member approved with `[ApprovedFallback]`. Never a default message. FDW055 enforces it.
- Log through MessageLogging (source-generated messages), never raw `ILogger` calls.
- Return `Result` or `Result<T>`. A failure is made with `Failure.From` from a logged message or a result code; there is no factory that takes a plain string.
- All data access goes through `IDataGateway.Execute()` with command objects. No `SqlConnection`, `SqlCommand` or connection string outside the connection projects.
- The connection type is invisible above the connection layer: no `is`/`as`/`typeof` on a connection type, no switch on connection type names.
- Services register only through the ServiceTypeCollection three-phase lifecycle; no `AddXxx` extension methods and no ad-hoc `services.Add*` in applications.
- Every async method takes `CancellationToken cancellationToken = default` and passes it on. Compare strings with an explicit `StringComparison`.
- One type per file. Before adding a type, search the repo for one with the same name.
- A cancel is not a failure (FDW-6051, FDW-6066). A cancel of the CALLER's own token is returned as `Cancelled.From(code, details)`, caught with `catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)` ahead of any `catch (Exception)`: never filtered on the exception type alone or on token equality. A timeout the code imposed itself stays a timeout failure, and an `OperationCanceledException` the caller did not ask for is a failure. A reader never adds an "if cancelled" branch: it asks the result (`IsFailure`), reads `ResultCode()`, or dispatches through `ResultTypes.ByCode(...).Process`; it passes a non-success up whole (`PassUp`, `Caused`), never rebuilds it with `Failure.From(messages)`.
- Who returns a cancel after FDW-6066: `HttpHeaderInjectionTarget.Inject` (`InjectionCancelled`, 11013). HttpClient's own timeout is a failed injection (71001).

## Tests

Run a test project from the repository root:

- `dotnet test public/tests/ai/aegis/Fdw.Aegis.Abstractions.Tests/Fdw.Aegis.Abstractions.Tests.csproj -c Release`
- `dotnet test public/tests/ai/aegis/Fdw.Aegis.McpServer.Tests/Fdw.Aegis.McpServer.Tests.csproj -c Release`
- `dotnet test public/tests/ai/aegis/FdwReferenceAegis.McpServer.Tests/FdwReferenceAegis.McpServer.Tests.csproj -c Release` (in reference-servicetypes)

## Dependencies

Depends on: `collections` (5), `configuration` (3), `data` (3), `messagelogging` (3), `secretmanagers` (3), `abstractions` (2), `results` (2), `connections` (1), `services` (1).
Depended on by: `data` (2).
(The number is how many references cross between the two domains' src projects.)

What a change here builds and ships: `python3 public/tools/versioning/changeset.py plan --repo . --base-ref <ref>`.

## Further reading

fdw-anatomy (the cited reference): `catalog-aegis`.
