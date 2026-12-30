using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Fdw.Analyzers;

/// <summary>
/// The part of the reading that follows a call through the arguments it hands to the parameters the callee names in
/// <c>[ReturnsCodesOfArgument]</c>, and a call through a delegate (FDW-5881).
/// </summary>
/// <remarks>
/// <para>
/// A call to a member that names parameters carries the member's declared list united with what each named argument carries: a result by
/// its codes, a lambda by the union of its returns, a method group by the list its method declares, a message by its number or list, a result code
/// by its number, and a constant name by the code it names in the collection the attribute states (FDW-6170). The arguments are found through the
/// operation tree, where each argument knows the parameter it binds to, so named, positional and optional arguments are right.
/// </para>
/// <para>
/// When a named argument cannot be followed the whole call is unknown, with the reason: the member's own list is never taken alone, because
/// it leaves out what the argument adds.
/// </para>
/// </remarks>
internal sealed partial class ResultReturnCodes
{
    // The names the callee declares, read from its original definition: a constructed generic member and the static method an extension call
    // is reduced from carry the declaration of their definition. In the solver's build the names it has decided are read as well.
    private List<string> NamedParameters(IMethodSymbol method)
    {
        var definition = (method.ReducedFrom ?? method).OriginalDefinition;
        var names = DeclaredResultCodes.NamedParameters(definition, _symbols);
#if FDW_FIX
        if (NamesOf?.Invoke(definition) is { } decided)
        {
            names.AddRange(decided.Where(name => !names.Contains(name, StringComparer.Ordinal)));
        }
#endif
        return names;
    }

    // Why a parameter is forwarded while the solver collects: it asks which parameters the member forwards, and every result parameter returned
    // and every result delegate called counts, whether or not an attribute names it yet.
    private bool Forwards(IMethodSymbol owner, IParameterSymbol parameter)
    {
#if FDW_FIX
        if (Collected is { } collected && owner.MethodKind is MethodKind.Ordinary or MethodKind.ExplicitInterfaceImplementation)
        {
            collected.Add(parameter.Name);
            return true;
        }
#endif
        return NamedParameters(owner).Contains(parameter.Name, StringComparer.Ordinal);
    }

    // Why the member's own parameter adds nothing: the declaration says the member returns what its caller hands there, so the codes are the
    // caller's and are accounted for where the caller is read. A delegate that is anything else (a field, a property, a local) is a promise that
    // no analyzer checks, so it is not followed, and its codes are declared by hand where the delegate is accepted.
    private ResultCodeSet? DelegateCall(InvocationExpressionSyntax invocation)
    {
        var held = invocation.Expression is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Invoke" } access ? access.Expression : invocation.Expression;
        if (_model.GetSymbolInfo(held, _cancellationToken).Symbol is IParameterSymbol { ContainingSymbol: IMethodSymbol owner } parameter && _symbols.IsResultDelegate(parameter))
        {
            if (Forwards(owner, parameter))
            {
                return ResultCodeSet.Empty;
            }

            var unnamed = "invokes the delegate parameter '" + parameter.Name + "', which " + Named(owner) + " does not name in [ReturnsCodesOfArgument]";
            Site(invocation, "invokes " + HeldIn(held));
            return Unknown(unnamed);
        }

        var reason = "invokes " + HeldIn(held) + ": declare by hand where the delegate is accepted";
        Site(invocation, "invokes " + HeldIn(held));
        StoredDelegates?.Add(reason);
        return Unknown(reason);
    }

    private ResultCodeSet? WithArguments(InvocationExpressionSyntax invocation, IMethodSymbol method, ResultCodeSet declared, int depth)
    {
        var names = NamedParameters(method);
        if (names.Count == 0)
        {
            return declared;
        }

        if (_model.GetOperation(invocation, _cancellationToken) is not IInvocationOperation operation)
        {
            return Unknown("calls " + Named(method) + ", whose arguments cannot be read");
        }

        var all = declared;
        foreach (var argument in operation.Arguments)
        {
            // Why a default value adds nothing: an optional parameter the caller left out was handed nothing.
            if (argument.ArgumentKind == ArgumentKind.DefaultValue ||
                argument.Parameter is not { } parameter ||
                !names.Contains(parameter.Name, StringComparer.Ordinal))
            {
                continue;
            }

            if (Argument(argument, parameter, method, depth + 1) is not { } carried)
            {
                return null;
            }

            all = all.Union(carried);
        }

        return all;
    }

