# Fdw.Analyzers

The core FDW analyzers — result, logging and naming rules enforced at compile time.

Roslyn analyzers that enforce FDW conventions at compile time.

> **These rules ship** in the package `Fdw.Analyzers` (FDW-9054), under `analyzers/dotnet/cs`. A project that references it gets every rule below at the severity stated here, unless its `.editorconfig` states another. The code fixes are in `Fdw.CodeFixes`, which does not ship. To move a project from the 1.x results, follow [Upgrading to FDW 2.0](../../../../docs/UPGRADING-TO-2.0.md).

## Diagnostics

`FDW001` · `FDW003` · `FDW004` · `FDW012` · `FDW013` · `FDW014` · `FDW015` · `FDW022` · `FDW023` · `FDW057` · `FDW058` · `FDW059` · `FDW069` · `FDW070` · `FDW072` · `FDW074` · `FDW075` · `FDW078` · `FDW079` · `FDW082` · `FDW084` · `FDW085` · `FDW086` · `FDW087` · `FDW088`

FDW069, FDW070, FDW072, FDW074 and FDW075 (FDW-6062, FDW-7042, FDW-7824, FDW-7885, a cancelled result is not a failure) ship disabled; `public/.editorconfig` says when a domain switches them on.

## Analyzers

| Type | Kind | Purpose |
|---|---|---|
| `AsyncSuffixAnalyzer` | class | Analyzer that warns against using the 'Async' suffix on method names. Fdw convention: async methods… |
| `CancelPassesCheckAnalyzer` | class | FDW070: a check of a result lets a cancelled result through (a success branch whose other path only a failure check handles, a FailureReason() read behind !IsSuccess, a dispatch by FailureResultCode() a cancel reaches, where ResultCode() is the key). |
| `CancelSkipsPassUpAnalyzer` | class | FDW072: a result is passed up behind `x.IsFailure` (an if or a conditional whose other path goes on without it, or a selector `r => r.IsFailure` whose pick is passed up); once a cancel is not a failure (FDW-6067) it skips the pass-up. The fix is `!x.IsSuccess`. |
| `CancelRebuiltAsFailureAnalyzer` | class | FDW074: a new `Failure` is built in a branch a cancel of a checked result can reach (`if (!x.IsSuccess) return Failure(...)`), turning the cancel into a failure. The fix puts the cancel pass-up guard first. |
| `CancelTakenAsSuccessAnalyzer` | class | FDW075: a `Success` is built where a cancel of a checked result can arrive (`x.IsFailure ? Failure(..) : Success()`), an arm a cancel takes while the other passes x up (`x.IsFailure || skip ? x : Act()`), or an exit a cancel skips lets it down the success path (`if (x.IsFailure) { ...return; } Act();`), turning the cancel into a success; the fix is the cancel pass-up guard first (FDW-7885). |
| `BufferedInterfaceAnalyzer` | class | FDW084 and FDW085 (FDW-9639): a member of a [Buffered] interface that answers its caller is refused unless it is [Inline]; [Buffered] on an interface marked [MustStayInline] is refused. |
| `BrokenResultChainAnalyzer` | class | Analyzer that detects when a new failure is made by extracting properties from an existing… |
| `DefaultResultAnalyzer` | class | FDW078 (FDW-8211): a default `Result`, `Result<T>`, `Unsuccessful` or other union with the case `Failure`, which holds no case, so a switch over it throws. It reports `default`, `new` with no argument, and a private field or get-only auto-property that is never assigned in its type. It leaves the nullable types alone. It does not see the elements of a new array, a generic method that returns `default(T)`, a member only some constructors assign, or a default of a struct that holds a result. An error by default, with no code fix. |
| `DirectLoggerCallAnalyzer` | class | Analyzer that warns against direct ILogger calls outside of MessageLogging static classes. Fdw… |
| `ExceptionNotPropagatedAnalyzer` | class | Analyzer that detects catch blocks in methods returning a result where the caught exception's… |
| `LogOwnerAnalyzer` | class | FDW087 and FDW088 (FDW-9710): a Log class is generic over the class that logs through it. FDW087 reports a `[MessageLogging]` method whose logger is not `ILogger<T>` of the Log class's own type parameter. FDW088 reports a call with `object`, `dynamic` or an interface as the owner, which would take the logger of any class. Both ship disabled until the Log classes are generic. |
| `ManualGenericMessageAnalyzer` | class | Analyzer that warns against manually creating GenericMessage instances in production code. Fdw… |
| `NoneAnsweredAsSuccessAnalyzer` | class | FDW086 (FDW-8859): a method answers `x.WithoutValue()` in the branch where x gave no value (`if (!x.HasSucceeded(out var v)) return x.WithoutValue();`, `x.IsSuccess ? ... : x.WithoutValue()`). That makes a None a success, so the method says that its work is done; `x.PassUp()` answers a failure. A branch that leaves a None out (`IsFailure`, `IsCancelled`) is not reported, nor is a result handed to another method. An error by default; no code fix. |
| `NullSuccessValueAnalyzer` | class | FDW079 (FDW-8211): `Result<T>.Succeeded` given a value that may be null. A success always has a value, so a value that is deliberately absent is a None, made with `NoValue`. It reports the null literal, a `default` of a reference type or of a nullable value type, and a value that the nullable analysis says may be null where it is given, so a value checked for null first is not reported. It does not see a variable where nullable analysis is off, or a value forced with `!`. An error by default; no code fix (the move to the unions, FDW-8212, rewrites to `NoValue`). |
| `RefusedResultFactoryUseAnalyzer` | class | FDW069: a result factory use Fdw.Results refuses (Failure.From or Chain of a number below 20000, Succeeded of 10010, Cancelled.From of any other code). |
| `SwallowedExceptionAnalyzer` | class | Analyzer that detects catch clauses where the caught exception is lost. Emits two related diagnostics:… |
| `UncheckedResultAnalyzer` | class | Analyzer that warns when a result is not checked for success or failure. Fdw convention:… |
| `UnhandledFailurePathAnalyzer` | class | Analyzer that warns when a result is checked for success but the failure path is silently… |
| `UnionValueReadAnalyzer` | class | FDW082 (FDW-8772): `Value` read on a `Result`, `Result<T>`, `Unsuccessful` or other union with the case `Failure`. On a union, `Value` is the case held (Success, None, Failure, Cancelled), not the payload, so a 1.x `r.Value is { } v` or `r.Value is null` still compiles and reads the case. It reports `r.Value`, `r?.Value` and a `{ Value: ... }` pattern, outside Fdw.Results, Fdw.Abstractions and the body of the union itself; a `nameof` is not a read. An error by default. Its code fix is `UnionValueReadCodeFixProvider` (Fdw.CodeFixes): a read on a `Result<T>` variable that a success check, or a test's `ShouldBeTrue()`/`Assert.True` of it, guards moves to `HasSucceeded(out var value)`; any other read is left for a person, where a pattern on the case gives its members. |

## Installation

```bash
dotnet add package Fdw.Analyzers --prerelease
```

---

Part of **[FractalDataWorks](https://github.com/CyberdyneDevelopment/FractalDataWorks)** `1.0.0-rc.1`. Licensed under Apache-2.0.

<!-- generated from source at 4d75c3fab on 2026-08-04 by a script that is not kept; edit by hand, nothing regenerates it -->
