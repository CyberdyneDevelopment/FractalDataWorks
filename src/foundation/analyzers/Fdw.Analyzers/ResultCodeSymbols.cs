using System;
using System.Collections.Immutable;
using System.Linq;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;

namespace Fdw.Analyzers;

/// <summary>
/// The real types the result-code rules (FDW064 to FDW066) read, resolved once per compilation by their metadata names (FDW-5476).
/// </summary>
/// <remarks>
/// Why symbols and not names: a rule that compares a simple name goes silently inert when the type moves, and has here (FDW026 to
/// FDW043). Each member is <see langword="null"/> when the compilation does not reference its type, and the rules that need it do
/// nothing in that compilation, as FDW044 does without <c>IServiceOption</c>.
/// </remarks>
internal sealed class ResultCodeSymbols
{
    // Why 20000: the analyzer's lists hold failure numbers, and a failure number is 20000 or more. This is the floor FailureResultCode
    // in Fdw.Results (FailureResultCodeExtensions.FirstFailureNumber) uses, and the two must stay equal: this assembly cannot reference
    // Fdw.Results, so nothing but this comment ties them. A number below it is a message's number all the same, but not a failure's
    // (FDW-5688).
    internal const int FirstFailureNumber = 20000;

    // Why 10010: it is the cancelled code, CancelledResult.ResultCode in Fdw.Results (FDW-6060), the one number Cancelled(code) accepts and
    // Success(code) refuses. As with the floor above, this assembly cannot reference Fdw.Results, so nothing but this comment ties the two.
    internal const int CancelledNumber = 10010;

    private static readonly ConditionalWeakTable<Compilation, ResultCodeSymbols> Cache = new();

    // The metadata names of the result unions and their unsuccessful cases (FDW-8212).
    private static readonly string[] UnionNames =
        ["Fdw.Results.Result", "Fdw.Results.Result`1", "Fdw.Results.Unsuccessful", "Fdw.Results.Failure", "Fdw.Results.Cancelled"];

    private readonly Lazy<ResultTypeOptions> _options;

    private ResultCodeSymbols(Compilation compilation)
    {
        Message = compilation.GetTypeByMetadataName("Fdw.Messages.IGenericMessage");
        MessageLogging = compilation.GetTypeByMetadataName("Fdw.MessageLogging.MessageLoggingAttribute");
        ReturnsCodes = compilation.GetTypeByMetadataName("Fdw.Results.ReturnsResultCodesAttribute");
        ReturnsRange = compilation.GetTypeByMetadataName("Fdw.Results.ReturnsResultCodeRangeAttribute");
        ReturnsOfArgument = compilation.GetTypeByMetadataName("Fdw.Results.ReturnsCodesOfArgumentAttribute");
        ResultCode = compilation.GetTypeByMetadataName("Fdw.Results.Abstractions.IResultCode");
        ResultType = compilation.GetTypeByMetadataName("Fdw.Results.IResultType");
        Collection = compilation.GetTypeByMetadataName("Fdw.Results.ResultTypes");
        ResultContext = compilation.GetTypeByMetadataName("Fdw.Results.ResultContext");
        CodeOption = compilation.GetTypeByMetadataName("Fdw.Results.ResultCodeOptionAttribute");
        BandOption = compilation.GetTypeByMetadataName("Fdw.Results.ResultBandOptionAttribute");
        ResultCase = compilation.GetTypeByMetadataName("Fdw.Results.IResultCase");
        TaskOfT = compilation.GetTypeByMetadataName("System.Threading.Tasks.Task`1");
        ValueTaskOfT = compilation.GetTypeByMetadataName("System.Threading.Tasks.ValueTask`1");
        Task = compilation.GetTypeByMetadataName("System.Threading.Tasks.Task");
        ValueTask = compilation.GetTypeByMetadataName("System.Threading.Tasks.ValueTask");
        Unions = [.. UnionNames
            .Select(compilation.GetTypeByMetadataName)
            .OfType<INamedTypeSymbol>()];
        _options = new Lazy<ResultTypeOptions>(() => ResultTypeOptions.Read(compilation, this));
    }