    private ResultCodeSet? Argument(IArgumentOperation argument, IParameterSymbol parameter, IMethodSymbol callee, int depth)
    {
        if (argument.Value.Syntax is not ExpressionSyntax expression)
        {
            return Unfollowed(argument.Syntax, "hands an argument that is not an expression (parameter '" + parameter.Name + "')");
        }

        if (_symbols.IsResultParameter(parameter))
        {
            return Of(expression, depth);
        }

        if (_symbols.IsMessage(parameter.Type))
        {
            return MessageCodesOf(expression, depth);
        }

        if (_symbols.IsResultCode(parameter.Type))
        {
            return NamedCode(expression, depth);
        }

        if (parameter.Type.SpecialType == SpecialType.System_String)
        {
            return NameArgument(expression, parameter, callee);
        }

        return _symbols.IsResultDelegate(parameter)
            ? DelegateArgument(argument.Value, expression, parameter, callee, depth)
            : Unfollowed(expression, "hands an argument to the parameter '" + parameter.Name + "', which is neither a result nor a delegate that returns one");
    }

    // Why the operation for a method group and not the symbol of the expression: the symbol of a call that returns a delegate is the method it
    // calls, which is not the method the delegate runs. The operation says the argument IS a delegate made from a method.
    private ResultCodeSet? DelegateArgument(IOperation value, ExpressionSyntax expression, IParameterSymbol parameter, IMethodSymbol callee, int depth)
    {
        var core = expression;
        while (core is ParenthesizedExpressionSyntax parenthesized)
        {
            core = parenthesized.Expression;
        }

        if (core is AnonymousFunctionExpressionSyntax lambda)
        {
            return Lambda(lambda, depth);
        }

        var made = value;
        while (made is IConversionOperation conversion)
        {
            made = conversion.Operand;
        }

        if (made is IDelegateCreationOperation { Target: IMethodReferenceOperation reference })
        {
            return Group(reference.Method, core);
        }

        var reason = "hands a delegate that is not a lambda or a method group (parameter '" + parameter.Name + "')";
        Site(core, "hands " + HeldIn(core) + " to " + Named(callee) + ", which returns its codes");
        return Unfollowed(reason);
    }

    // Why the lambda's reasons are gathered apart: the caller says why it cannot be read in one reason that names the lambda, and the reasons of
    // the returns inside it are its detail. The lists the whole reading shares (the numbers below the failure numbers, the messages, the sites,
    // the callees' assemblies) are not swapped, so they still see the returns of the lambda.
    private ResultCodeSet? Lambda(AnonymousFunctionExpressionSyntax lambda, int depth)
    {
        var outer = _blockers;
        var inner = new List<string>();
        _blockers = inner;
        var all = ResultCodeSet.Empty;
        var known = true;
        try
        {
            foreach (var returned in ResultDealing.ReturnedExpressions(lambda))
            {
                if (Of(returned, depth) is { } codes)
                {
                    all = all.Union(codes);
                }
                else
                {
                    known = false;
                }
            }
        }
        finally
        {
            _blockers = outer;
        }

        return known ? all : Unfollowed("hands a lambda whose return cannot be followed: " + string.Join("; ", inner.Distinct(StringComparer.Ordinal)));
    }

    // Why the declared list alone: a method group is a method, and what a call to it returns is what it declares. A method that names parameters
    // of its own returns what its arguments carry, and a method group has no arguments to read.
    private ResultCodeSet? Group(IMethodSymbol target, ExpressionSyntax site)
    {
        if (NamedParameters(target).Count > 0)
        {
            return Unfollowed(site, "hands the method group " + Named(target) + ", which returns what its own arguments carry");
        }

        return (Declared(target) ?? Provisional(target)) is { } list
            ? list
            : UnknownCallee("hands the method group " + Named(target), target);
    }

