### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
FDW001 | Naming | Warning | AsyncSuffixAnalyzer - Method name should not end with 'Async'
FDW003 | Usage | Warning | DirectLoggerCallAnalyzer - Use MessageLogging method instead of direct ILogger call
FDW004 | Usage | Warning | ManualGenericMessageAnalyzer - Use MessageLogging method instead of new GenericMessage()
FDW012 | Usage | Warning | UncheckedResultAnalyzer - Result is not checked
FDW013 | Usage | Warning | UnhandledFailurePathAnalyzer - Result failure path is not handled
FDW014 | Usage | Warning | ExceptionNotPropagatedAnalyzer - Exception not propagated in the result
FDW015 | Usage | Warning | BrokenResultChainAnalyzer - Result chain broken, use Chain() to preserve context
FDW022 | Usage | Warning | SwallowedExceptionAnalyzer - Caught exception is neither observed nor rethrown
FDW023 | Usage | Info | SwallowedExceptionAnalyzer - Broad System.Exception catch with no specific catch clauses
FDW057 | Usage | Error | UncheckedFailureReasonAnalyzer - FailureReason() read where the result may have succeeded
FDW058 | Usage | Error | PutRouteAnalyzer - An endpoint declares PUT; creating or attaching is POST, changing is PATCH
FDW059 | Usage | Error | NoEnumAnalyzer - An enum is declared or parsed; write a TypeCollection (MessageSeverity and the TypeCollection layer exempt)
FDW063 | Usage | Warning | ImpossibleNullGuardAnalyzer - An ArgumentNullException guard on a parameter that cannot be null
FDW064 | Usage | Disabled | ReceivedFailureNotDealtWithAnalyzer - A received failure is not returned, passed up, handed to ResultTypes, handed whole to what takes a result or ended with LogAndEnd, or a code handed to ResultTypes has no option (off until a domain switches it on)
FDW065 | Usage | Disabled | ReturnedCodeOutsideListAnalyzer - A method returns a result code it did not declare, or declares one its base or interface member does not (off until a domain switches it on)
FDW066 | Usage | Disabled | UndeclaredResultCodesAnalyzer - A method that returns a result declares no result codes (off until a domain switches it on)
FDW067 | Usage | Disabled | ResultCodeOptionRangeAnalyzer - A single-code ResultTypes option handles a code of a package's own range (off until a domain switches it on)
FDW068 | Usage | Error | ReturnsCodesOfArgumentAnalyzer - A [ReturnsCodesOfArgument] names a parameter that is not a result or a delegate returning a result, a name that is not a parameter, or no name; enabled by default, unlike FDW064 to FDW067, because it checks the attribute's own statement and no code carries the attribute yet
FDW069 | Usage | Disabled | RefusedResultFactoryUseAnalyzer - A result factory is used in a way Fdw.Results refuses: Failure.From or Chain of a number below 20000, Succeeded of the cancelled code 10010, Cancelled.From of any other code (off until a domain switches it on)
FDW070 | Usage | Disabled | CancelPassesCheckAnalyzer - A check of a result lets a cancelled result through: a success branch whose other path only a failure check handles, a FailureReason() read behind !IsSuccess, a dispatch by FailureResultCode() a cancel reaches, where ResultCode() is the key (off until a domain switches it on)
FDW072 | Usage | Disabled | CancelSkipsPassUpAnalyzer - A result is passed up behind IsFailure (a guard whose other path goes on without it, or a selector r => r.IsFailure whose pick is passed up), which a cancel skips once it is not a failure; the fix is !IsSuccess (off until FDW-7042's sweep)
FDW074 | Usage | Disabled | CancelRebuiltAsFailureAnalyzer - A received result a cancel can reach is rebuilt as a new failure: a Failure built in a branch a cancel of a checked result reaches; the fix is the cancel pass-up guard first (off until a domain switches it on)
FDW075 | Usage | Disabled | CancelTakenAsSuccessAnalyzer - A received cancel is answered as a success or let down the success path: a success built where a cancel of a checked result reaches, an arm a cancel takes while the other passes the result up, or an exit a cancel skips; the fix is the cancel pass-up guard first (off until a domain switches it on)
FDW076 | Usage | Disabled | AnswersNoCancelUnprovenAnalyzer - A member that states [AnswersNoCancel] can return a cancel: it hands a token it received on, or returns a result other than a Success, a Failure, a stated member's result or the result of a call that ran on CancellationToken.None with no result handed in (off until a domain switches it on)
FDW078 | Usage | Error | DefaultResultAnalyzer - A default Result, Result<T> or Unsuccessful holds no case, so a switch over it throws: default, new with no argument, or a private field or get-only auto-property that is never assigned
FDW079 | Usage | Error | NullSuccessValueAnalyzer - Result<T>.Succeeded is given a value that may be null: the null literal, a default of a type that can be null, or a value the nullable analysis says may be null; use NoValue
FDW082 | Usage | Error | UnionValueReadAnalyzer - Value is read on a Result, Result<T> or Unsuccessful, where it is the case held, not the payload (FDW-8772)
FDW083 | Usage | Error | CodeFailureWithoutLoggerAnalyzer - A Failure or Chain made from a result code with no logger writes no log line (only where FDW_RequireFailureLogger is true)
FDW084 | Usage | Error | BufferedInterfaceAnalyzer - A member of a [Buffered] interface answers its caller (a value, an out or ref parameter, a property or an event) and is not marked [Inline]
FDW085 | Usage | Error | BufferedInterfaceAnalyzer - [Buffered] on an interface marked [MustStayInline("why")], or on one that extends it
FDW086 | Usage | Error | NoneAnsweredAsSuccessAnalyzer - A method answers WithoutValue() where the result gave no value, which makes a None a success; PassUp() answers a failure
FDW087 | Usage | Disabled | LogOwnerAnalyzer - A log method takes a logger that is not ILogger<T> of its Log class's own type parameter (off until the Log classes are generic, FDW-9710)
FDW088 | Usage | Disabled | LogOwnerAnalyzer - A log method is called with object, dynamic or an interface as the owner of its Log class (off until the Log classes are generic, FDW-9710)
FDW089 | Usage | Disabled | CancellationTokenAnalyzer - An asynchronous method takes no CancellationToken (signatures set elsewhere and [RunsToCompletion] with a reason exempt) (off until the methods take their tokens)
FDW090 | Usage | Disabled | CancellationTokenAnalyzer - A method does asynchronous work and never reads its CancellationToken (off until the methods take their tokens)