    /// <summary>Gets <c>Fdw.Messages.IGenericMessage</c>.</summary>
    public INamedTypeSymbol? Message { get; }

    /// <summary>Gets <c>Fdw.MessageLogging.MessageLoggingAttribute</c>, which states a message's result code.</summary>
    public INamedTypeSymbol? MessageLogging { get; }

    /// <summary>Gets the attribute that declares single codes.</summary>
    public INamedTypeSymbol? ReturnsCodes { get; }

    /// <summary>Gets the attribute that declares a range of codes.</summary>
    public INamedTypeSymbol? ReturnsRange { get; }

    /// <summary>Gets the attribute that names the parameters whose arguments a method returns the codes of.</summary>
    public INamedTypeSymbol? ReturnsOfArgument { get; }

    /// <summary>Gets <c>Fdw.Results.Abstractions.IResultCode</c>, a named result code, whose Id is the number of the failure made from it.</summary>
    public INamedTypeSymbol? ResultCode { get; }

    /// <summary>Gets <c>Fdw.Results.IResultType</c>, what a ResultTypes lookup returns.</summary>
    public INamedTypeSymbol? ResultType { get; }

    /// <summary>Gets <c>Fdw.Results.ResultTypes</c>, the collection a dispatch goes through.</summary>
    public INamedTypeSymbol? Collection { get; }

    /// <summary>Gets <c>Fdw.Results.ResultContext</c>, what a dispatch is given besides the failure.</summary>
    public INamedTypeSymbol? ResultContext { get; }

    /// <summary>Gets the <c>Process</c> member of <c>IResultType</c>, whose declared list is what a dispatch carries.</summary>
    public IMethodSymbol? ProcessMember => ResultType?.GetMembers("Process").OfType<IMethodSymbol>().FirstOrDefault();

    /// <summary>Gets a value indicating whether the compilation can write a dispatch: it sees the collection, the context and <c>IResultType</c>.</summary>
    public bool CanDispatch => Collection is not null && ResultContext is not null && ResultType is not null;

    /// <summary>Gets the attribute that states the one code a ResultTypes option handles.</summary>
    public INamedTypeSymbol? CodeOption { get; }

    /// <summary>Gets the attribute that states the one band a ResultTypes option handles.</summary>
    public INamedTypeSymbol? BandOption { get; }

    /// <summary>Gets the options of ResultTypes this compilation can see, read when first asked.</summary>
    public ResultTypeOptions Options => _options.Value;

    /// <summary>Gets a value indicating whether the compilation can declare codes: it references a result and the attributes.</summary>
    public bool CanDeclare => KnowsResults && ReturnsCodes is not null && ReturnsRange is not null;

    /// <summary>Gets a value indicating whether the compilation sees the result unions at all; a rule about results has nothing to read without them.</summary>
    public bool KnowsResults => !Unions.IsEmpty;

    // The result unions and their unsuccessful cases this compilation can see (FDW-8212).
    private ImmutableArray<INamedTypeSymbol> Unions { get; }

    // What every case of the unions implements. It is internal to the assembly of the unions, so it is found there and nowhere else.
    private INamedTypeSymbol? ResultCase { get; }

    private INamedTypeSymbol? TaskOfT { get; }

    private INamedTypeSymbol? ValueTaskOfT { get; }

    private INamedTypeSymbol? Task { get; }

    private INamedTypeSymbol? ValueTask { get; }

    /// <summary>Gets the symbols of <paramref name="compilation"/>.</summary>
    public static ResultCodeSymbols For(Compilation compilation) => Cache.GetValue(compilation, static c => new ResultCodeSymbols(c));

    /// <summary>
    /// Whether <paramref name="parameter"/> is a result: not a delegate, and a result union or one of its unsuccessful cases (<c>Result</c>,
    /// <c>Result&lt;T&gt;</c>, <c>Unsuccessful</c>, <c>Failure</c>, <c>Cancelled</c>; FDW-8212).
    /// </summary>
    public bool IsResultParameter(IParameterSymbol parameter) =>
        parameter.Type is INamedTypeSymbol named && Unions.Contains(named.OriginalDefinition, SymbolEqualityComparer.Default);