    // Why a constant or a parameter: a constant names one option of the collection the callee states, and a string parameter of the caller
    // hands its own caller's name on. A name computed at run time names an option no reader can know (FDW-6170).
    private ResultCodeSet? NameArgument(ExpressionSyntax expression, IParameterSymbol parameter, IMethodSymbol callee)
    {
        if (CollectionOf(callee, parameter.Name) is not { } collection)
        {
            return Unfollowed(expression, "hands a name to the parameter '" + parameter.Name + "', for which " + Named(callee) + " states no collection");
        }

        return _model.GetConstantValue(expression, _cancellationToken).HasValue || expression is IdentifierNameSyntax
            ? Name(expression, collection, expression)
            : Unfollowed(expression, "hands a name that is not a constant to the parameter '" + parameter.Name + "' of " + Named(callee));
    }

    // Why a constant and a forwarded parameter: a constant names one option, which the index resolves; a string parameter the member names
    // with this collection hands its caller's name on, so the codes are the caller's (FDW-6170). Anything else is a name computed at run time.
    private ResultCodeSet? Name(SyntaxNode site, INamedTypeSymbol collection, ExpressionSyntax name)
    {
        if (_model.GetConstantValue(name, _cancellationToken).Value is string constant)
        {
            return NumberOf(site, collection, constant);
        }

        if (name is IdentifierNameSyntax identifier &&
            _model.GetSymbolInfo(identifier, _cancellationToken).Symbol is IParameterSymbol { ContainingSymbol: IMethodSymbol owner } parameter &&
            parameter.Type.SpecialType == SpecialType.System_String)
        {
            return ForwardsName(owner, parameter, collection)
                ? ResultCodeSet.Empty
                : NamedUnknown(site, "returns Failure of the code " + collection.Name + ".ByName(" + parameter.Name + "), whose parameter " + Named(owner) +
                                     " does not name in [ReturnsCodesOfArgument] with Collection = typeof(" + collection.Name + ")");
        }

        return NamedUnknown(site, "returns Failure of the code " + collection.Name + ".ByName(" + OneLine(name) + "), whose name is not a literal");
    }

    private bool ForwardsName(IMethodSymbol owner, IParameterSymbol parameter, INamedTypeSymbol collection)
    {
#if FDW_FIX
        if (Collected is { } collected && owner.MethodKind is MethodKind.Ordinary or MethodKind.ExplicitInterfaceImplementation)
        {
            collected.Add(parameter.Name);
            if (CollectedCollections is { } collections)
            {
                collections[parameter.Name] = collection;
            }

            return true;
        }
#endif
        return NamedParameters(owner).Contains(parameter.Name, StringComparer.Ordinal) &&
               SymbolEqualityComparer.Default.Equals(CollectionOf(owner, parameter.Name)?.OriginalDefinition, collection.OriginalDefinition);
    }

    // The collection the callee states for a string parameter, read from its definition; in the solver's build the collection it has decided too.
    private INamedTypeSymbol? CollectionOf(IMethodSymbol method, string name)
    {
        var definition = (method.ReducedFrom ?? method).OriginalDefinition;
        var declared = DeclaredResultCodes.NamedCollection(definition, name, _symbols);
#if FDW_FIX
        if (declared is null && CollectionsOf?.Invoke(definition) is { } decided && decided.TryGetValue(name, out var chosen))
        {
            return chosen;
        }
#endif
        return declared;
    }

    private ResultCodeSet? Unfollowed(SyntaxNode site, string reason)
    {
        Site(site, reason);
        return Unfollowed(reason);
    }

    private ResultCodeSet? Unfollowed(string reason)
    {
        UnfollowedArguments?.Add(reason);
        return Unknown(reason);
    }
}
