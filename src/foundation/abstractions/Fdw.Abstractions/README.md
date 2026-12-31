# Fdw.Abstractions

The root contracts every other FDW package builds on — `Result` and `Result<T>`, `IGenericMessage`, `IGenericCommand`, `IGenericService` and the service/configuration marker interfaces.

Implementations live in the sibling packages; this one holds the interfaces, base types and models they agree on, so a consumer can depend on the contract without taking the implementation.

## Interfaces (13)

| Type | Kind | Purpose |
|---|---|---|
| `IGenericCommand` | interface | Base interface for all commands in the Fdw framework. |
| `IGenericConfiguration` | interface | Base interface for all configuration objects in the Fdw framework. Provides common properties for all… |
| `IGenericConfiguration<T>` | interface | Generic configuration interface for type-safe configuration. |
| `IGenericMessage` | interface | Interface for framework messages that provide structured information about operations. |
| `IGenericMessage<TSeverity>` | interface | Generic interface for framework messages with strongly typed severity. |
| `IGenericService` | interface | Base interface for all services in the Fdw framework. |
| `IMemoryStore<TKey, TValue>` | interface | Defines a basic generic memory store for managing state in-memory. |
| `IPagedRequest` | interface | Standard pagination request parameters. |
| `IPagedResponse<out T>` | interface | Standard paginated response with items and pagination metadata. |
| `IServiceDispatchHost` | interface | Implemented by a root-header configuration whose nested typed body carries the discriminator that… |
| `IServiceFactory` | interface | Generic factory interface for creating Service instances |
| `IServiceFactory<out TService>` | interface | Generic factory interface for creating Service instances of a specific type. Covariant in TService to… |
| `IServiceFactory<out TService, in TConfiguration>` | interface | Generic factory interface for creating Service instances with specific service and configuration types.… |

## Models and supporting types (2)

| Type | Kind | Purpose |
|---|---|---|
| `ConventionOverrideAttribute` | class | Override convention analyzer thresholds for a specific method or class. Values of -1 indicate "use the… |
| `PagedResponse<T>` | class | Default implementation of . |

## Results as unions

`Result` and `Result<T>` are C# unions. They replaced the 1.x result types, which 2.0 deleted (FDW-10065).

```csharp
Result<Order> found = await orders.Get(id, cancellationToken);
return found switch
{
    Success<Order> success => Result<string>.Succeeded(success.Value.Number),
    None none => none,                // the order is not there: no value, and not a failure
    Failure failure => failure,       // passes up into a result of any type
    Cancelled cancelled => cancelled, // a cancel is not a failure
};
```

The .NET 11 compiler warns (CS8509) when a switch leaves a case out, and only `Success<T>` has a value to read. Declaring a union needs the .NET 11 SDK. Using a compiled one was tried with the .NET SDK 10.0.402 and `LangVersion` `preview`: a small trial union was made, switched over and run on net10.0. That trial did not cover these types, an earlier SDK, or the missing-case warning on the .NET 10 SDK.