    /// <summary>Whether <paramref name="parameter"/> is a delegate that returns a result, or a task of one.</summary>
    public bool IsResultDelegate(IParameterSymbol parameter) =>
        parameter.Type is INamedTypeSymbol { TypeKind: TypeKind.Delegate, DelegateInvokeMethod: { } invoke } && IsUnion(invoke.ReturnType);

    /// <summary>
    /// Whether <paramref name="type"/>, or the type a Task or ValueTask of it carries, is a result union or one of its unsuccessful cases (FDW-8212),
    /// or another union that has <c>Failure</c> as a case (<see cref="UnionOfFailure"/>, FDW-7475).
    /// </summary>
    public bool IsUnion(ITypeSymbol? type) =>
        Unwrap(type) is INamedTypeSymbol named &&
        (Unions.Contains(named.OriginalDefinition, SymbolEqualityComparer.Default) || UnionOfFailure.Is(named));

    /// <summary>
    /// Whether <paramref name="method"/> makes a new success: the static <c>Succeeded</c> of <c>Result</c> or <c>Result&lt;T&gt;</c>, or
    /// <c>Result&lt;T&gt;.NoValue</c> (FDW-8212). What it makes holds no received result.
    /// </summary>
    public bool IsUnionSuccessFactory(IMethodSymbol method) =>
        method.IsStatic &&
        (string.Equals(method.Name, "Succeeded", StringComparison.Ordinal) || string.Equals(method.Name, "NoValue", StringComparison.Ordinal)) &&
        string.Equals(method.ContainingType.Name, "Result", StringComparison.Ordinal) &&
        IsUnion(method.ContainingType);

    /// <summary>
    /// Whether <paramref name="method"/> makes a new failure: the static <c>From</c> of the <c>Failure</c> case (FDW-8212).
    /// </summary>
    public bool IsUnionFailureFactory(IMethodSymbol method) =>
        method.IsStatic &&
        string.Equals(method.Name, "From", StringComparison.Ordinal) &&
        string.Equals(method.ContainingType.Name, "Failure", StringComparison.Ordinal) &&
        IsUnion(method.ContainingType);

    /// <summary>The type a Task or ValueTask of one type carries; the type itself otherwise.</summary>
    public ITypeSymbol? Unwrap(ITypeSymbol? type)
    {
        if (type is INamedTypeSymbol { Arity: 1 } named &&
            (SymbolEqualityComparer.Default.Equals(named.OriginalDefinition, TaskOfT) ||
             SymbolEqualityComparer.Default.Equals(named.OriginalDefinition, ValueTaskOfT)))
        {
            return named.TypeArguments[0];
        }

        return type;
    }

    /// <summary>Whether <paramref name="type"/> is a <c>ValueTask&lt;T&gt;</c>.</summary>
    public bool IsValueTask(ITypeSymbol? type) =>
        type is INamedTypeSymbol { Arity: 1 } named && SymbolEqualityComparer.Default.Equals(named.OriginalDefinition, ValueTaskOfT);

    /// <summary>Whether <paramref name="method"/> is <c>Task.FromResult</c> or <c>ValueTask.FromResult</c>, which wrap a value already known.</summary>
    public bool IsCompletedTask(IMethodSymbol method) =>
        string.Equals(method.Name, "FromResult", StringComparison.Ordinal) &&
        (SymbolEqualityComparer.Default.Equals(method.ContainingType, Task) ||
         SymbolEqualityComparer.Default.Equals(method.ContainingType, ValueTask));

    /// <summary>
    /// Whether <paramref name="method"/> makes a new cancel: the static <c>From</c> of the <c>Cancelled</c> case.
    /// </summary>
    public bool IsUnionCancelFactory(IMethodSymbol method) =>
        method.IsStatic &&
        string.Equals(method.Name, "From", StringComparison.Ordinal) &&
        string.Equals(method.ContainingType.Name, "Cancelled", StringComparison.Ordinal) &&
        IsUnion(method.ContainingType);

