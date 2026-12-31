using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Fdw.Analyzers;

/// <summary>
/// Works out which failure codes an expression that is a result can carry, from what it is made of (FDW-5476).
/// </summary>
/// <remarks>
/// <para>
/// The answer is a set when every part of the expression is known, and <see langword="null"/> when any part is not: FDW065 reports
/// only what it can prove, so a shape this class cannot follow (a result built from an <c>IResultCode</c>, a parameter, a
/// <c>Chain</c>, a field) is left alone and never guessed at.
/// </para>
/// <para>Followed, by the real symbols of the called member:</para>
/// <list type="bullet">
/// <item><description><c>Succeeded(...)</c>, <c>NoValue(...)</c> and <c>Cancelled.From(...)</c> carry no failure code: a cancel is not a failure (FDW-6062).</description></item>
/// <item><description><c>Failure.From(message)</c> carries the failure number the message-logging method states: its EventId, the message's own number, when it is a failure number.</description></item>
/// <item><description><c>PassUp</c>, <c>WithoutValue</c>, <c>Caused</c> and <c>WithDetails</c> carry what their cause carries.</description></item>
/// <item><description>A call to a member that declares its codes carries them. A local carries what each assignment to it carries.</description></item>
/// <item><description>A call to a member that names parameters in <c>[ReturnsCodesOfArgument]</c> (a dispatch through <c>IResultType.Process</c> among them) carries the member's list united with what each named argument carries: a result by its codes, a lambda by its returns, a method group by its declared list, a message by its number or list, a result code by its number, and a constant name by the code it names in the collection the attribute states (FDW-6170). An argument that cannot be followed makes the call unknown; the member's list is never taken alone (FDW-5881).</description></item>
/// <item><description><c>Task.FromResult</c>, <c>ValueTask.FromResult</c> and <c>new ValueTask&lt;T&gt;(result)</c> and <c>new Result&lt;T&gt;(case)</c> carry what is inside them.</description></item>
/// <item><description>The message of a <c>Failure</c> is followed when it is a call to a logged message, a call to a static method of a type that declares a <c>public const int ResultCode</c> (its own number, again only a failure number), a call to a method that makes a message with no number of its own and declares its codes (its list, united with what the arguments it names in <c>[ReturnsCodesOfArgument]</c> carry; FDW-6005), or a local assigned exactly once from one of those; a parameter is not followed, because its value is the caller's.</description></item>
/// </list>
/// <para>
/// When a part is not followed, the reason is written to the list the caller handed in, so FDW066 can say what stopped it.
/// </para>
/// </remarks>
internal sealed partial class ResultReturnCodes
{
    private const int MaxDepth = 8;

    private readonly SemanticModel _model;
    private readonly ResultCodeSymbols _symbols;
    private readonly CancellationToken _cancellationToken;
    private List<string>? _blockers;
    private readonly List<string>? _blockerAssemblies;

    public ResultReturnCodes(SemanticModel model, ResultCodeSymbols symbols, CancellationToken cancellationToken, List<string>? blockers = null, List<string>? blockerAssemblies = null)
    {
        _model = model;
        _symbols = symbols;
        _cancellationToken = cancellationToken;
        _blockers = blockers;
        _blockerAssemblies = blockerAssemblies;
    }

#if FDW_FIX
    private readonly Func<IMethodSymbol, ResultCodeSet?>? _provisional;

    /// <summary>
    /// Reads returns as above, and a callee that declares no list takes the one <paramref name="provisional"/> gives it (FDW-5766).
    /// </summary>
    /// <remarks>
    /// Why only when FDW_FIX is defined: the solver of the code fix works out a method's list from the lists it is about to write for
    /// its callees. An analyzer judges the code as it stands, where a callee with no list is unknown, so this constructor is not
    /// compiled into the analyzer assembly: no analyzer can pass a provisional list.
    /// </remarks>
    public ResultReturnCodes(
        SemanticModel model,
        ResultCodeSymbols symbols,
        List<string>? blockers,
        List<string>? blockerAssemblies,
        Func<IMethodSymbol, ResultCodeSet?> provisional,
        CancellationToken cancellationToken)
        : this(model, symbols, cancellationToken, blockers, blockerAssemblies)
    {
        _provisional = provisional;
    }
#endif

#if FDW_FIX
    // Why the original definition: a list is written on the declaration, and a call to a constructed generic member is a call to it.
    private ResultCodeSet? Provisional(IMethodSymbol method) => _provisional?.Invoke(method.OriginalDefinition);