- **Cases.** `Result<T>` is `Success<T>`, `None`, `Failure` or `Cancelled`. `Result` is `Success`, `Failure` or `Cancelled`. A success always has a value. `None` is a value that is deliberately absent, such as SQL NULL or nothing found. It is not a success and not a failure, and it keeps a status, a code and messages as a success does. `Failure` has a code (only if it was built from one), messages, details and a cause. `Cancelled` always has the code 10010. `Unsuccessful` is a union of `Failure` and `Cancelled`, and is the type of a cause.
- **Building one.** Use `Result<T>.Succeeded(...)`, `Result<T>.NoValue(...)`, `Result.Succeeded(...)`, `Failure.From(...)` and `Cancelled.From(...)`. They do not throw for what they refuse: they answer a failure that says what was wrong. `Succeeded` also refuses a null value (`MissingValue`): say "none" with `NoValue`. A success or None built from a code whose severity is not a success is a failure.
- **Reading one.** `IsSuccess`, `IsNone`, `IsFailure` and `IsCancelled` say which case it is, and `Messages`, `Details` and `CurrentMessage` read every case. Each case answers these itself, so no member of the unions switches over the cases.
- **Dispatch.** Use `ResultTypes.ByCode(failure.Number)`. `Number` is the first failure number on the messages, then on the cause's. `Code` is the caller's own object and is null for a failure built from a message.
- **Chaining.** `Chain` puts a code in front of a failure, and leaves a cancel a cancel. `Caused` adds your message last.
- **Ending a failure on purpose** (FDW-10707). `LogAndEnd(reason => ...)` logs a failure or a cancel that has no caller to go to, because the answer is already decided. It does nothing for a success or a None. `UnsuccessfulResultException` carries a result where only an exception can reach the caller.
- **A base type or interface.** A union is not covariant. Use `result.As<Order, IOrder>()`, which needs both types.
- **Passing up and reading a value** (FDW-8212). `if (!result.HasSucceeded(out var value)) return result.PassUp<TOther>();` reads a value and passes anything else up. `HasSucceeded` is true for a success, and for a None where the value's type can hold null, which gives `null`, as a success holding null did on 1.x; `IsSuccess` and `IsNone` tell them apart. For a None of a type that cannot hold null (`int`, `Guid`, `bool`), it is false, since that type's default could be a real value, and `PassUp` passes the None up. `PassUp` gives a None, a failure or a cancel as a result of another value type, as it is, and refuses a success with `RESULTS-91010` (`SuccessPassedUp`). `Result.PassUp<TOther>()` does the same for a result with no value. `WithoutValue()` gives a `Result<T>` as a `Result`: a success or a None becomes a success with the same status, code, messages and details. `Cancelled.From(code, details)` makes a cancel from a domain's own cancelled code (numbered 10010): its text is the cancel's message, and the cancel's `Code` stays the cancelled code; a code with another number is refused with `RESULTS-91005` (`CancelledWithWrongCode`), so it returns an `Unsuccessful`.
- **Why a result holds no value** (FDW-8212). `FailureReason()` on a `Result`, a `Result<T>` or an `Unsuccessful`, and `NoValueReason()` on a `Result<T>`, keep their 1.x names (`ResultReasons`), so code moved to the unions reads a reason as it did. Each case answers for itself: a failure and a cancel give their last message (a cancel that holds none gives its cancel message, 10010), a None gives `RESULTS-90002` (`MissingValue`) naming the value type, and a success throws, as on 1.x. Three answers differ: a None reaches a failure path wherever its value type cannot hold null, so its `FailureReason()` gives `MissingValue` where a 1.x success holding null threw; a cancel that holds no message gives 10010 where 1.x gave `UnstatedFailure` (90001); and a success throws "A successful result has no failure reason." for both readers, where 1.x's `NoValueReason()` threw its own text. Each reader lists `UnstatedFailure`, the cancel code and, for a `Result<T>`, `MissingValue` among the codes it can return. FDW057 reports a union `FailureReason()` read where a success can reach it, as on 1.x. It accepts the guards the move writes (`!x.HasSucceeded(out ...)` or an early exit on `x.HasSucceeded(out ...)`, `x.IsFailure`) and a read no success reaches (`if (x.IsCancelled)`). A read under `x.IsNone` is still reported: a None counts as the success it was on 1.x. FDW070 reports a read behind a failure check that a cancel also passes (`!x.HasSucceeded(out ...)`, `!x.IsSuccess`); a read behind a check that names the cancel (`x.IsCancelled`, `x.IsCancelled || x.IsFailure`) is not reported. An `Unsuccessful` needs no check.
- **`default`.** A `default` result holds no case. A switch over it throws, and so do its `Messages` and `Details`. Its `Is...` properties are all false. Never return one: FDW078 refuses one in this repository.
- **JSON.** A union is not written to JSON. At the edge, return the value of a success, or answer the other cases: a None as a 404 and a failure as ProblemDetails. `ResultHttpStatusMapper` does both.
- **Frameworks.** Below .NET 11 the `Fdw.Unions` package, which this one references, declares `UnionAttribute` and `IUnion`, which the compiler needs. Its net11.0 build forwards them to the runtime, so a package compiled against the netstandard2.0 build loads on .NET 11.

