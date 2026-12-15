### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
FDW001 | Naming | Warning | AsyncSuffixAnalyzer - Method name should not end with 'Async'
FDW002 | Usage | Warning | PlainStringFailureAnalyzer - Use MessageLogging or ResultCode instead of plain string in GenericResult.Failure()
FDW003 | Usage | Warning | DirectLoggerCallAnalyzer - Use MessageLogging method instead of direct ILogger call
FDW004 | Usage | Warning | ManualGenericMessageAnalyzer - Use MessageLogging method instead of new GenericMessage()
FDW012 | Usage | Warning | UncheckedGenericResultAnalyzer - GenericResult value is not checked
FDW013 | Usage | Warning | UnhandledFailurePathAnalyzer - GenericResult failure path is not handled
FDW014 | Usage | Warning | ExceptionNotPropagatedAnalyzer - Exception not propagated in GenericResult
FDW015 | Usage | Warning | BrokenResultChainAnalyzer - Result chain broken, use Chain() to preserve context
FDW016 | Usage | Warning | UncheckedResultValueAccessAnalyzer - IGenericResult<T>.Value accessed without success check
FDW022 | Usage | Warning | SwallowedExceptionAnalyzer - Caught exception is neither observed nor rethrown
FDW023 | Usage | Info | SwallowedExceptionAnalyzer - Broad System.Exception catch with no specific catch clauses
FDW057 | Usage | Error | UncheckedFailureReasonAnalyzer - FailureReason() read where the result may have succeeded
FDW058 | Usage | Error | PutRouteAnalyzer - An endpoint declares PUT; creating or attaching is POST, changing is PATCH
FDW059 | Usage | Error | NoEnumAnalyzer - An enum is declared or parsed; write a TypeCollection (MessageSeverity and the TypeCollection layer exempt)
FDW063 | Usage | Warning | ImpossibleNullGuardAnalyzer - An ArgumentNullException guard on a parameter that cannot be null
FDW083 | Usage | Error | CodeFailureWithoutLoggerAnalyzer - A Failure or Chain made from a result code with no logger writes no log line (only where FDW_RequireFailureLogger is true)
FDW084 | Usage | Error | BufferedInterfaceAnalyzer - A member of a [Buffered] interface answers its caller (a value, an out or ref parameter, a property or an event) and is not marked [Inline]
FDW085 | Usage | Error | BufferedInterfaceAnalyzer - [Buffered] on an interface marked [MustStayInline("why")], or on one that extends it