    /// <summary>
    /// Gets or sets which callees are being refreshed (FDW-6097): for one of them the list it declares is stale, so it is read from the provisional
    /// list alone and a callee with no provisional list is unknown, never read from the declaration.
    /// </summary>
    /// <remarks>Why only when FDW_FIX is defined: only the refresh of the code fix works on lists that are known to be out of date.</remarks>
    internal Func<IMethodSymbol, bool>? Superseded { get; set; }

    /// <summary>
    /// Gets or sets where the parameters a member forwards are collected (FDW-5881): the result parameters it returns and the delegate parameters
    /// whose result it returns. While it is set, every such parameter of the member counts as forwarded, named or not, so the solver finds out
    /// which names to write.
    /// </summary>
    /// <remarks>Why only when FDW_FIX is defined: no analyzer decides what a declaration should say; it reads what is written.</remarks>
    internal List<string>? Collected { get; set; }

    /// <summary>
    /// Gets or sets the names the solver has decided a member declares (FDW-5881), read besides the attributes: a caller of a member solved in
    /// the same run is read through the arguments of the parameters the run is about to name.
    /// </summary>
    /// <remarks>Why only when FDW_FIX is defined: an analyzer judges the code as it stands, where a name that is not written is not there.</remarks>
    internal Func<IMethodSymbol, IReadOnlyList<string>>? NamesOf { get; set; }

    /// <summary>
    /// Gets or sets where the collection of each string parameter a member forwards is collected, beside <see cref="Collected"/> (FDW-6170): the
    /// collection whose <c>ByName</c> the member calls with the parameter, which the solver writes as the attribute's <c>Collection</c>.
    /// </summary>
    /// <remarks>Why only when FDW_FIX is defined: no analyzer decides what a declaration should say; it reads what is written.</remarks>
    internal Dictionary<string, INamedTypeSymbol>? CollectedCollections { get; set; }

    /// <summary>
    /// Gets or sets the collections the solver has decided a member states for its string parameters (FDW-6170), read besides the attributes, as
    /// <see cref="NamesOf"/> is for the names.
    /// </summary>
    /// <remarks>Why only when FDW_FIX is defined: an analyzer judges the code as it stands, where a collection that is not written is not there.</remarks>
    internal Func<IMethodSymbol, IReadOnlyDictionary<string, INamedTypeSymbol>>? CollectionsOf { get; set; }

    private ResultCodeSet? Declared(IMethodSymbol method) =>
        Superseded?.Invoke(method.OriginalDefinition) == true ? null : DeclaredResultCodes.Own(method, _symbols);
#else
    private static ResultCodeSet? Provisional(IMethodSymbol _) => null;

    private ResultCodeSet? Declared(IMethodSymbol method) => DeclaredResultCodes.Own(method, _symbols);
#endif

    /// <summary>
    /// Gets or sets where the returns that are not followed are, one line each: file, line, and the call or the value that stopped the reading.
    /// </summary>
    /// <remarks>Why a list apart from the reasons: the reasons are the text of a diagnostic and are counted; a report that files a story per site needs the place.</remarks>
    internal List<string>? Sites { get; set; }

    /// <summary>Gets or sets where the number of each failure message the reading reaches is recorded, with the logged method that made it (<c>BandLog.Sixth</c>).</summary>
    /// <remarks>Why: the report names the messages of a body whose codes lie outside the bands a member takes.</remarks>
    internal List<(int Code, string Message)>? Messages { get; set; }

    /// <summary>
    /// Gets or sets where a failed result is built from a number below the failure numbers (20000 and more): one reason each, naming the number and the
    /// message or code it came from (FDW-6004).
    /// </summary>
    /// <remarks>Why: such a return is never followed into a list. The solver leaves its member unwritten with a blocker of its own, and the report counts them.</remarks>
    internal List<string>? BelowFailureBands { get; set; }