    /// <summary>
    /// Whether <paramref name="method"/> is a member of a result that hands on the result it is called on, its codes unchanged: <c>Caused</c>,
    /// <c>WithDetails</c>, <c>WithoutValue</c>, <c>EmptyWhenNone</c> and <c>ToResult</c>. <c>Chain</c> puts a code of its own before them and
    /// <c>PassUp</c> adds the one it declares, so neither is here.
    /// </summary>
    public bool HandsItsReceiverOn(IMethodSymbol method) =>
        method is { IsStatic: false, Name: "Caused" or "WithDetails" or "WithoutValue" or "EmptyWhenNone" or "ToResult" } &&
        IsUnion(method.ContainingType);

    /// <summary>
    /// Whether <paramref name="method"/> is one the analyzer already understands by its identity when it is called: the factories of the
    /// unions that make a result of what they are given, the members that hand on the result they are called on
    /// (<see cref="HandsItsReceiverOn"/>), <c>Chain</c>, <c>ResultConversions.As</c> and <c>GenericMessage.Create</c>. What they return is what
    /// they are handed, so a list on them says nothing to a caller. The members behind them, which only the unions and their cases call, are the
    /// same (FDW-10162).
    /// </summary>
    public bool IsMachinery(IMethodSymbol method) =>
        IsUnionSuccessFactory(method) || IsUnionFailureFactory(method) || IsUnionCancelFactory(method) || HandsItsReceiverOn(method) ||
        IsUnionChain(method) || IsConversion(method) || IsMessageFactory(method) || IsBehindTheUnions(method);

    /// <summary>Whether <paramref name="method"/> is the <c>Chain</c> of a union, which puts the code it is given before the ones it is called on.</summary>
    public bool IsUnionChain(IMethodSymbol method) =>
        method is { IsStatic: false, Name: "Chain" } && IsUnion(method.ContainingType);

    // GenericMessage.Create: the number is an argument, so a list there would answer for every caller that builds a message by hand (FDW-10278).
    private static bool IsMessageFactory(IMethodSymbol method) =>
        method is { IsStatic: true, Name: "Create", ContainingType: { Name: "GenericMessage", ContainingNamespace: { Name: "Messages", ContainingNamespace.Name: "Fdw" } } };

    private static bool IsConversion(IMethodSymbol method) =>
        method is { Name: "As", ContainingType: { Name: "ResultConversions", ContainingNamespace: { Name: "Results", ContainingNamespace.Name: "Fdw" } } };

    // A member of a union or of a case that code outside them cannot call: a private or internal one, an explicit implementation, or a member of an
    // interface of the cases, which are internal. A public member of a case is not here, because a caller reads its list.
    private bool IsBehindTheUnions(IMethodSymbol method) =>
        (method.DeclaredAccessibility != Accessibility.Public || method.ContainingType.DeclaredAccessibility != Accessibility.Public) &&
        (Unions.Contains(method.ContainingType.OriginalDefinition, SymbolEqualityComparer.Default) ||
         (ResultCase is not null && Implements(method.ContainingType, ResultCase)));

    /// <summary>
    /// Whether <paramref name="method"/> is <c>ResultConversions.As</c> called on a union (FDW-8863): it re-types the result whole, a failure,
    /// a cancel or a None staying what it is, so whatever follows a result follows it to the receiver.
    /// </summary>
    public static bool IsUnionAs(IMethodSymbol method, ResultCodeSymbols symbols) =>
        method is { Name: "As", ReducedFrom: { ContainingType.Name: "ResultConversions" } } &&
        method.ReceiverType is { } receiver &&
        symbols.IsUnion(receiver);

    /// <summary>Whether <paramref name="method"/> is the Process of a type that implements <c>IResultType</c>, or of the interface.</summary>
    public bool IsProcess(IMethodSymbol method) =>
        ResultType is not null &&
        string.Equals(method.Name, "Process", StringComparison.Ordinal) &&
        Implements(method.ContainingType, ResultType);

    /// <summary>Whether <paramref name="type"/> is or implements <c>Fdw.Messages.IGenericMessage</c>.</summary>
    public bool IsMessage(ITypeSymbol? type) => Message is not null && type is not null && Implements(type, Message);

