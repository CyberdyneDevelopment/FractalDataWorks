# Fdw.CodeFixes

Code fixes for the core FDW analyzers.

Roslyn code-fix providers for the matching analyzer package. Not packable — these fixes are available in this repository's IDE and build, not to consumers.

## Fixes

| Type | Kind | Purpose |
|---|---|---|
| `AsyncSuffixCodeFixProvider` | class | Code fix provider that removes the 'Async' suffix from method names and updates all references. |
| `CancelSkipsPassUpCodeFixProvider` | class | FDW072: rewrites a guard or selector `x.IsFailure` that decides a result is passed up to `!x.IsSuccess` (Fix All), and puts a FailureReason() or FailureResultCode() read in the branch behind its own `if (x.IsFailure)`. |
| `UnionValueReadCodeFixProvider` | class | FDW082 (FDW-8772): a `Value` read on a union `Result<T>` variable that a success check guards moves with the check (`ValueReadMove`): the check to `x.HasSucceeded(out var v)`, each read it guards to `v`. A test's `x.IsSuccess.ShouldBeTrue();` or `Assert.True(x.IsSuccess);`, as a statement of its own, guards the reads after it in its block, and an `x.IsFailure` no cancel reaches is the check where there is no `IsSuccess` one (written `!x.HasSucceeded(out var v)`). In a test project (one that compiles `tests/Shared/ResultShouldExtensions.cs`), a read no check guards becomes `x.ShouldHaveSucceeded()`, which asserts the success (`TestValueRead`), unless it expects no success (`is null`, `== null`, `ShouldBeNull()`). A variable checked more than once moves on the last check before its reads that is always evaluated (`Latest`), and the others stay `x.IsSuccess`. Elsewhere a read no check guards, one an `IsFailure` a cancel can pass guards, a reassigned variable, a `Value` read off a call, and a `Value` on `Result` or `Unsuccessful` stay reported. |
| `ResultCovarianceCodeFixProvider` | class | FDW-8212: a `Result<T>` where a `Result` is wanted, and a `Result<D>` where a `Result<B>` is wanted, is a compile error (CS0029, CS1503, CS1662); a port from 1.x meets these by the hundred. It writes `.WithoutValue()` for the first and `.As<D, B>()` for the second where D converts to B by reference; any other such error has no fix and stays for a person. |
| `BrokenResultChainCodeFixProvider` | class | FDW015: a `Failure.From(...)` made from another result's messages, code, details or reason becomes that result passed up (`x`, `x.PassUp<T>()` or `x.WithoutValue()`). |
| `ExceptionNotPropagatedCodeFixProvider` | class | FDW014: a catch block that only logs returns `Failure.From(<the logging call>)`; a `Succeeded(value)` with no message gets the logged one. |
| `UncheckedResultCodeFixProvider` | class | FDW012: a result nobody reads is kept in a variable, checked, and its failure or cancel passed up. |
| `UnhandledFailurePathCodeFixProvider` | class | FDW013: a success check gets an `else if (x.IsFailure \|\| x.IsCancelled)` that passes the result up. |

## Installation

```bash
dotnet add package Fdw.CodeFixes --prerelease
```

---

Part of **[FractalDataWorks](https://github.com/CyberdyneDevelopment/FractalDataWorks)** `1.0.0-rc.1`. Licensed under Apache-2.0.

<!-- generated from source at 4d75c3fab on 2026-08-04 by a script that is not kept; edit by hand, nothing regenerates it -->