    /// <summary>
    /// Gets or sets where an argument handed to a named parameter that cannot be followed is recorded, one reason each: a delegate that is not a
    /// lambda or a method group, or a lambda whose return is not known (FDW-5881).
    /// </summary>
    /// <remarks>Why: the solver leaves the caller unwritten with a blocker of its own, and never reads it from the callee's list alone.</remarks>
    internal List<string>? UnfollowedArguments { get; set; }

    /// <summary>
    /// Gets or sets where a delegate that is not a parameter of the method that invokes it is recorded, one reason each: a field, a property, a
    /// local or any other expression (FDW-5881).
    /// </summary>
    /// <remarks>Why: no analyzer checks what is handed to such a delegate, so the codes are declared by hand where it is accepted.</remarks>
    internal List<string>? StoredDelegates { get; set; }

    /// <summary>The failure codes <paramref name="expression"/> can carry; <see langword="null"/> when they are not known.</summary>
    public ResultCodeSet? Of(ExpressionSyntax expression) => Of(expression, 0);

    private ResultCodeSet? Of(ExpressionSyntax expression, int depth)
    {
        if (depth > MaxDepth)
        {
            return Unknown("returns a result built through more than " + MaxDepth.ToString(CultureInfo.InvariantCulture) + " steps");
        }

        switch (expression)
        {
            case ParenthesizedExpressionSyntax parenthesized:
                return Of(parenthesized.Expression, depth);
            case AwaitExpressionSyntax awaited:
                return Of(awaited.Expression, depth);
            case ConditionalExpressionSyntax conditional:
                return Join(Of(conditional.WhenTrue, depth + 1), Of(conditional.WhenFalse, depth + 1));
            case SwitchExpressionSyntax switched:
                return Arms(switched, depth);
            case IdentifierNameSyntax identifier:
                return Identifier(identifier, depth);
            case InvocationExpressionSyntax invocation:
                return Invocation(invocation, depth);
            case BaseObjectCreationExpressionSyntax created:
                return Created(created, depth);
            default:
                return Unknown(Describe(expression));
        }
    }

    private void Site(SyntaxNode node, string what)
    {
        if (Sites is { } sites)
        {
            var span = node.GetLocation().GetLineSpan();
            sites.Add(span.Path + ":" + (span.StartLinePosition.Line + 1).ToString(CultureInfo.InvariantCulture) + ": " + what);
        }
    }