They moved here from Fdw.Results (FDW-8476) with what they are built from: the polyfill (now in `Fdw.Unions`), the refusal messages, `GenericMessage`, `MessageSeverity` and `ClientMessage` (namespace `Fdw.Messages`), and these collections and options (namespace `Fdw.Results`).

## Collections

| Type | Kind | Purpose |
|---|---|---|
| `ResultSeverities` | class | TypeCollection for result severity levels. LogLevel values: Trace=0, Debug=1, Information=2, Warning=3,… |
| `ResultStatuses` | class | TypeCollection for result status levels. |

## Options (13 declared)

| Type | Kind | Purpose |
|---|---|---|
| `CancelledResult` | class | The definition of a cancelled result (FDW-6060, decided on FDW-6051: "Not a failure"): the… |
| `CancelledResultStatus` | class | Cancelled result status - the operation did not complete and did not fail (FDW-6060). Not a success… |
| `CriticalSeverity` | class | Critical severity - system-level failure. |
| `DebugSeverity` | class | Debug severity - debugging information. |
| `ErrorSeverity` | class | Error severity - operation failed. |
| `FailureStatus` | class | Failure status - operation failed. |
| `InformationSeverity` | class | Information severity - general operational information. |
| `PartialSuccessStatus` | class | Partial success - batch operation where some items succeeded and some failed. |
| `SuccessAfterRetryStatus` | class | Success after retry - recovered via retry, prior exception info carried. |
| `SuccessStatus` | class | Success status - clean success, no issues. |
| `SuccessWithWarningsStatus` | class | Success with warnings - succeeded but warnings should be surfaced. |
| `TraceSeverity` | class | Trace severity - detailed diagnostic information. |
| `WarningSeverity` | class | Warning severity - potential issues that don't prevent success. |

## Collection kinds and metadata (12)

Moved here from Fdw.Types.Abstractions (FDW-8476), namespace `Fdw.Types` unchanged: every generated TypeCollection's `GetMetadata()` names them, and the result collections are generated in this assembly, below Fdw.Types.Abstractions.

| Type | Kind | Purpose |
|---|---|---|
| `CollectionKindBase` | class | Base class for CollectionKind type options. |
| `CollectionKinds` | class | TypeCollection for the kinds of TypeCollections. |
| `ICollectionKind` | interface | Interface for CollectionKind type options. |
| `ImmutableKind` | class | Standard immutable TypeCollection (compile-time fixed). |
| `InstanceKind` | class | TypeCollection with pre-created instances instead of types. |
| `MutableKind` | class | Mutable TypeCollection (runtime registration supported). |
| `MutableServiceKind` | class | Mutable Service TypeCollection with runtime registration. |
| `ServiceInstanceKind` | class | Service TypeCollection with pre-created instances. |
| `ServiceKind` | class | Service TypeCollection with factory and configuration support. |
| `TypeCollectionMetadata` | class | Metadata describing a TypeCollection for database persistence. |
| `TypeOptionMetadata` | class | Metadata describing a single TypeOption for database persistence. |
| `TypePropertyMetadata` | class | Metadata describing a property on a TypeOption for database persistence. |

## Installation

```bash
dotnet add package Fdw.Abstractions --prerelease
```

## Dependencies

`Fdw.Collections` · `Fdw.Results.Abstractions`

Build-time only (generators and analyzers, not runtime dependencies): `Fdw.Collections.SourceGenerators`, for the result collections and `CollectionKinds` (FDW-8476)

---

Part of **[FractalDataWorks](https://github.com/CyberdyneDevelopment/FractalDataWorks)** `1.0.0-rc.1`. Licensed under Apache-2.0.

<!-- generated from source at 4d75c3fab on 2026-08-04 by a script that is not kept; edit by hand, nothing regenerates it -->