    /// <summary>Whether <paramref name="type"/> is or implements <c>Fdw.Results.Abstractions.IResultCode</c>.</summary>
    public bool IsResultCode(ITypeSymbol? type) => ResultCode is not null && type is not null && Implements(type, ResultCode);

    /// <summary>
    /// Whether <paramref name="method"/> makes a message that has no number of its own (FDW-6005): it returns a message, and it is neither a
    /// message-logging method nor a method of a type that declares a <c>public const int ResultCode</c>. Such a method picks one of the messages
    /// it calls (a check that names the first thing wrong), so its codes are the ones it declares on itself.
    /// </summary>
    /// <remarks>
    /// Why a message-logging method with no EventId is not one: it makes the message itself, so the number is its own to state, and it states none.
    /// </remarks>
    public bool IsMessageHelper(IMethodSymbol method) =>
        IsMessage(method.ReturnType) && MessageNumber(method) is null && !IsLoggedMessage(method);

    /// <summary>Whether <paramref name="method"/> is a message-logging method.</summary>
    public bool IsLoggedMessage(IMethodSymbol method) =>
        method.GetAttributes().Any(attribute => SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, MessageLogging));

    /// <summary>Whether <paramref name="type"/> is <paramref name="target"/> or implements it.</summary>
    public static bool Implements(ITypeSymbol type, INamedTypeSymbol target) =>
        SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, target) ||
        type.AllInterfaces.Any(candidate => SymbolEqualityComparer.Default.Equals(candidate.OriginalDefinition, target));

    /// <summary>
    /// The failure number a method that makes a message states for it; <see langword="null"/> when it states none. A message-logging method
    /// states it by its EventId, which is the message's result code, when the declaration states it and it is a failure number
    /// (<see cref="FirstFailureNumber"/> or more). A static method of a type that declares a <c>public const int ResultCode</c> (the convention of
    /// the hand-written messages of Fdw.Results: <c>SuccessPassedUp.Message(...)</c>) states it by that constant.
    /// </summary>
    public int? MessageCode(IMethodSymbol method)
    {
        foreach (var attribute in method.GetAttributes())
        {
            if (!SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, MessageLogging))
            {
                continue;
            }

            foreach (var argument in attribute.NamedArguments)
            {
                if (string.Equals(argument.Key, "EventId", StringComparison.Ordinal) &&
                    argument.Value.Value is int code &&
                    code >= FirstFailureNumber)
                {
                    return code;
                }
            }
        }

        return method.IsStatic ? ConstantResultCode(method.ContainingType) : null;
    }

    /// <summary>
    /// The number a method that makes a message states for it, whatever the number is: its EventId, or the <c>public const int ResultCode</c> of its
    /// type; <see langword="null"/> when it states none (FDW-6004). A number below <see cref="FirstFailureNumber"/> is not a failure's, and the reader
    /// refuses to write a list for a member that returns a failure built from one.
    /// </summary>
    public int? MessageNumber(IMethodSymbol method)
    {
        foreach (var attribute in method.GetAttributes())
        {
            if (!SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, MessageLogging))
            {
                continue;
            }

            foreach (var argument in attribute.NamedArguments)
            {
                if (string.Equals(argument.Key, "EventId", StringComparison.Ordinal) && argument.Value.Value is int number)
                {
                    return number;
                }
            }
        }

        if (!method.IsStatic)
        {
            return null;
        }

        foreach (var member in method.ContainingType.GetMembers("ResultCode"))
        {
            if (member is IFieldSymbol { IsConst: true, DeclaredAccessibility: Accessibility.Public, ConstantValue: int number })
            {
                return number;
            }
        }

        return null;
    }

    private static int? ConstantResultCode(INamedTypeSymbol type)
    {
        foreach (var member in type.GetMembers("ResultCode"))
        {
            if (member is IFieldSymbol { IsConst: true, DeclaredAccessibility: Accessibility.Public, ConstantValue: int code } && code >= FirstFailureNumber)
            {
                return code;
            }
        }

        return null;
    }
}
