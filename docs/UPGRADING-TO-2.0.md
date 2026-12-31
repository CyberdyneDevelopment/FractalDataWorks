# Upgrading to FDW 2.0

FDW 2.0 deletes `IGenericResult`, `IGenericResult<T>`, `GenericResult` and `GenericResult<T>`. An operation returns `Result` or
`Result<T>` instead. This guide moves a 1.x project to them by hand, in the order the work is done.

There is no tool that does the move for you. The compiler finds every use of a deleted type. The package `Fdw.Analyzers` finds most
of the code that still compiles and now means something else, so add it before you start (step 1).

The other breaking changes of 2.0 are in the [changelog](../CHANGELOG.md), under *Breaking*, on the lines that start with **2.0**.

**Contents**

1. [Set up the build](#1-set-up-the-build)
2. [Learn the new types](#2-learn-the-new-types)
3. [Replace each old member](#3-replace-each-old-member)
4. [Rewrite the common shapes](#4-rewrite-the-common-shapes)
5. [Treat a cancel as a cancel](#5-treat-a-cancel-as-a-cancel)
6. [Look for code that compiles and is wrong](#6-look-for-code-that-compiles-and-is-wrong)
7. [Answer over HTTP](#7-answer-over-http)
8. [Move the tests](#8-move-the-tests)
9. [Check codes and numbers you match on](#9-check-codes-and-numbers-you-match-on)
10. [Give each logger its owner](#10-give-each-logger-its-owner)
11. [Remove the workspace links that 1.x left behind](#11-remove-the-workspace-links-that-1x-left-behind)
12. [Give the readers of data sets their permissions](#12-give-the-readers-of-data-sets-their-permissions)
13. [Remove what 2.0 no longer has](#13-remove-what-20-no-longer-has)
14. [State the datum types a read returns](#14-state-the-datum-types-a-read-returns)
15. [State the physical value of every data path](#15-state-the-physical-value-of-every-data-path)
16. [State the key of each field marked as key](#16-state-the-key-of-each-field-marked-as-key)
17. [Turn on the pipelines that are to keep running](#17-turn-on-the-pipelines-that-are-to-keep-running)
18. [Clear the error texts that earlier versions recorded](#18-clear-the-error-texts-that-earlier-versions-recorded)
19. [Pipelines: whose rights a save uses, and who may change them](#19-pipelines-whose-rights-a-save-uses-and-who-may-change-them)
20. [Check that the move is whole](#20-check-that-the-move-is-whole)

## 1. Set up the build

The new types are C# unions, so build with the .NET 11 SDK and the preview language version. An older compiler can call their members, but
it cannot turn a `Failure` into a result or match a case in a pattern, and this guide uses both.

**2.0.0 targets .NET 11 only (FDW-5470).** Set every project that uses an FDW package to `net11.0`; no package has a `net10.0` build. The
packages that build for `netstandard2.0` still do.

### Frameworks of the packages

| Packages | Framework |
|---|---|
| Every package whose name ends in `Abstractions` | `netstandard2.0` only |
| `Fdw.Unions`, `Fdw.Results` | `netstandard2.0` and `net11.0` |
| The other libraries that built for `netstandard2.0` in 1.x | `netstandard2.0` |
| Everything else | `net11.0` |

`Fdw.Schema.Clients.Abstractions` no longer references `Fdw.Services.Data.Clients.Models`. If you used its other types through that package,
reference it yourself.

You do not reference `Fdw.Unions` yourself: it arrives with `Fdw.Abstractions`, and so with every package that brings that one.

### `Abstractions` packages reference only `Abstractions` packages

`Fdw.Results`, `Fdw.Collections`, `Fdw.Messages` and `Fdw.Unions` are the references left. A package that reached one of these through an
`Abstractions` package references it itself:

| If you used | Reference |
|---|---|
| the row-level security scripts, through `Fdw.Data.Abstractions` or `Fdw.Schema.Abstractions` alone | `Fdw.Services.Multitenancy.Database` (`Fdw.Data`, `Fdw.Schema.Ddl` and each other package that ships tables bring it) |
| the tables `data.DataClassification` or `data.DatumType` in a database project, from `Fdw.Data.Abstractions` or `Fdw.Schema.Abstractions` | `Fdw.Data`. No `Abstractions` package ships a table now. The table and policy names do not change |
| `Fdw.Schema.Ddl` types, through `Fdw.Services.Connections.Abstractions` | `Fdw.Schema.Ddl` |
| password or token hashing, through `Fdw.Services.Authentication.Abstractions` | `Fdw.Security.Hashing`. The packages it brought no longer arrive either: reference `Microsoft.Extensions.Identity.Core`, `Microsoft.Extensions.Logging` or `Microsoft.Extensions.DependencyInjection` if your code uses it (an `IServiceCollection` with no `BuildServiceProvider` is this) |
| pipeline client models, through `Fdw.UI.Lineage.Clients.Abstractions` | `Fdw.UI.Pipelines.Clients.Models` |

### Types that change package

Namespaces do not change, so your `using` lines stay.

| Types | From | To |
|---|---|---|
| `IUnion`, `UnionAttribute` (`System.Runtime.CompilerServices`) | `Fdw.Abstractions` | `Fdw.Unions` |
| `IDdlGenerator`, `IDdlCommand`, `IDdlCommandType`, `DdlCommandTypeBase`, `DdlGenerationOptions` | `Fdw.Schema.Ddl` (which forwards them) | `Fdw.Schema.Abstractions` |
| `Point` | `Fdw.UI.Pipelines.Clients.Models` (which forwards it) | `Fdw.UI.Abstractions` |
| `ISqlWorkspace` | `Fdw.Sql.Workspace` | `Fdw.Sql.Commands.Abstractions` |
| `ColumnSchemaPayload`, `DataPreviewRequestPayload`, `DataPreviewResponsePayload`, `DataSetFilterConditionPayload` | `Fdw.Services.Data.Clients.Models` (which forwards them) | `Fdw.Web.Clients.Abstractions` |
| `FixedWidthStreamRowSource`, `FixedWidthStreamRowWriter` | `Fdw.Data.RowSources.FixedWidth.Abstractions` | `Fdw.Data.RowSources.FixedWidth` |

### Changed contracts

- `ISchemaImporter.Import` returns `IImplementationConfiguration`. An importer derives from `SchemaImporterBase<TConfig, TDataStore>`; write
  `DataStoreImplementationConfiguration` for `TDataStore` to keep what 1.x returned.
- `FixedWidthField.Padding` is an `IFixedWidthPadding`: write `FixedWidthPaddings.Left` or `FixedWidthPaddings.Right` where you wrote
  RecordParser's `Padding.Left` or `Padding.Right`.

`global.json`:

```json
{
  "sdk": {
    "version": "11.0.100",
    "rollForward": "latestFeature",
    "allowPrerelease": false
  }
}
```

`Directory.Build.props`:

```xml
<LangVersion>preview</LangVersion>
```

`Directory.Packages.props`, with central package management:

```xml
<GlobalPackageReference Include="Fdw.Analyzers" Version="$(FdwVersion)" />
```

If that file pins `Microsoft.Build.Framework` or `Microsoft.NET.StringTools`, as a host with the Roslyn workspace connection does, move both to
18.7.1. FDW's Roslyn packages require it, and with an older pin the restore can stop with NU1605.

Change the build images too. A Dockerfile that builds the project uses the `sdk:11.0` image.

Then turn the result rules on in `.editorconfig`. The lines must stand under a `[*.cs]` header; the compiler ignores them above one.

```ini
[*.cs]
dotnet_diagnostic.FDW069.severity = error    # A failure built from a number below 20000
dotnet_diagnostic.FDW070.severity = error    # A check of a result lets a cancel through
dotnet_diagnostic.FDW072.severity = error    # A result is passed up behind IsFailure, which skips a cancel
dotnet_diagnostic.FDW074.severity = error    # A new failure is built where a cancel can arrive
dotnet_diagnostic.FDW075.severity = error    # A success is built where a cancel can arrive
dotnet_diagnostic.FDW076.severity = error    # A member marked [AnswersNoCancel] can return a cancel
dotnet_diagnostic.FDW078.severity = error    # A default result, which holds no case
dotnet_diagnostic.FDW079.severity = error    # A success given a value that may be null
dotnet_diagnostic.FDW082.severity = error    # Value read on a result, which is the case and not the payload
dotnet_diagnostic.FDW086.severity = error    # A missing value answered as a success through WithoutValue()
dotnet_diagnostic.FDW087.severity = error    # A log method that does not take its owner's logger (step 10)
dotnet_diagnostic.FDW088.severity = error    # A Log class whose owner is object or an interface (step 10)
```

FDW078, FDW079, FDW082 and FDW086 are errors without these lines. The other eight are off until you turn them on.

The package also holds FDW's own style rules, some of them warnings by default (FDW001 on the `Async` suffix, FDW003 on direct logger
calls, and others). Set the ones you do not follow to `none`, so the result rules are not lost among them. The README of
`Fdw.Analyzers` lists every rule.

Expect new FDW003 warnings. Before 2.0 the rule missed `logger.LogWarning(...)` and the other five extension methods, and every call
written `logger?.`. It reports them now, in code you did not change.

## 2. Learn the new types

Both types are in the package `Fdw.Abstractions`, namespace `Fdw.Results`. A result holds exactly one case.

| Case | Meaning | `Result` | `Result<T>` |
|---|---|---|---|
| `Success`, `Success<T>` | It worked. A `Success<T>` always has a value; it is never null. | yes | yes |
| `None` | It worked, and there is no value: the row does not exist. | no | yes |
| `Failure` | It did not work, and the messages say why. | yes | yes |
| `Cancelled` | The caller stopped it. | yes | yes |

Each case has one check, and at most one check is true:

| | `IsSuccess` | `IsNone` | `IsFailure` | `IsCancelled` |
|---|---|---|---|---|
| a success | true | false | false | false |
| a None | **false** | true | **false** | false |
| a failure | false | false | true | false |
| a cancel | false | false | **false** | true |

On 1.x, `!IsSuccess` and `IsFailure` were the same question. On 2.0 they are not. Most mistakes in a move come from this table.

A case converts to a result by itself, so a method that returns `Result<T>` can `return Failure.From(message);`.

`Unsuccessful` is a third type: a failure or a cancel. Some factories and `RootCause` return it. Call `ToResult()` or `ToResult<T>()` to
return it from a method.

## 3. Replace each old member

| 1.x | 2.0 |
|---|---|
| `IGenericResult`, `IGenericResult<T>` | `Result`, `Result<T>` |
| `GenericResult.Success()` | `Result.Succeeded()` |
| `GenericResult<T>.Success(value)` | `Result<T>.Succeeded(value)` |
| `GenericResult<T>.Success(null)` or `Success(default!)` | `Result<T>.NoValue()` |
| `GenericResult.Failure(message)`, `GenericResult<T>.Failure(message)` | `Failure.From(message)` |
| `GenericResult.Failure(first, second)` | `Failure.From([first, second])` |
| `GenericResult.Failure(code, logger, details)` | `Failure.From(code, logger, details)` |
| a failure made because the caller cancelled (1.x had no cancel) | `Cancelled.From(...)`, see [step 5](#5-treat-a-cancel-as-a-cancel) |
| `GenericResult.Combine(results)` | `Failure.Combine(results)` |
| `GenericResult.Caused(result, message)` | `result.Caused(message)` |
| `GenericResult.Chain(code, result, logger, details)` | `result.Chain(code, logger, details)` |
| `GenericResult.WithDetails(result, details)` | `result.WithDetails(details)` |
| `result.ToNewResult<T>()` | `result.PassUp<T>()` |
| a `Result<T>` returned where `Result` is declared, after it gave no value | `result.PassUp()` |
| a `Result<T>` returned where `Result` is declared, when the work is finished | `result.WithoutValue()` |
| a result of a class returned as a result of its interface | `result.As<Foo, IFoo>()` |
| `result.Value` | `result.HasSucceeded(out var value)` |
| `validation.ToGenericResult()` | `validation.ToResult()` |

Notes:

- `Map`, `Match`, `IsEmpty` and `Error` have no replacement. Use `HasSucceeded`, a pattern on the case, or `FailureReason()`.
- A success or a failure cannot be made from a text. Give `Failure.From` a message from a `[MessageLogging]` method, or a result code.
- `Failure.From(code, details)` writes no log line. `Failure.From(code, logger, details)` does.
- `Caused` adds a message and keeps the code. `Chain` puts a new code over the old one. Both keep a cancel a cancel.
- `Cancelled.From()` and `Cancelled.From(message)` return a cancel. `Cancelled.From(code)` returns an `Unsuccessful`, because a code other
  than the cancelled one (10010) is refused with a failure. Add `.ToResult()`.
- `FailureReason()`, `NoValueReason()`, `FailureMessages()`, `FailureResultCode()`, `ResultCode()`, `Messages`, `Code`, `CodeChain` and
  `Details` keep their spelling and now read the unions.

## 4. Rewrite the common shapes

The samples marked **1.x** and **2.0** are from the move of `reference-servicetypes`, shortened. A sample marked **2.0** only shows a shape
that has no 1.x counterpart.

### Read a value, or pass the problem up

```csharp
// 1.x
var key = await ReadKey(configuration, cancellationToken).ConfigureAwait(false);
if (!key.IsSuccess)
    return key.ToNewResult<IAnthropicClient>();

return GenericResult<IAnthropicClient>.Success(Build(key.Value!));
```

```csharp
// 2.0
var key = await ReadKey(configuration, cancellationToken).ConfigureAwait(false);
if (!key.HasSucceeded(out var keyValue))
    return key.PassUp<IAnthropicClient>();

return Result<IAnthropicClient>.Succeeded(Build(keyValue!));
```

`PassUp` hands a failure, a cancel or a None on as it is. Never call it on a success: it answers the failure `RESULTS-91010`.

In a method that answers `Result`, write `PassUp()`. A `Result` has no None, so a None becomes a failure there: it keeps its messages, and the
failure `RESULTS-90002` (a value is missing) is added.

```csharp
// 2.0
var owners = await _ownership.Owners(store.Id, cancellationToken).ConfigureAwait(false);
if (!owners.HasSucceeded(out var found) || found is null)
    return owners.PassUp();
```

`WithoutValue()` answers a success for a None. Use it only for finished work, where the value does not matter. Where a None means that there is
nothing to do, check `IsNone` first and answer a success yourself.

### Return a failure

```csharp
// 1.x
return GenericResult<IAnthropicClient>.Failure(LanguageModelLog.ModelNotConfigured(_logger, configuration.Name));
```

```csharp
// 2.0
return Failure.From(LanguageModelLog.ModelNotConfigured(_logger, configuration.Name));
```

In a conditional, let one arm state the result type. The other arm converts to it:

```csharp
// 2.0
return string.IsNullOrWhiteSpace(text)
    ? Failure.From(AnthropicLanguageModelLog.ApiKeyEmpty(_logger, configuration.Name, secretName))
    : Result<string>.Succeeded(text);
```

### Add your message to a failure you received

```csharp
// 1.x
if (!secret.IsSuccess)
    return GenericResult.Caused(secret, LanguageModelLog.SecretNotFound(_logger, configuration.Name, secretManagerName, secretName))
        .ToNewResult<string>();
```

```csharp
// 2.0
if (!secret.HasSucceeded(out var secretValue))
    return secret.Caused(LanguageModelLog.SecretNotFound(_logger, configuration.Name, secretManagerName, secretName))
        .PassUp<string>();
```

### End a failure on purpose

Some failures have no caller to go to, because the answer is already decided: a rollback that fails after the failure it follows, or a record made
after the work is done. End it with its log line. FDW064 takes this as dealt with, and does not take a log line alone.

```csharp
// 2.0
var rolledBack = await transaction.Rollback(cancellationToken).ConfigureAwait(false);
rolledBack.LogAndEnd(reason => OrderLog<OrderService>.RollbackFailed(_logger, reason.Message));
```

Where only an exception can reach the caller, such as a factory the container calls, throw `new UnsuccessfulResultException(result)`.
An authentication handler does the same without a throw: `AuthenticateResult.Fail(new UnsuccessfulResultException(result))`. The text goes to the log and
not to the client.

### Answer when two things failed

```csharp
// 2.0
return recorded.IsSuccess
    ? ended.Caused(OrderLog.SignInsNotEnded(_logger, id))
    : Failure.Combine([ended, recorded.Caused(OrderLog.SignInsNotEndedNorRecorded(_logger, id))]);
```

The first failure decides the status and the code. Collect the failures of a loop in a list and combine them in the same way. When a cause must not decide the
status, because the caller sent nothing wrong, put a result code of your own over it: `failed.Chain(MyResultCodes.ByName("StoredDetailUnreadable"), _logger)`.

### Answer with text

A console command or an MCP tool answers text, so it has no result to pass up. Give the whole result to one method that writes the answer:

```csharp
// 2.0
return Answer(await _orders.Get(id, cancellationToken).ConfigureAwait(false), order => Describe(order));

private static string Answer<T>(Result<T> result, Func<T, string> describe)
    where T : class
    => result.HasSucceeded(out var value) && value is not null ? describe(value) : Refused(result.CurrentMessage);
```

When the work is done and only a step beside it failed, answer the success with the failure's messages: `Result<Order>.Succeeded(order, [.. notRecorded.Messages])`.

### Implement or override a member that now returns a result

These members returned a plain value or a plain task, and had no way to say that a read failed (FDW-10708).

| Member | Returns |
|---|---|
| `IConfigurationContainerLookup.All()`, `ByCategory()` | `Result<IReadOnlyList<IDataContainer>>` |
| `MapRootTypes`, `MapTypes` of the configuration type endpoint bases | `Result<List<ConfigurationTypeSummaryDto>>` |
| `MapCategories` | `Result<List<string>>` |
| `FindConfigurationType` | `Result<ConfigurationTypeDetailDto?>`; `NoValue()` when it is not there |
| `TransformationKindBase.AddValueTypes` | `Task<Result>` |

An `IQueryRefusals` of your own adds `Invalid<T>(string reason, Result cause)`. Keep the cause: `cause.Chain(yourCode, logger, details).PassUp<T>()`.

### Override the answer of a trigger endpoint

`SendTriggerResponse` takes what went wrong after the execution was created (FDW-10710). Show the texts written for a client in `Warnings`:

```csharp
// 2.0
protected override Task SendTriggerResponse(
    IExecutionItem execution, string correlationId, IReadOnlyList<IGenericMessage> problems, CancellationToken ct)
```

`ApiEndpointRegistration.ResolveEndpoint` returns `Result<string>`. A None is what null was: nothing declares an endpoint.

### Answer "nothing there"

```csharp
// 1.x
return GenericResult<T>.Success(default!);
```

```csharp
// 2.0
return Result<T>.NoValue();
```

### Tell "nothing there" from "it failed"

`HasSucceeded` answers **true** with a null value for a None, where `T` can hold null. Code that checked `Value is null` after a success
therefore keeps working:

```csharp
// 2.0
if (!result.HasSucceeded(out var theme))
    return result.PassUp<ThemeConfiguration>();

if (theme is null)
    return Failure.From(UIThemesAnswerLog.UpdateThemeNotFound(_logger));
```

Where `T` cannot hold null (`int`, `Guid`, `bool`), a None answers **false**, because its default could be a real value. Check `IsNone`
there, or use `WhenAbsent` from `Fdw.Services.Abstractions`, which replaces a None and leaves every other case alone:

```csharp
// 2.0
return read.WhenAbsent(() => Failure.From(UIThemesAnswerLog.UpdateThemeNotFound(_logger)));
```

Do not check both in one condition. FDW064 reports `if (!read.HasSucceeded(out var theme) || theme is null)` where the branch does not use `read`,
because a store that is down is then answered as "not found". `Caused` on a None is no way out: it makes the failure `MissingValue`, which answers 500.

Some reads answer "not there" with a failure whose number is from 30000 to 39999, and not with a None. `NoValueWhenMissing()` from `Fdw.Results`
makes a None of it, and keeps every other result:

```csharp
// 2.0
var read = (await _tags.Get(name, ct).ConfigureAwait(false)).NoValueWhenMissing();
if (!read.HasSucceeded(out var tag))
    return read.PassUp<TagResponse>();

if (tag is null)
    return Failure.From(TagLog.TagNotFound(_logger, name));
```

### Read a list

A list read through a connection or the data gateway that finds nothing answers a success with an empty list, never a None. Delete the
`?? []` and the `IsNone` branch after one. Where that branch meant "not found", check for an empty list.

### Return a class where an interface is declared

`IGenericResult<out T>` was covariant: a method could return a result of `Foo` as a result of `IFoo`. A union is a struct and is not. State
the interface where you make the result, or convert one you received:

```csharp
// 2.0
return Result<IFoo>.Succeeded(foo);
return result.As<Foo, IFoo>();
```

### Read the case itself

Use a pattern when you want what only one case has:

```csharp
// 2.0
var status = result switch
{
    Success<Order> success => Describe(success.Value),
    None => "no order",
    Failure failure => failure.CurrentMessage,
    Cancelled => "stopped",
};
```

The compiler warns (CS8509) when a switch leaves a case out. Keep that warning on, and do not add a `_` arm: it hides the case you forgot.

### Read what an `Evaluate` answers

A pipeline's `Evaluate` answers a union of its own, `Evaluated<T>`. A rule that is not met is a case you must handle, not a list you can forget to read:

```csharp
// 1.x
var evaluated = await pipeline.Evaluate(options, cancellationToken);
if (evaluated.IsFailure) { return Report(evaluated); }
if (evaluated.Value.Fired.Count > 0) { Warn(evaluated.Value.Fired); }
Use(evaluated.Value.Value);

// 2.0
switch (await pipeline.Evaluate(options, cancellationToken))
{
    case Met<IEtlPipelineExecutionResult> met: Use(met.Value); break;
    case Unmet<IEtlPipelineExecutionResult> unmet: Warn(unmet.Fired); Use(unmet.Value); break;
    case Failure failure: return Report(failure);
    case Cancelled cancelled: return cancelled;
}
```

- `Met<T>` still has `NotMeasured` and `NotJudged`: no rule fired, but not every rule may have been judged.
- A component's `Evaluate` answers `Evaluated`, the same cases without a value.
- A failure has what the evaluations came to in its details, as before: `EvaluatedFailures.FindingsOf(failure)`.
- `ToResult()` gives what `Execute` would have answered. An unmet rule is a success there.
- A class that implements `IPipeline<TIn, TOut>` makes its answer with `Evaluated<TOut>.Of(ran, findings)`.

### Give a token to outbound calls

`IAccessTokenProvider.GetAccessToken` returns a result. In 1.x a provider answered null for "no token" and for "the token could not be obtained", and the
request went out without a token in both cases:

```csharp
// 1.x
public async Task<string?> GetAccessToken(CancellationToken ct = default)
{
    var issued = await _issuer.Issue(_request, ct).ConfigureAwait(false);
    return issued.IsSuccess ? issued.Value!.AccessToken : null;
}
```

```csharp
// 2.0
public async Task<Result<string>> GetAccessToken(CancellationToken ct = default)
{
    if (_request is null)
        return Result<string>.NoValue();   // no token configured: the request is sent without one

    var issued = await _issuer.Issue(_request, ct).ConfigureAwait(false);
    return issued.HasSucceeded(out var token) && token is not null
        ? Result<string>.Succeeded(token.AccessToken)
        : issued.PassUp().PassUp<string>();   // not obtained: the request is not sent
}
```

An API client made from `ApiClientBase` answers with the token's own failure. Code that uses the `HttpClient` itself gets an
`AccessTokenNotObtainedException`, which is an `HttpRequestException`: read the failure with `RequestNotSentException.RefusalIn(exception)`.

### Read a setting

Every member that reads a setting is awaited. The forms of `IEffectiveSettingsProvider.Read<T>`, `InstanceDefault.Resolve`, `PaginationQuery.Parse`
and the others that blocked a thread are gone; the awaited member has the same spelling and takes the caller's token last:

```csharp
// 1.x
var read = settings.Read<int>("MaxRows", tenantId);
```

```csharp
// 2.0
var read = await settings.Read<int>("MaxRows", tenantId, cancellationToken: cancellationToken).ConfigureAwait(false);
```

Code that cannot await, such as a constructor, a singleton factory or a host's Initialize, reads its settings in the `StartAsync` of a hosted
service and keeps them. A web host starts its server last, so the settings are there before the first request, and an exception from
`StartAsync` stops the host from starting. The framework's WebMCP hosting now works this way: a wrong WebMcp row gives its failure when the
host starts, as a `WebMcpStartRefusedException`, and no longer as the result of Initialize. The operations services do the same for the settings
that widen what callers reach, with an `OperationsStartRefusedException`.

If you implement `IEffectiveSettingsProvider`, in a test for example, delete the synchronous `Read<T>` and keep the one that returns a `Task`.

### Start a host's work from a result

`OperationsStartRefusedException` and `PipelineStartRefusedException` take the result that refused the start, not its messages:

```csharp
// 1.x
throw new PipelineStartRefusedException(nameof(MyService), opened.Messages);
```

```csharp
// 2.0
throw new PipelineStartRefusedException(nameof(MyService), opened);
```

### Record the end of an orchestration node

If you implement or call `IOrchestrationNodeRecords`, `ChildEnded` and `RootEnded` take the outcome of the run as a `Result`, not the state it
ended in. The record keeps the reason of a failure:

```csharp
// 2.0
await records.ChildEnded(childItemId, outcome, cancellationToken).ConfigureAwait(false);
```

## 5. Treat a cancel as a cancel

On 2.0 a cancel is not a failure. This has two halves.

**Where you catch.** Ask the caller's token, not the type of the exception. A client's own time limit also throws a cancel exception, and
that is a failure:

```csharp
// 1.x
catch (TaskCanceledException ex) when (ex.CancellationToken != cancellationToken)
{
    LogRequestTimeout(Logger, ex);
    return GenericResult.Failure(HttpResultCodes.ByName("RequestTimeout"), Logger);
}
catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
{
    return GenericResult.Failure(HttpResultCodes.ByName("RequestCancelled"), Logger);
}
```

```csharp
// 2.0
catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
{
    return Cancelled.From(HttpResultCodes.ByName("RequestCancelled")).ToResult();
}
catch (TaskCanceledException ex)
{
    LogRequestTimeout(Logger, ex);
    return Failure.From(HttpResultCodes.ByName("RequestTimeout"), Logger);
}
```

Put the cancel first. `TaskCanceledException` is an `OperationCanceledException`, so the order decides which catch runs.

**Where you check.** `if (result.IsFailure) return …;` lets a cancel fall through to the code for a success. Ask for the success instead:

```csharp
// 1.x: the check after each phase of a host's start
if (!result.IsFailure)
    return false;
```

```csharp
// 2.0: only a success lets the host go on
if (result.IsSuccess)
    return false;
```

Keep `IsFailure` where you mean a failure only: a retry, a failure count, an alert. A cancel should start none of them.

`FailureMessages()` is empty for a cancel. Code that logs a problem by walking that list logs nothing for one, so log the cancel itself
when someone has to know.

**What must finish after a cancel.** Work that closes something, such as undoing a half-made change or writing the end of a run, uses
`CancellationToken.None`. With the cancelled token it stops before it starts.

### Pass a token to the calls that gained one

An override or implementation of yours adds the parameter, or it no longer compiles:

| Type | Member |
|---|---|
| `IScreen`, `ScreenBase` | `Show(CancellationToken cancellationToken = default)` |
| `TUIComponent<TSelf, TModel>`, `RazorConsoleComponent<TModel>` | `Prompt(IAnsiConsole console, CancellationToken cancellationToken = default)` |
| `RealTimeHubBase<TClient>` | `OnJoin(CancellationToken cancellationToken = default)` |
| `IAuthExpirationNotifier` | `NotifySessionExpired(CancellationToken cancellationToken = default)` |

A mock setup of one of these states the token, for example `Setup(n => n.NotifySessionExpired(It.IsAny<CancellationToken>()))`.

These also take a token now. Pass the one you have:

- `ManagementApp.Run` and `CollectionPromptHelper.PromptCollection`
- `RealTimeHubBase.JoinScope` and `JoinAuthenticatedUserScope`
- `TdsResponse.Flush` and `Complete`; `response.ConnectionToken` is the connection's own
- `FlowBatchWriter.Add` and `Flush`; its constructor no longer takes one

Change these too:

| Member | In 2.0 |
|---|---|
| `IJavaScriptInterop.Invoke` and `InvokeVoid` | the token comes before the arguments and is required: `Invoke<T>(identifier, cancellationToken, args)` |
| `SignalRBroadcaster.BroadcastToGroups` (protected) | the token is required and comes before `groups` |
| `SignalRBroadcaster.BroadcastToGroup` and `BroadcastToAll` (protected) | a last argument, `cancellationToken` |
| `UnmatchedKeysAnswer.Execute` | `readSets` receives the token, and the token follows it |

The pipeline, calculation and schema discovery notifiers now stop waiting for a send when the token is cancelled.

`IGenericService<TCommand>` and `IGenericService<TCommand, TConfiguration>` have no `Execute` without a token.

A cancelled token now stops work that ran to its end in 1.x. `ScriptedCommands.Route` answers a `Cancelled` result and runs nothing.

## 6. Look for code that compiles and is wrong

| Code | What happens on 2.0 | Write | Rule |
|---|---|---|---|
| `result.Value` | It is the *case* as an `object`, not the payload. `result.Value is null` is false for every result that was made. | `HasSucceeded(out var value)` | FDW082 |
| `Result<T>.Succeeded(maybeNull)` | With a null it answers a failure (missing value), not a success. | `NoValue()` when it is null | FDW079 |
| `default(Result<T>)`, `new Result<T>()`, a result field never set | It holds no case. All four checks answer false, and any other read throws `InvalidOperationException`. | a factory | FDW078 |
| `if (result.IsFailure) return …;` then the success path | A cancel takes the success path, and so does a None. | `!result.IsSuccess` or `HasSucceeded` | FDW070, FDW072, FDW075 |
| `if (!result.IsSuccess) return Failure.From(…);` | A cancel becomes a failure. | `result.Caused(…)` or `PassUp` | FDW074 |
| `if (!result.HasSucceeded(out var value)) return result.WithoutValue();` | A None becomes a success: the method says that its work is done, and it stopped. | `result.PassUp()` | FDW086 |
| `if (!result.IsSuccess)` after a read that can find nothing | A None goes to the error path. | check `IsNone` first | none |
| `Failure.From(code)` or `Chain(code)` with a number below 20000 | Numbers below 20000 are not failures. It answers `RESULTS-91009`, and your message is lost. | a code of 20000 or more | FDW069 |
| `result?.IsSuccess`, `IGenericResult? result = null` | A result is a struct. `Result<T>?` is a `Nullable`, and a default one is not null. | `Result<T>?` only where "not read yet" is a real state | none |

Two of these have no rule. Search for them: every `!….IsSuccess` that follows a read of a single row, and every nullable result.

A `Calculator` of a data set field that throws now fails the whole read with `DATAGATEWAY-91003` (FDW-10760). The row was answered without the value
before. If your calculator throws for rows it cannot calculate, handle those rows inside it.

A type option that passes no category, display name, description or configuration key to `TypeOptionBase` now has an empty one (FDW-3499). Your
code compiles as before and shows nothing where it showed `NotCategorized`, the option's name or `Type option: {name}`. Search for `.DisplayName`,
`.Description`, `.Category` and `.ConfigurationKey` on your options, and pass the text in the option's constructor.

The build can now fail with `TC018`, `FDWRG001` or `FDWRG002`, where 1.x left the thing out without a word (FDW-3499). The changelog says what
each one asks for.

A `MessageCollectionBase<T>` with two messages under one id or name now throws when it is filled, and `Empty()` throws unless one message is
named `Empty` (FDW-3478). Four FDW messages have a new numeric `Id`, with the same code: `TokenNullOrEmpty` 2001 to 2005, `TokenRevocationFailed` 2002 to
2006, `CommandExecutionNotSupported` 2004 to 2007, data gateway `ConnectionRetrievalFailed` 1002 to 1003.

An instance collection (`[TypeInstanceCollection]`, `[ServiceTypeInstanceCollection]`) no longer lets a second `Register` replace a factory
(FDW-3494). It throws `InvalidOperationException` for an id or a name it already holds. Your code compiles as before, so search for `Register` calls
on your instance collections that run more than once, such as in a test class or in a second host of one process.

FDW079 sees nothing where nullable analysis is off, or where a `!` forces the value. Search for `Succeeded(` with a `!` in its argument.

`EndpointContainer.Create` takes `bool? flattenNestedObjects` and `string? flattenSeparator` (FDW-6388). Your calls compile as before. To change
what a container gets when it states neither, set the two defaults on the container type option in your host's `Program.cs`, at startup and
before anything builds an endpoint container:

```csharp
if (ContainerTypes.ByName("Endpoint") is EndpointContainerType endpoint)
{
    endpoint.DefaultFlattenNestedObjects = true;
    endpoint.DefaultFlattenSeparator = "_";
}
```

The namespaces are `Fdw.Data.Abstractions` for `ContainerTypes` and `Fdw.Data.Http.Containers` for `EndpointContainerType`. No settings file sets these.

## 7. Answer over HTTP

Endpoints made from FDW's base classes do this already. In an endpoint of your own:

| Result | Answer |
|---|---|
| a success | the value itself. Never write the result to JSON. |
| a None | 404 |
| a failure | `ProblemDetails`, with the status of its code |
| a cancel | 499 |

`ResultHttpStatusMapper.Answer(result, HttpContext)` writes a failure or a cancel. It does not know that a None is a 404: check for the None
yourself, and answer with a not-found message (a number from 30000 to 39999), which gives the caller a 404 and the reason.

A list of services (`DomainServiceProviderBase.Get()`) that leaves a member out carries a `LeftOutListMemberMessage` for it on its success, so a
success of a list can hold messages.

```csharp
// 2.0
if (!result.HasSucceeded(out var order))
{
    await Send.ResultAsync(ResultHttpStatusMapper.Answer(result, HttpContext)).ConfigureAwait(false);
    return;
}

if (order is null)
{
    await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(OrderLog.OrderNotFound(Logger, req.Id)), HttpContext)).ConfigureAwait(false);
    return;
}

await Send.OkAsync(order, ct).ConfigureAwait(false);
```

## 8. Move the tests

```csharp
// 1.x
result.IsSuccess.ShouldBeTrue();
result.Value.ShouldBe("joined-result");
```

```csharp
// 2.0
result.HasSucceeded(out var value).ShouldBeTrue();
value.ShouldBe("joined-result");
```

- **Set up every mocked method that returns a result.** A loose mock used to answer null. It now answers a default result: every check on
  it is false, and any other read throws "A default result holds no case."
- A mock of `Task<Result<T>>` takes a case directly: `.ReturnsAsync(Failure.From(message))`.
- A test that expects `IsFailure` after a cancel now expects `IsCancelled`.
- A test that expects a success with a null value now expects `IsNone`.
- Add a test with a cancelled token for each method that catches a cancel. On 1.x nobody could tell the two apart, so few such tests exist.

## 9. Check codes and numbers you match on

2.0 moved some messages to new numbers, because the number decides the HTTP status, whether a call is retried and whether it counts as a
failure. Search your code, dashboards and alerts for the codes you match on, and compare them with:

- [code-renumbers-FDW-10126.md](code-renumbers-FDW-10126.md): the codes a caller can receive, with the HTTP status before and after.
- `RESULTCODE-RENUMBERING.tsv`, at the root of the repository: one row for each message, with the old and the new number.
- the line **2.0: failure bands and renumbered messages** in the changelog.

The cancelled codes moved below 20000 (FDW-6265):

| Message | 1.x | 2.0 |
|---|---|---|
| `FlowLog.RunCancelled` | `FLOW-20905` | `FLOW-11017` |
| `RoslynResultCodes.CommandExecutionCancelled` | 91000 | 10010 |
| `CommandHandlerLog.CommandCancelled` | 91000 | 12510 |

Two changes of behaviour go with them:

- An operation the caller stopped answers 499, and not the status of a failure. A dashboard that counts failures shows fewer.
- A message below 20000 is a log line or a success. It can no longer be the reason of a failure.

The identity routes answer some failures with another status, because the cause is no longer replaced:

| Route | 1.x | 2.0 |
|---|---|---|
| `POST /users/me/password`, the store failed | 400 | the store's own status |
| `GET /users/{IdOrName}/sign-in-methods`, the external identities could not be read | 200 with an empty list | the read's own status |
| `GET /tenants/{Id}`, the membership check failed | 403 | the check's own status |
| a resumed sign-in whose flow is gone or switched off | 500 | 404 or 409 |

If you override `GetTenantEndpointBase.ValidateTenantAccess`, it now returns `Task<Result<bool>>`: return the failure of your check, and not `false`.

`GET /messages/{Id}` answers a read that failed with the read's own status. In 1.x it answered 404. A message that is not there still answers 404.

The same holds for the verify route of an identity, `GET` of a tag and of a saved session state, and the create and switch routes of a tenant: a
read that failed answers its own status, and not "not found" or "refused".

Approving or denying an agent action that is not there answers `AGENTS-31000`, with `AGENTS-31001` as an added message. In 1.x it answered `AGENTS-31001`.
The status is 404 in both.

## 10. Give each logger its owner

A Log class of FDW 2.0 is generic over the class that logs, and its methods take that class's logger. A call with another class's logger
does not compile, so a line can no longer carry the wrong category.

```csharp
// 1.x
[MessageLoggingTypeCode("ORDERS")]
public static partial class OrderLog
{
    [MessageLogging(EventId = 41001, Level = LogLevel.Warning, Message = "Order {id} is closed")]
    public static partial IGenericMessage Closed(ILogger logger, int id);
}

return Failure.From(OrderLog.Closed(_logger, id));
```

```csharp
// 2.0
[MessageLoggingTypeCode("ORDERS")]
public static partial class OrderLog<T>
{
    [MessageLogging(EventId = 41001, Level = LogLevel.Warning, Message = "Order {id} is closed")]
    public static partial IGenericMessage Closed(ILogger<T> logger, int id);
}

return Failure.From(OrderLog<OrderService>.Closed(_logger, id));
```

You write the owner at each call, because C# does not work out a class's type argument. It is the `T` of the logger you pass, so give each
logger its type first:

| Where the logger is held | Its type |
|---|---|
| A class's field, property or constructor parameter | `ILogger<TheClass>` |
| A base class | `ILogger<TheBase>`. It takes the logger of a derived class, and the lines keep the derived class's category |
| A service on `ServiceBase<TCommand, TConfiguration, TService>` or `ConnectionBase` | the inherited `Logger` is `ILogger<TService>`, the logger of your service, so write `OrderLog<OrderService>.Closed(Logger, id)` |
| An object that one class builds and hands its own logger to | `ILogger<TheBuilder>` |
| A static method that several classes call | give the method a type parameter, `Check<TOwner>(ILogger<TOwner> logger)`. C# works it out from the argument |
| An object that unrelated classes build | `ILogger<TheObject>`. Each builder hands over `logger.ForOwner<TheObject>()` |
| An interface member, or a method that overrides one | leave it `ILogger`. The class that logs writes `OrderLog<TheStep>.Closed(logger.ForOwner<TheStep>(), id)` |
| A static class that logs for itself | a static class cannot be an owner. Use the class whose work it does: a host's static `Program` starts a `WebApplication`, so it writes `StartupLog<WebApplication>` |

`ForOwner<T>()` gives a logger the type `ILogger<T>`. It does not change the category: the lines keep the category of the logger you started
with. Use it only where a logger passes from one class to another. In a class's own code, give the field its type.

- `NullLogger.Instance` has no owner. Write `NullLogger<TheClass>.Instance`.
- `factory.CreateLogger("Orders")` has none either. Write `factory.CreateLogger<TheClass>()`. The category is then the full name of the class,
  so change a log filter that looks for the old text. To keep the old category, write `factory.CreateLogger("Orders").ForOwner<TheClass>()`.
- Do not write `OrderLog<object>` to make a call compile. It takes the logger of any class. FDW088 refuses it.
- A mock of a logger is `Mock<ILogger<TheClass>>`. Write the owner in the matcher too: `It.IsAny<ILogger<TheClass>>()`.
  `It.IsAny<ILogger>().ForOwner<TheClass>()` compiles, and Moq refuses it when the test runs.
- A test that builds a class by reflection, such as FastEndpoints' `Factory.Create<GetOrderEndpoint>(caller, logger)`, passes the logger as an
  object, so the compiler does not check it. `NullLogger.Instance` there ends in a `MissingMethodException`. Pass `NullLogger<GetOrderEndpoint>.Instance`.
- A test that finds Log classes by reflection has to look for the new name. The runtime name of `OrderLog<T>` is ``OrderLog`1``, so a filter on
  names that end in `Log` finds nothing and the test passes without a check.

You can leave your own Log classes as they are and keep FDW087 off; they still work. The FDW methods and constructors that take a logger have
changed, so a call that hands one of them a plain `ILogger` no longer compiles.

## 11. Remove the workspace links that 1.x left behind

In 2.0 a workspace that gives a data set to a user or an organization loses its link to it, and its members no longer read the rows. In 1.x the
link stayed (FDW-11068). The upgrade does not remove those links. Find them in ConfigurationDb, with a login that sees the rows of every tenant:

```sql
WITH Owned AS
(
    SELECT DataSetRowId, OwnerKind, OwnerId FROM data.SimpleDataSetConfiguration    WHERE IsCurrent = 1 AND IsDeleted = 0
    UNION ALL
    SELECT DataSetRowId, OwnerKind, OwnerId FROM data.CompoundDataSetConfiguration  WHERE IsCurrent = 1 AND IsDeleted = 0
    UNION ALL
    SELECT DataSetRowId, OwnerKind, OwnerId FROM data.FederatedDataSetConfiguration WHERE IsCurrent = 1 AND IsDeleted = 0
    UNION ALL
    SELECT DataSetRowId, OwnerKind, OwnerId FROM data.GraphDataSetConfiguration     WHERE IsCurrent = 1 AND IsDeleted = 0
)
SELECT w.[Name] AS Workspace, d.[Name] AS DataSet, o.OwnerKind, o.OwnerId, r.Id AS LinkId, r.TenantId
FROM workspace.WorkspaceResource r
JOIN workspace.Workspace w ON w.Id = r.WorkspaceConfigurationId AND w.IsCurrent = 1 AND w.IsDeleted = 0
JOIN data.DataSet d ON d.Id = r.ResourceId AND d.IsCurrent = 1 AND d.IsDeleted = 0
JOIN Owned o ON o.DataSetRowId = d.RowId
WHERE r.ResourceType = 'DataSet' AND r.Relationship = 'Owns' AND r.IsCurrent = 1 AND r.IsDeleted = 0
  AND o.OwnerKind IN ('User', 'Organization');
```

The query also finds links that are right: a data set made with `owningWorkspace`, or put in the default workspace, has a person as its owner and a
link in that workspace. The two look the same in the tables, so decide for each row whether the members of the workspace should still read the data
set. Remove a link with `DELETE /workspaces/{Workspace}/resources/{LinkId}`, not with SQL.

## 12. Give the readers of data sets their permissions

In 2.0 a read through a data set is refused when the reader may not read one of its containers directly. In 1.x nothing was asked (FDW-11100). Find
the data sets this can touch in ConfigurationDb, with a login that sees the rows of every tenant:

```sql
WITH Kind AS
(
    SELECT DataSetRowId, RowId AS SimpleRowId, NULL AS CompoundRowId, NULL AS FederatedRowId
    FROM data.SimpleDataSetConfiguration    WHERE IsCurrent = 1 AND IsDeleted = 0
    UNION ALL
    SELECT DataSetRowId, NULL, RowId, NULL
    FROM data.CompoundDataSetConfiguration  WHERE IsCurrent = 1 AND IsDeleted = 0
    UNION ALL
    SELECT DataSetRowId, NULL, NULL, RowId
    FROM data.FederatedDataSetConfiguration WHERE IsCurrent = 1 AND IsDeleted = 0
)
SELECT d.[Name] AS DataSet, d.TenantId, s.SourceName, ds.[Name] AS DataStore, p.[Name] AS [Path], c.[Name] AS Container,
       c.RequiredPermission, pol.PolicyName, pol.TenantId AS PolicyTenantId, f.[Name] AS PrivilegedColumn
FROM data.DataSet d
JOIN Kind k ON k.DataSetRowId = d.RowId
JOIN data.DataSetSource s ON s.IsCurrent = 1 AND s.IsDeleted = 0
    AND (s.SimpleDataSetConfigurationRowId = k.SimpleRowId
      OR s.CompoundDataSetConfigurationRowId = k.CompoundRowId
      OR s.FederatedDataSetConfigurationRowId = k.FederatedRowId)
JOIN data.DataStore ds ON ds.[Name] = s.DataStoreName AND ds.IsCurrent = 1 AND ds.IsDeleted = 0
JOIN data.DataStoreConfiguration dsc ON dsc.DataStoreRowId = ds.RowId AND dsc.IsCurrent = 1 AND dsc.IsDeleted = 0
JOIN data.DataPath p ON p.DataStoreConfigurationRowId = dsc.RowId AND p.[Name] = s.PathValue AND p.IsCurrent = 1 AND p.IsDeleted = 0
JOIN data.DataContainer c ON c.DataPathRowId = p.RowId AND c.IsCurrent = 1 AND c.IsDeleted = 0
    AND c.[Name] = COALESCE(NULLIF(s.ContainerName, ''), NULLIF(s.HttpEndpoint, ''), s.FilePath)
LEFT JOIN data.DataPathPolicy pol ON pol.DataPathRowId = p.RowId AND pol.IsCurrent = 1 AND pol.IsDeleted = 0
LEFT JOIN data.DataContainerField f ON f.DataContainerRowId = c.RowId AND f.IsCurrent = 1 AND f.IsDeleted = 0
    AND f.DatumTypeId IN (SELECT Id FROM data.DatumType WHERE [Name] = 'Privileged' AND IsCurrent = 1 AND IsDeleted = 0)
WHERE d.IsCurrent = 1 AND d.IsDeleted = 0
  AND (c.RequiredPermission IS NOT NULL OR pol.RowId IS NOT NULL OR f.RowId IS NOT NULL)
ORDER BY d.[Name], s.Priority;
```

No rows: nobody loses a data set. For each row, decide who should go on reading:

- **`RequiredPermission`:** give that permission to a role they hold. The permission to read data sets is not enough.
- **`PolicyName`:** the policy must admit them. A policy of the global or the default tenant is for every reader, any other for its own tenant.
- **`PrivilegedColumn`:** it matters only when the data set returns that column. Then they hold the permission in `PrivilegedReadPermission` of the
  data gateway (`dg.MainDataGatewayConfiguration`); without one stated there, nobody reads such a column.

A data store name is unique within a tenant, so two tenants with a store of one name give a data set more rows than it has. A Graph data set is not
in the list: it reads other data sets, and each of those is judged for the same reader.

## 13. Remove what 2.0 no longer has

### The schedule calculation

FDW's own calculation of a schedule's next run had no caller (FDW-2078). If your code used `Schedule`, `Trigger`, `IGenericTrigger`,
`ValidateTrigger` or `GetNextRunTime`, ask your scheduler instead (Quartz in the reference scheduler). If it used `Cronos` through
the hosts, logging or telemetry abstractions, reference that package yourself.

### Cron expressions

A new or changed cron expression has five fields: minute, hour, day of month, month, day of week, with Sunday as 0. State the day of the month
or the day of the week, not both. A client that sends seconds (six fields) is refused; use an interval for seconds.

**Before you upgrade, turn off the schedules with five fields that you do not want.** A 1.x scheduler saved such a schedule, showed it as on and
never ran it. On 2.0 it starts to run. Somebody may have forgotten it, or have made a second schedule that works. List the enabled ones in
ConfigurationDb, with a login that sees the rows of every tenant:

```sql
SELECT s.[Name] AS Schedule, s.TenantId, c.PipelineName, c.CronExpression, c.TimeZoneId
FROM sched.Schedule s
JOIN sched.ScheduleConfiguration c ON c.ScheduleRowId = s.RowId AND c.IsCurrent = 1 AND c.IsDeleted = 0
WHERE s.IsCurrent = 1 AND s.IsDeleted = 0 AND c.IsEnabled = 1
  AND LTRIM(RTRIM(c.CronExpression)) LIKE '% % % % %'
  AND LTRIM(RTRIM(c.CronExpression)) NOT LIKE '% % % % % %';
```

Turn off each one that should not run, through your 1.x host. A schedule that never ran makes no run for the times that passed: it starts with the
next one.

**Then rewrite the six-field expressions.** A stored six-field expression runs as before until somebody changes it, and a change must state five
fields. Find them:

```sql
SELECT s.[Name] AS Schedule, s.TenantId, c.CronExpression
FROM sched.Schedule s
JOIN sched.ScheduleConfiguration c ON c.ScheduleRowId = s.RowId AND c.IsCurrent = 1 AND c.IsDeleted = 0
WHERE s.IsCurrent = 1 AND s.IsDeleted = 0 AND LTRIM(RTRIM(c.CronExpression)) LIKE '% % % % % %';
```

Both queries expect one space between fields. To rewrite one:

1. Take out the first field, the seconds. A schedule that runs at seconds other than 0 has no five-field form; use an interval.
2. Write `*` for `?`. A seventh field, the year, has no five-field form.
3. Subtract 1 from each day of the week that is a number: Quartz counts from Sunday as 1, five fields from Sunday as 0. Names such as `MON-FRI`
   stay as they are.

| Six fields | Five fields |
|---|---|
| `0 0 2 * * ?` | `0 2 * * *` |
| `0 30 6 ? * 2-6` | `30 6 * * 1-5` |
| `0 0 9 ? * MON-FRI` | `0 9 * * MON-FRI` |

Code that called `FdwValidationRules.IsValidCronExpression` calls `CronTimetable.Parse` with the schedule's time zone instead.

### The container types of a connection type

`GET /connection-types/{name}/capabilities` no longer answers `containerTypes` (FDW-11170).

1. Stop reading `containerTypes`, and `ContainerTypes` on `ConnectionTypeCapabilitiesPayload`.
2. In a connection type of your own, remove `ISupportsContainerTypes` and `SupportedContainerTypes`.

### Scalar and Container calculation inputs

A calculation reads DataSet inputs only, has at least one, and every input states its `inputKind`: a body without it is refused
(`ENDPOINTS-21536`), where 1.x took it as `DataSet`. In code, `CalculationEntityInputDto` and `CalculationEntityInputModel` no
longer fill in `InputKind`. In 1.x a `Scalar` or `Container` input was accepted at create and nothing
read it at run (FDW-3295).

Find stored calculations to change before you upgrade, with a login that sees the rows of every tenant. Do it before the columns
are dropped, because nobody can read what an input held afterwards:

```sql
SELECT e.[Name] AS Calculation, e.TenantId, i.InputAlias, i.InputKind,
       i.ConnectionName, i.ContainerPath, i.ScalarValueTypeName, i.ScalarValue
FROM calc.CalculationEntity e
JOIN calc.WindowedCalculationConfiguration c ON c.CalculationEntityRowId = e.RowId AND c.IsCurrent = 1 AND c.IsDeleted = 0
LEFT JOIN calc.WindowedCalculationInput i ON i.WindowedCalculationConfigurationRowId = c.RowId AND i.IsCurrent = 1 AND i.IsDeleted = 0
WHERE e.IsCurrent = 1 AND e.IsDeleted = 0
  AND (i.RowId IS NULL OR i.InputKind <> 'DataSet');
```

For each row, update the calculation with its DataSet inputs, or delete it. Then:

1. Stop sending `connectionName`, `containerPath`, `scalarValueType` and `scalarSerializedValue`.
2. Replace `CalculationInput.FromScalar` and `FromContainer` with `FromDataSet`.
3. Drop the four columns `ConnectionName`, `ContainerPath`, `ScalarValueTypeName` and `ScalarValue` from
   `calc.WindowedCalculationInput`, and their fields from the table's declaration in your `configurationSchema.json`.

### The source data set of a load step and the `Column` value source

No load step kind read from a source data set in 1.x (FDW-2536). The `sourceField` of a value source goes with the `Column` kind,
which was the only one that read it. The `sourceField` of a field mapping, an aggregation and a compute input stays.

Find stored `Column` value sources before you upgrade, with a login that sees the rows of every tenant. Do it before the column is
dropped, because nobody can read which field one named afterwards:

```sql
SELECT p.[Name] AS Pipeline, p.TenantId, c.[Name] AS Component, s.ColumnName, s.SourceField
FROM pipe.PipelineComponentValueSource s
JOIN pipe.PipelineComponent c ON c.RowId = s.PipelineComponentRowId AND c.IsCurrent = 1 AND c.IsDeleted = 0
JOIN pipe.GraphPipelineConfiguration g ON g.RowId = c.GraphPipelineConfigurationRowId AND g.IsCurrent = 1 AND g.IsDeleted = 0
JOIN pipe.Pipeline p ON p.RowId = g.PipelineRowId AND p.IsCurrent = 1 AND p.IsDeleted = 0
WHERE s.SourceKind = 'Column' AND s.IsCurrent = 1 AND s.IsDeleted = 0;
```

A stored `Column` source is refused when the pipeline runs and when it is saved again. Replace each with a field of the flow that
is mapped onto the column, or remove it.

1. Take `sourceDataSet`, `filterExpression` and any value source of kind `Column` out of the components you send. A `Column` value
   source is refused as an unknown kind.
2. In code of your own, drop the `parameters` argument of `PipelineLoadExecutor.Run`, `RunReporting` and `new FlowLoadDestination`,
   and the `usesSourceDataSet` and `mapsSourceColumn` arguments of a load step or value source kind of your own; a value source kind also drops `requiresSourceField`.
3. Drop the column `SourceField` from `pipe.PipelineComponentValueSource`, and its field from the table's declaration in your
   `configurationSchema.json`.

### The data vault's stated-by column

Nothing has read who stated a data vault's pepper reference since FDW-9876 (FDW-9878). Drop `SecretReferenceStatedBy` from
`sec.DefaultDataVaultConfiguration` and from the table's declaration in your `configurationSchema.json`, and stop writing it in your
seed. The column of the same name on `conn.Connection`, `notify.Notification` and `sec.ClientCredentialsIdentityConfiguration`
stays.

## 14. State the datum types a read returns

**The old flags added columns to the default set. A returned list replaces it.** `ReturnedDatumTypes = [DatumTypes.Metadata]` returns the
metadata columns and no others, with no error. To return the same columns as before, use `DatumTypes.DefaultsAnd`:

| 1.x | 2.0, the same columns |
|---|---|
| `IncludeMetadata = true` | `ReturnedDatumTypes = DatumTypes.DefaultsAnd(DatumTypes.Metadata)` |
| `IncludeDescriptions = true` | `ReturnedDatumTypes = DatumTypes.DefaultsAnd(DatumTypes.Descriptive)` |
| `IncludeKeys = true` | `ReturnedDatumTypes = DatumTypes.DefaultsAnd(DatumTypes.DbKey)` |
| `IncludePrivileged = true` | `ReturnedDatumTypes = DatumTypes.DefaultsAnd(DatumTypes.Privileged)` |

State several in one call: `DatumTypes.DefaultsAnd(DatumTypes.Metadata, DatumTypes.DbKey)`.

A query states `ReturnedDatumTypes` or `LeftOutDatumTypes`, never both. `LeftOutDatumTypes` leaves types out of the default set. A query that
states neither returns the default set, as before: every datum type but `Metadata`, `Descriptive`, `DbKey` and `Privileged`.

**A data set read refuses both lists** (`DATUMREAD-20002`): data sets do not follow a datum type statement yet.

Returning `Privileged` needs the permission the data gateway's `PrivilegedReadPermission` names, so `[.. DatumTypes.All()]` is refused for a
caller without it.

Your own code also changes where it has these:

- **A datum type** that is left out of the default set overrides `IsDefaultResult` in place of `IsReturned`.
- **A translator** calls `GetReturnedFields(command.ReturnedDatumTypes, command.LeftOutDatumTypes)`.
- **A mocked `IContainerSchema`** sets up `GetReturnedFields` with those two arguments.

## 15. State the physical value of every data path

In 2.0 a container is addressed at its path's `PathValue`. 1.x used the path's name and ignored the value (FDW-9471). A store with a path whose
`PathValue` is empty is not built.

**Declared paths.** Every path under `Paths` in your `configurationSchema.json` states `PathValue`. To keep reading what 1.x read, give it the
path's name:

```json
{ "Name": "sales", "PathValue": "sales", "PathType": "DatabasePath", "Containers": [] }
```

1.x accepts and ignores the value, so you can add it before you upgrade.

This lists the paths of a `configurationSchema.json` that state none, as `store/path`. It needs a file without comments:

```bash
jq -r '.ConfigurationSchema.DataStores[] as $store | $store.Paths[]?
       | select((.PathValue // "") | test("^\\s*$")) | "\($store.Name)/\(.Name)"' configurationSchema.json
```

A host that starts with such a path is refused with every store that has one, and every such path of the store, in one refusal.

**Stored paths.** Run these in ConfigurationDb with a login that sees the rows of every tenant. The first lists the paths that stop their store
from being built. State a value on each.

```sql
SELECT ds.[Name] AS DataStore, ds.TenantId, p.[Name] AS [Path]
FROM data.DataPath p
JOIN data.DataStoreConfiguration dsc ON dsc.RowId = p.DataStoreConfigurationRowId AND dsc.IsCurrent = 1 AND dsc.IsDeleted = 0
JOIN data.DataStore ds ON ds.RowId = dsc.DataStoreRowId AND ds.IsCurrent = 1 AND ds.IsDeleted = 0
WHERE p.IsCurrent = 1 AND p.IsDeleted = 0 AND LTRIM(RTRIM(p.PathValue)) = '';
```

The second lists the paths whose reads move, because the value differs from the name. Check each value before you upgrade.

```sql
SELECT ds.[Name] AS DataStore, ds.TenantId, p.[Name] AS [Path], p.PathValue
FROM data.DataPath p
JOIN data.DataStoreConfiguration dsc ON dsc.RowId = p.DataStoreConfigurationRowId AND dsc.IsCurrent = 1 AND dsc.IsDeleted = 0
JOIN data.DataStore ds ON ds.RowId = dsc.DataStoreRowId AND ds.IsCurrent = 1 AND ds.IsDeleted = 0
WHERE p.IsCurrent = 1 AND p.IsDeleted = 0 AND p.PathValue <> p.[Name];
```

For a file store, the value is a folder under the connection's root; a value that starts with `/` is outside the root and is refused.

For an HTTP store, the value is the request path or URL. A value that starts with `/` is resolved against the host, so a path in the connection's
base URL is not kept.

A data set source still states its path by the path's name; nothing changes there.

**Your own store builders** address a container at `PhysicalPathOf(parent)`, not at `parent.Name`.

## 16. State the key of each field marked as key

In 1.x the fields marked `IsKey` and the stored keys could disagree. In 2.0 a save refuses that (FDW-8187). A request that creates a Simple,
Compound or Federated data set states one `keyFields` entry, with its `keyType` (`Natural` or `Surrogate`), for each field with `isKey`:

```json
"fields":    [ { "name": "Id", "isKey": true, ... } ],
"keyFields": [ { "keyName": "Id", "keyType": "Surrogate" } ]
```

`DataSetConfigurationBuilder.AddKeyField` requires the field to be marked: `AddField(..., isKey: true, ...)`.

The order of `keyFields` has no meaning. A save stores the keys in field order, so the answer for a data set may list them in another order after
its next save. Reads order by the fields, as before.

An update is judged only when it states `keyFields` or changes which fields are marked, including by renaming or removing one. A data set that
marks a key and stores none stays as it is until then. To find those, in ConfigurationDb with a login that sees every tenant:

```sql
WITH Kind AS
(
    SELECT DataSetRowId, RowId AS SimpleRowId, NULL AS CompoundRowId, NULL AS FederatedRowId
    FROM data.SimpleDataSetConfiguration    WHERE IsCurrent = 1 AND IsDeleted = 0
    UNION ALL
    SELECT DataSetRowId, NULL, RowId, NULL
    FROM data.CompoundDataSetConfiguration  WHERE IsCurrent = 1 AND IsDeleted = 0
    UNION ALL
    SELECT DataSetRowId, NULL, NULL, RowId
    FROM data.FederatedDataSetConfiguration WHERE IsCurrent = 1 AND IsDeleted = 0
)
SELECT d.[Name] AS DataSet, d.TenantId, f.[Name] AS Field
FROM data.DataSet d
JOIN Kind k ON k.DataSetRowId = d.RowId
JOIN data.DataSetField f ON f.IsCurrent = 1 AND f.IsDeleted = 0 AND f.IsKey = 1
    AND (f.SimpleDataSetConfigurationRowId = k.SimpleRowId
      OR f.CompoundDataSetConfigurationRowId = k.CompoundRowId
      OR f.FederatedDataSetConfigurationRowId = k.FederatedRowId)
WHERE d.IsCurrent = 1 AND d.IsDeleted = 0
  AND NOT EXISTS
  (
      SELECT 1 FROM data.DataSetKeyField kf
      WHERE kf.IsCurrent = 1 AND kf.IsDeleted = 0 AND kf.KeyName = f.[Name]
        AND (kf.SimpleDataSetConfigurationRowId = k.SimpleRowId
          OR kf.CompoundDataSetConfigurationRowId = k.CompoundRowId
          OR kf.FederatedDataSetConfigurationRowId = k.FederatedRowId)
  )
ORDER BY d.[Name], f.[Name];
```

The column `data.DataSetKeyField.DataSetFieldId`, which was never written, is removed with its index.

## 17. Turn on the pipelines that are to keep running

In 1.x `isEnabled` false stopped nothing: a schedule, a webhook, a calling pipeline and a person still started the pipeline, also after the
failure rule turned it off. In 2.0 every such start, and a run that was still waiting, is refused (`PIPELINERUNS-20835`, FDW-11088). A run under
way finishes, and a trial run (`testRowsPerSource`) still runs.

Before you upgrade, list the pipelines that are off. In ConfigurationDb, with a login that sees the rows of every tenant:

```sql
SELECT p.TenantId, p.[Name], c.DisabledByFailureRuleAt
FROM pipe.Pipeline p
JOIN pipe.GraphPipelineConfiguration c ON c.PipelineRowId = p.RowId AND c.IsCurrent = 1 AND c.IsDeleted = 0
WHERE p.IsCurrent = 1 AND p.IsDeleted = 0 AND c.IsEnabled = 0;
```

Turn on the ones that are to keep running by saving each with `isEnabled` true, and tell the owners of the rest. A host that records a run
before it starts it can ask `DisabledPipelineStart.Refusal` first.

## 18. Clear the error texts that earlier versions recorded

2.0 records no database error text or statement for a failed run or schedule fire (FDW-11119). Records written by 1.x are not changed and can
still hold that text, with values from your data. The owner of the database can clear them. The script clears the message of every failed run and
of every schedule fire that has one, also a message that holds no database text:

```sql
UPDATE etl.PipelineExecution SET ErrorMessage = 'Cleared' WHERE [Status] = 'Failed' AND ErrorMessage IS NOT NULL;   -- operations database
UPDATE e SET [Message] = 'Cleared' FROM ops.ExecutionEvent e JOIN ops.ExecutionItem i ON i.Id = e.ExecutionItemId WHERE i.State = 'Failed' AND e.[Message] = i.ResultMessage;
UPDATE ops.ExecutionItem SET ResultMessage = 'Cleared' WHERE State = 'Failed' AND ResultMessage IS NOT NULL;
UPDATE sched.ScheduleHistory SET ErrorMessage = 'Cleared' WHERE ErrorMessage IS NOT NULL;   -- configuration database
```

Run the statements in this order, because the second one matches on the message the third one clears. A row-level security policy on these
tables can limit what one login changes, so check the row counts.

If your code tells a refused start from a full queue by `PIPELINERUN-20806`: a run that could not be queued because of a fault in the server is
now `PIPELINERUN-20826`.

## 19. Pipelines: whose rights a save uses, and who may change them

In 1.x, `pipelines:write` was enough to change a pipeline that a schedule or webhook runs with somebody else's rights. 2.0 refuses such
a change (FDW-11040).

### Who is refused what

| What is refused | Who is refused | Answer | What to do |
|---|---|---|---|
| A save or delete that changes what a run does, of a pipeline or a stored transformation that runs under a schedule or webhook. A new or renamed pipeline under a name a step calls counts too | A caller who is not the person of the schedule's run grant, or who does not hold every stored run role | 403, with the list of schedules and webhooks; those of another tenant as references | The person, or a holder of the roles, saves. Or a manager removes the rights |
| A change or delete of a pipeline | A caller who does not manage pipelines in every workspace that owns it | 403 | A manager of that workspace saves |
| A new pipeline | A caller who may not add pipelines to the workspace it goes to | 403 | Choose another workspace, or ask its manager |
| A change of a pipeline that no workspace owns | Everybody. Only an interactive one may be changed, by a holder of `workspaces:write` | 403 | A holder of `workspaces:write` attaches it to a workspace as owned |
| Detaching a pipeline that is not interactive from its workspace | Everybody | 400 | Attach it as owned to another workspace, which moves it |
| Deleting a workspace that owns such pipelines | Everybody | 400 | Move or delete them first |
| Offers, the wait evaluation level, and evaluation attach and detach of a pipeline | A caller who may not change the pipeline | 403 | As for a change |
| Turning on or off, updating or deleting an evaluation that is attached to a pipeline or a component (`PATCH /evaluations/{Id}/enabled`, the update and the delete route) | A caller who may not change **every** pipeline it is attached to, a pipeline of another tenant included. One pipeline is enough to refuse | 403, or 404 for a pipeline the caller does not see | A person who may change all of them does it, or the evaluation is detached from those first by somebody who may change them |
| A run parameter that selects the pipeline a step starts (`pipeline`), its list (`targets`) or the pipeline an answer continues with (`continuation`) | Everybody, at the save and when a stored one runs | A graph problem, or a failed run | Set a variable from the parameter and select it with `targetVariable` from a stated `targets` list |
| A run that carries a person or run roles and waited (held for approval, queued, delayed, a kept question) while its content changed, or that was started before the upgrade | The run | The run fails, or the answer is refused | Start the pipeline again |

A disabled schedule or webhook counts, since it can be switched on again; an ended or revoked grant does not. A change that does not alter what a run does (description, layout, enable and disable) is never refused for another person's rights. A
manager of an owning workspace removes the rights of one schedule or webhook with `DELETE /pipelines/run-rights/{Kind}/{HolderId}`: its
grant is revoked, its run roles are removed and it is switched off.

A database that keeps its data also requires the new OpsDb table for kept questions: see `scripts/migrations/FDW-11040.md` of the
databases repository.

### Find the pipelines concerned before the upgrade

Run these against the 1.x ConfigurationDb, with a login that reads every tenant.

Pipelines that run with a person's or with stored rights, where a change by anybody else will be refused:

```sql
SELECT 'Schedule' AS Holder, s.[Name] AS HolderName, c.PipelineId, c.PipelineName, c.RunGrantId, r.RoleName
FROM sched.ScheduleConfiguration c
JOIN sched.Schedule s ON s.RowId = c.ScheduleRowId AND s.IsCurrent = 1 AND s.IsDeleted = 0
LEFT JOIN sched.ScheduleRunRole r ON r.ScheduleConfigurationId = c.Id AND r.IsCurrent = 1 AND r.IsDeleted = 0
WHERE c.IsCurrent = 1 AND c.IsDeleted = 0 AND (c.RunGrantId IS NOT NULL OR r.RoleName IS NOT NULL)
UNION ALL
SELECT 'Webhook', w.[Name], c.PipelineId, c.PipelineName, NULL, r.RoleName
FROM pipe.WebhookTriggerConfiguration c
JOIN pipe.WebhookTrigger w ON w.RowId = c.WebhookTriggerRowId AND w.IsCurrent = 1 AND w.IsDeleted = 0
JOIN pipe.WebhookTriggerRunRole r ON r.WebhookTriggerConfigurationId = c.Id AND r.IsCurrent = 1 AND r.IsDeleted = 0
WHERE c.IsCurrent = 1 AND c.IsDeleted = 0;
```

The pipelines such a pipeline starts, and the transformations it applies, are covered too.

Pipelines that no workspace owns. Give each one that is not interactive an owner:

```sql
SELECT p.Id, p.[Name], p.Implementation, p.TenantId
FROM pipe.Pipeline p
WHERE p.IsCurrent = 1 AND p.IsDeleted = 0 AND p.Implementation <> 'Interactive'
  AND NOT EXISTS (
    SELECT 1 FROM workspace.WorkspaceResource o
    WHERE o.ResourceId = p.Id AND o.ResourceType = 'Pipeline' AND o.Relationship = 'Owns' AND o.IsCurrent = 1 AND o.IsDeleted = 0);
```

Stored bindings that 2.0 refuses:

```sql
SELECT p.[Name] AS Pipeline, k.[Name] AS Component, b.SettingName, b.ParameterName
FROM pipe.PipelineComponentSettingBinding b
JOIN pipe.PipelineComponent k ON k.RowId = b.PipelineComponentRowId AND k.IsCurrent = 1 AND k.IsDeleted = 0
JOIN pipe.GraphPipelineConfiguration g ON g.RowId = k.GraphPipelineConfigurationRowId AND g.IsCurrent = 1 AND g.IsDeleted = 0
JOIN pipe.Pipeline p ON p.RowId = g.PipelineRowId AND p.IsCurrent = 1 AND p.IsDeleted = 0
WHERE b.IsCurrent = 1 AND b.IsDeleted = 0 AND b.SettingName IN ('pipeline', 'targets', 'continuation');
```

A host that saves pipelines or transformations registers the schedule and webhook holders and declares their containers; a save is
refused when one of them is missing.

## 20. Check that the move is whole

1. `GenericResult` gives no hits in your source, including templates and generated text.
2. The Release build gives no warnings, with the twelve rules of step 1 set to error.
3. There is no `NoWarn`, `#pragma` or `.editorconfig` line for FDW002, FDW016 or FDW080. Those rules no longer exist.
4. Every hit of `IsFailure` means a failure only, and you have read each one.
5. Every mocked method that returns a result is set up.
6. The host starts, and stops when a start phase does not succeed. A start check that still reads `IsFailure` lets a cancelled phase go on.