    private static string OneLine(SyntaxNode node) => node.ToString().Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' ');

    // Why the reason is kept: the rule that asks says what stopped it, so a build log counts the roots a domain has.
    private ResultCodeSet? Unknown(string reason)
    {
        _blockers?.Add(reason);
        return null;
    }

    private static string Describe(ExpressionSyntax expression) => expression switch
    {
        LiteralExpressionSyntax literal when literal.IsKind(SyntaxKind.NullLiteralExpression) => "returns null",
        DefaultExpressionSyntax or LiteralExpressionSyntax => "returns default",
        MemberAccessExpressionSyntax or ElementAccessExpressionSyntax => "returns a field, property or element that is not followed",
        _ => "returns an expression that is not followed (" + expression.Kind() + ")",
    };

    // Why one argument of a ValueTask or a union: it is the result the task holds, or the case the union holds (`new Result<T>(Failure.From(...))`,
    // the form where no union conversion applies); any other construction is a new object.
    private ResultCodeSet? Created(BaseObjectCreationExpressionSyntax created, int depth)
    {
        var type = _model.GetTypeInfo(created, _cancellationToken).Type;
        if ((_symbols.IsValueTask(type) || _symbols.IsUnion(type)) &&
            created.ArgumentList is { Arguments.Count: 1 } arguments)
        {
            return Of(arguments.Arguments[0].Expression, depth + 1);
        }

        return Unknown("returns a new object");
    }

    private static ResultCodeSet? Join(ResultCodeSet? left, ResultCodeSet? right) =>
        left is null || right is null ? null : left.Union(right);

    private ResultCodeSet? Arms(SwitchExpressionSyntax switched, int depth)
    {
        var all = ResultCodeSet.Empty;
        foreach (var arm in switched.Arms)
        {
            var codes = Of(arm.Expression, depth + 1);
            if (codes is null)
            {
                return null;
            }

            all = all.Union(codes);
        }

        return all;
    }

    // Why a named result parameter is known: the declaration says the method hands it back, and its codes are the caller's, so returning it
    // adds nothing the declaration has not already accounted for.
    private ResultCodeSet? Identifier(IdentifierNameSyntax identifier, int depth)
    {
        var symbol = _model.GetSymbolInfo(identifier, _cancellationToken).Symbol;
        if (symbol is IParameterSymbol { ContainingSymbol: IMethodSymbol owner } parameter &&
            _symbols.IsResultParameter(parameter) &&
            Forwards(owner, parameter))
        {
            return ResultCodeSet.Empty;
        }

        if (symbol is not ILocalSymbol local)
        {
            return Unknown("returns the " + KindOf(symbol) + " '" + identifier.Identifier.ValueText + "', whose value is not followed");
        }

        var all = ResultCodeSet.Empty;
        var assigned = false;
        foreach (var value in Assigned(local, identifier))
        {
            assigned = true;
            var codes = Of(value, depth + 1);
            if (codes is null)
            {
                return null;
            }

            all = all.Union(codes);
        }

        return assigned ? all : Unknown("returns the local '" + local.Name + "', which is not assigned in the method (an out or pattern variable)");
    }

    private static string KindOf(ISymbol? symbol) => symbol?.Kind switch
    {
        SymbolKind.Parameter => "parameter",
        SymbolKind.Field => "field",
        SymbolKind.Property => "property",
        _ => "name",
    };

    private static string Named(IMethodSymbol method) => method.ContainingType.Name + "." + method.Name;

    // Why the whole body: the local may be assigned after its declaration, and a union over every assignment is what it can hold.
    private IEnumerable<ExpressionSyntax> Assigned(ILocalSymbol local, SyntaxNode use)
    {
        foreach (var reference in local.DeclaringSyntaxReferences)
        {
            if (reference.GetSyntax(_cancellationToken) is VariableDeclaratorSyntax { Initializer: { } initializer })
            {
                yield return initializer.Value;
            }
            else if (reference.GetSyntax(_cancellationToken) is SingleVariableDesignationSyntax designation && MatchedWhole(designation) is { } matched)
            {
                yield return matched;
            }
        }

        var body = FunctionBody(use);
        if (body is null)
        {
            yield break;
        }

        foreach (var node in body.DescendantNodes())
        {
            if (node is AssignmentExpressionSyntax assignment &&
                assignment.IsKind(SyntaxKind.SimpleAssignmentExpression) &&
                assignment.Left is IdentifierNameSyntax left &&
                string.Equals(left.Identifier.ValueText, local.Name, StringComparison.Ordinal) &&
                SymbolEqualityComparer.Default.Equals(_model.GetSymbolInfo(left, _cancellationToken).Symbol, local))
            {
                yield return assignment.Right;
            }
        }
    }

    // `value is { } local` and `value is not { } local` give the local the value itself (FDW-10204). A pattern inside a property or a list
    // pattern gives it a part of the value, and a switch arm's is not read, so both stay unassigned here.
    private static ExpressionSyntax? MatchedWhole(SingleVariableDesignationSyntax designation)
    {
        var pattern = designation.Parent;
        while (pattern is PatternSyntax { Parent: UnaryPatternSyntax or ParenthesizedPatternSyntax })
        {
            pattern = pattern.Parent;
        }

        return pattern is PatternSyntax { Parent: IsPatternExpressionSyntax matched } ? matched.Expression : null;
    }

    private static SyntaxNode? FunctionBody(SyntaxNode node)
    {
        foreach (var ancestor in node.Ancestors())
        {
            if (ancestor is BaseMethodDeclarationSyntax or LocalFunctionStatementSyntax or AnonymousFunctionExpressionSyntax)
            {
                return ancestor;
            }
        }

        return null;
    }

    private ResultCodeSet? Invocation(InvocationExpressionSyntax invocation, int depth)
    {
        if (_model.GetSymbolInfo(invocation, _cancellationToken).Symbol is not IMethodSymbol method)
        {
            return Unknown("calls something that does not resolve to a method");
        }

        if (string.Equals(method.Name, "ConfigureAwait", StringComparison.Ordinal) &&
            invocation.Expression is MemberAccessExpressionSyntax configured)
        {
            return Of(configured.Expression, depth + 1);
        }

        // A member that hands on the result it is called on has the receiver's codes. PassUp does too, and adds the code it declares for a success
        // it is handed (SuccessPassedUp).
        if ((_symbols.HandsItsReceiverOn(method) || (method is { IsStatic: false, Name: "PassUp" } && _symbols.IsUnion(method.ContainingType))) &&
            invocation.Expression is MemberAccessExpressionSyntax passed)
        {
            var received = Of(passed.Expression, depth + 1);
            return Declared(method) is { } own ? Join(received, own) : received;
        }

        // As (ResultConversions) re-types a union whole and declares nothing of its own, so its codes are the receiver's (FDW-8863).
        if (ResultCodeSymbols.IsUnionAs(method, _symbols) && invocation.Expression is MemberAccessExpressionSyntax retyped)
        {
            return Of(retyped.Expression, depth + 1);
        }

        if (_symbols.IsCompletedTask(method) && invocation.ArgumentList.Arguments.Count == 1)
        {
            return Of(invocation.ArgumentList.Arguments[0].Expression, depth + 1);
        }

        // Why a cancel carries nothing: it is not a failure (FDW-6062), so a list of failure codes has nothing to say about it. Cancelled.From(code)
        // answers the failure 91005 only for a code that is not 10010, and Succeeded(code) or Succeeded(status) the failures 91006 and 91007 only for
        // the cancelled code or a failure status; FDW069 reports those uses, so a code that passes it never carries them.
        if (_symbols.IsUnionSuccessFactory(method) || _symbols.IsUnionCancelFactory(method))
        {
            return ResultCodeSet.Empty;
        }

        if (_symbols.IsUnionFailureFactory(method))
        {
            return Failure(invocation);
        }

        if (_symbols.IsUnionChain(method))
        {
            return Chain(invocation, depth);
        }

        if (_symbols.IsProcess(method))
        {
            return Dispatch(invocation, method, depth);
        }

        if (!_symbols.IsUnion(method.ReturnType))
        {
            return Unknown("calls " + Named(method) + ", which does not return a result");
        }

        if (method.MethodKind == MethodKind.DelegateInvoke)
        {
            return DelegateCall(invocation);
        }

        return (Declared(method) ?? Provisional(method)) is { } declared
            ? WithArguments(invocation, method, declared, depth)
            : UnknownCallee("calls " + Named(method), method);
    }

    // Why the kind from the compiler: the per-domain files list the delegates that are not followed by file and line, and a person who declares
    // one by hand needs to know whether it is a parameter, a field or a property, which the symbol says and a pattern over the text does not.
    private string HeldIn(ExpressionSyntax held)
    {
        var name = "('" + OneLine(held) + "')";
        return _model.GetSymbolInfo(held, _cancellationToken).Symbol?.Kind switch
        {
            SymbolKind.Parameter => "the delegate held in a parameter " + name,
            SymbolKind.Field => "the delegate held in a field " + name,
            SymbolKind.Property => "the delegate held in a property " + name,
            SymbolKind.Local => "the delegate held in a local " + name,
            _ => "a delegate made by an expression " + name,
        };
    }

    // Why the callee's assembly is kept: a callee that declares no list is a project whose declarations must exist before this
    // method's can be written, so the assembly names the project a run has to include (FDW-5671). It is stated in the reason, for a
    // build log, and in its own list, for the fix, which reads the names and not the text.
    private ResultCodeSet? UnknownCallee(string subject, IMethodSymbol callee)
    {
        if (callee.ContainingAssembly is not { } assembly)
        {
            return Unknown(subject + ", which declares no result codes");
        }

        _blockerAssemblies?.Add(assembly.Name);
        return Unknown(subject + ", which declares no result codes (assembly " + assembly.Name + ")");
    }

    // Why the interface member's list: a dispatch hides which option runs, so it counts as every code the options can return, and
    // FDW065 holds each option inside the list of the member it implements. A member marked as handing back what it received adds
    // the codes of the argument it was handed.
    private ResultCodeSet? Dispatch(InvocationExpressionSyntax invocation, IMethodSymbol method, int depth) =>
        (Declared(method.OriginalDefinition) ?? Provisional(method)) is { } declared
            ? WithArguments(invocation, method, declared, depth)
            : UnknownCallee("dispatches through " + Named(method), method);

    // Why the first argument decides: Failure.From(IResultCode code, details) and Failure.From(IResultCode code, ILogger logger, details) make one message
    // that carries the code's Id as its result code, so the failure's number is the code's; the other arguments make no code. A failure of
    // logged messages is read message by message, which states its code where an analyzer can read it.
    private ResultCodeSet? Failure(InvocationExpressionSyntax invocation)
    {
        if (invocation.ArgumentList.Arguments.Count > 0 &&
            _symbols.ResultCode is { } codeType &&
            _model.GetTypeInfo(invocation.ArgumentList.Arguments[0].Expression, _cancellationToken).Type is { } first &&
            ResultCodeSymbols.Implements(first, codeType))
        {
            return NamedCode(invocation.ArgumentList.Arguments[0].Expression, 0);
        }

        var all = ResultCodeSet.Empty;
        var any = false;
        foreach (var argument in invocation.ArgumentList.Arguments)
        {
            var type = _model.GetTypeInfo(argument.Expression, _cancellationToken).Type;
            if (type is null || _symbols.Message is null || !ResultCodeSymbols.Implements(type, _symbols.Message))
            {
                Site(argument, "Failure(" + OneLine(argument.Expression) + "), a " + type?.ToDisplayString() + ", not an IGenericMessage");
                return Unknown("returns Failure of a value that is not an IGenericMessage (for example a named result code)");
            }

            if (MessageCodesOf(argument.Expression, 0) is not { } codes)
            {
                return null;
            }

            any = true;
            all = all.Union(codes);
        }

        return any ? all : Unknown("returns Failure with no message");
    }

    // Why the outer code united with the receiver: Chain puts the outer message first and copies the messages of the result it is called on after
    // it, so the result's code is the outer code's and every inner code is still on it; a list that covers the result covers both.
    private ResultCodeSet? Chain(InvocationExpressionSyntax invocation, int depth)
    {
        if (invocation.Expression is not MemberAccessExpressionSyntax chained || invocation.ArgumentList.Arguments.Count == 0)
        {
            return Unknown("calls Chain with no code or on no result");
        }

        var first = invocation.ArgumentList.Arguments[0].Expression;
        var outer = _symbols.IsResultCode(_model.GetTypeInfo(first, _cancellationToken).Type)
            ? NamedCode(first, depth + 1)
            : Unknown("calls Chain with a code that is not a named result code");
        return Join(Of(chained.Expression, depth + 1), outer);
    }

    private ResultCodeSet? NamedCode(ExpressionSyntax expression, int depth)
    {
        if (depth > MaxDepth)
        {
            return NamedUnknown(expression, "returns Failure of a code built through more than " + MaxDepth.ToString(CultureInfo.InvariantCulture) + " steps");
        }

        return expression switch
        {
            ParenthesizedExpressionSyntax parenthesized => NamedCode(parenthesized.Expression, depth),
            InvocationExpressionSyntax call => NamedCodeOfCall(call),
            IdentifierNameSyntax identifier => NamedCodeOfIdentifier(identifier, depth),
            MemberAccessExpressionSyntax access when CollectionOf(access) is { } collection => NumberOf(access, collection, access.Name.Identifier.ValueText),
            _ => NamedUnknown(expression, "returns Failure of a code that is not a call to a named code (" + expression.Kind() + ")"),
        };
    }

    // Collection.Name, the property the collection generator writes for an option of its own assembly (FDW-10204): the collection it is read on.
    private INamedTypeSymbol? CollectionOf(MemberAccessExpressionSyntax access) =>
        _model.GetSymbolInfo(access, _cancellationToken).Symbol is IPropertySymbol { IsStatic: true }
            ? _model.GetSymbolInfo(access.Expression, _cancellationToken).Symbol as INamedTypeSymbol
            : null;

    // Collection.ByName("Name") and the generated accessor Collection.Name() both name an option of the collection the call is made on.
    private ResultCodeSet? NamedCodeOfCall(InvocationExpressionSyntax call)
    {
        if (_model.GetSymbolInfo(call, _cancellationToken).Symbol is not IMethodSymbol method ||
            call.Expression is not MemberAccessExpressionSyntax access ||
            _model.GetSymbolInfo(access.Expression, _cancellationToken).Symbol is not INamedTypeSymbol collection)
        {
            return NamedUnknown(call, "returns Failure of a code made by a call that is not Collection.ByName(\"Name\") or Collection.Name()");
        }

        if (string.Equals(method.Name, "ByName", StringComparison.Ordinal) && call.ArgumentList.Arguments.Count == 1)
        {
            return Name(call, collection, call.ArgumentList.Arguments[0].Expression);
        }

        return call.ArgumentList.Arguments.Count == 0
            ? NumberOf(call, collection, method.Name)
            : NamedUnknown(call, "returns Failure of a code made by " + Named(method) + ", which is not an option accessor");
    }

    private ResultCodeSet? NumberOf(SyntaxNode site, INamedTypeSymbol collection, string name)
    {
        var (outcome, number) = NamedCodeIndex.For(_model.Compilation).Find(collection, name);
        switch (outcome)
        {
            case NamedCodeIndex.Outcome.Found when number < ResultCodeSymbols.FirstFailureNumber:
                var reason = "returns Failure of the code '" + name + "' (" + number.ToString(CultureInfo.InvariantCulture) + ") of " + collection.Name + ", numbered below the failure numbers (" +
                             ResultCodeSymbols.FirstFailureNumber.ToString(CultureInfo.InvariantCulture) + " and more)";
                BelowFailureBands?.Add(reason);
                return NamedUnknown(site, reason);
            case NamedCodeIndex.Outcome.Found:
                return ResultCodeSet.Of(number, number);
            case NamedCodeIndex.Outcome.NoNumber:
                return NamedUnknown(site, "returns Failure of the option '" + name + "' of " + collection.Name + ", whose number is not published");
            case NamedCodeIndex.Outcome.NothingPublished:
                return NamedUnknown(site, "returns Failure of the option '" + name + "' of " + collection.Name + ", whose assembly publishes no option numbers");
            default:
                return NamedUnknown(site, "returns Failure of the code '" + name + "': there is no option '" + name + "' in collection " + collection.Name);
        }
    }

    // Why a local is followed only when assigned once, as a message local is.
    private ResultCodeSet? NamedCodeOfIdentifier(IdentifierNameSyntax identifier, int depth)
    {
        var symbol = _model.GetSymbolInfo(identifier, _cancellationToken).Symbol;

        // Why a named code parameter adds nothing: the declaration says the member returns the code its caller hands there (FDW-6170).
        if (symbol is IParameterSymbol { ContainingSymbol: IMethodSymbol owner } parameter && _symbols.IsResultCode(parameter.Type) && Forwards(owner, parameter))
        {
            return ResultCodeSet.Empty;
        }

        if (symbol is not ILocalSymbol local)
        {
            return NamedUnknown(identifier, "returns Failure of the " + KindOf(symbol) + " '" + identifier.Identifier.ValueText + "', whose code is not followed");
        }

        var values = Assigned(local, identifier).ToList();
        return values.Count == 1
            ? NamedCode(values[0], depth + 1)
            : NamedUnknown(identifier, "returns Failure of the local '" + local.Name + "', which is assigned " + values.Count.ToString(CultureInfo.InvariantCulture) + " times (only a single assignment is followed)");
    }

    private ResultCodeSet? NamedUnknown(SyntaxNode site, string reason)
    {
        Site(site, reason);
        return Unknown(reason);
    }
}
