using System;
using System.Collections.Generic;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Fdw.Analyzers;

/// <summary>
/// The number a named result code or a message handed to a result factory carries, whatever its band (FDW-6062, read by FDW069).
/// </summary>
/// <remarks>
/// <para>
/// Read through the same sources <see cref="ResultReturnCodes"/> reads: a named code by <see cref="NamedCodeIndex"/>
/// (<c>Collection.ByName("Name")</c> with a literal name, the generated accessor <c>Collection.Name()</c> or the generated property <c>Collection.Name</c>), a message by
/// <see cref="ResultCodeSymbols.MessageNumber"/> (its EventId, or the <c>public const int ResultCode</c> of its type). Also a code built with
/// <c>new</c> of a type that declares a <c>public const int ResultCode</c>, as <c>new CancelledResult()</c> is, and a local assigned exactly once from
/// any of those.
/// </para>
/// <para>
/// Anything else (a parameter, a field, any other property, a local assigned twice, a name whose number is not published) is
/// <see langword="null"/>: FDW069 judges only a number it can prove, and never guesses at one.
/// </para>
/// </remarks>
internal static class ResultNumbers
{
    private const int MaxDepth = 8;

    /// <summary>The number of the result code <paramref name="expression"/> makes; <see langword="null"/> when it is not followed.</summary>
    public static int? OfCode(ExpressionSyntax expression, SemanticModel model, CancellationToken cancellationToken) =>
        OfCode(expression, model, 0, cancellationToken);

    /// <summary>The number of the message <paramref name="expression"/> makes; <see langword="null"/> when it is not followed.</summary>
    public static int? OfMessage(ExpressionSyntax expression, SemanticModel model, ResultCodeSymbols symbols, CancellationToken cancellationToken) =>
        OfMessage(expression, model, symbols, 0, cancellationToken);

    private static int? OfCode(ExpressionSyntax expression, SemanticModel model, int depth, CancellationToken cancellationToken)
    {
        if (depth > MaxDepth)
        {
            return null;
        }

        switch (expression)
        {
            case ParenthesizedExpressionSyntax parenthesized:
                return OfCode(parenthesized.Expression, model, depth, cancellationToken);
            case InvocationExpressionSyntax call:
                return OfNamedCode(call, model, cancellationToken);
            case MemberAccessExpressionSyntax access:
                return OfOptionProperty(access, model, cancellationToken);
            case BaseObjectCreationExpressionSyntax created:
                return model.GetTypeInfo(created, cancellationToken).Type is { } type ? ConstantResultCode(type) : null;
            case IdentifierNameSyntax identifier:
                return OnlyValue(identifier, model, cancellationToken) is { } value ? OfCode(value, model, depth + 1, cancellationToken) : null;
            default:
                return null;
        }
    }

    private static int? OfMessage(ExpressionSyntax expression, SemanticModel model, ResultCodeSymbols symbols, int depth, CancellationToken cancellationToken)
    {
        if (depth > MaxDepth)
        {
            return null;
        }

        switch (expression)
        {
            case ParenthesizedExpressionSyntax parenthesized:
                return OfMessage(parenthesized.Expression, model, symbols, depth, cancellationToken);
            case InvocationExpressionSyntax call:
                return model.GetSymbolInfo(call, cancellationToken).Symbol is IMethodSymbol made ? symbols.MessageNumber(made) : null;
            case IdentifierNameSyntax identifier:
                return OnlyValue(identifier, model, cancellationToken) is { } value ? OfMessage(value, model, symbols, depth + 1, cancellationToken) : null;
            default:
                return null;
        }
    }

    // Collection.ByName("Name") and the generated accessor Collection.Name() both name an option of the collection the call is made on.
    private static int? OfNamedCode(InvocationExpressionSyntax call, SemanticModel model, CancellationToken cancellationToken)
    {
        if (model.GetSymbolInfo(call, cancellationToken).Symbol is not IMethodSymbol method ||
            call.Expression is not MemberAccessExpressionSyntax access ||
            model.GetSymbolInfo(access.Expression, cancellationToken).Symbol is not INamedTypeSymbol collection)
        {
            return null;
        }

        string? name;
        if (string.Equals(method.Name, "ByName", StringComparison.Ordinal) && call.ArgumentList.Arguments.Count == 1)
        {
            name = call.ArgumentList.Arguments[0].Expression is LiteralExpressionSyntax { Token.Value: string literal } ? literal : null;
        }
        else
        {
            name = call.ArgumentList.Arguments.Count == 0 ? method.Name : null;
        }

        if (name is null)
        {
            return null;
        }

        return Published(collection, name, model);
    }

    // Collection.Name, the property the collection generator writes for an option of its own assembly (FDW-10204).
    private static int? OfOptionProperty(MemberAccessExpressionSyntax access, SemanticModel model, CancellationToken cancellationToken) =>
        model.GetSymbolInfo(access, cancellationToken).Symbol is IPropertySymbol { IsStatic: true } &&
        model.GetSymbolInfo(access.Expression, cancellationToken).Symbol is INamedTypeSymbol collection
            ? Published(collection, access.Name.Identifier.ValueText, model)
            : null;

    private static int? Published(INamedTypeSymbol collection, string name, SemanticModel model)
    {
        var (outcome, number) = NamedCodeIndex.For(model.Compilation).Find(collection, name);
        return outcome == NamedCodeIndex.Outcome.Found ? number : null;
    }

    private static int? ConstantResultCode(ITypeSymbol type)
    {
        foreach (var member in type.GetMembers("ResultCode"))
        {
            if (member is IFieldSymbol { IsConst: true, DeclaredAccessibility: Accessibility.Public, ConstantValue: int number })
            {
                return number;
            }
        }

        return null;
    }

    // Why a local assigned once only: with two assignments the value is one of two, and a number stated for one of them would be a guess.
    private static ExpressionSyntax? OnlyValue(IdentifierNameSyntax identifier, SemanticModel model, CancellationToken cancellationToken)
    {
        if (model.GetSymbolInfo(identifier, cancellationToken).Symbol is not ILocalSymbol local)
        {
            return null;
        }

        var values = new List<ExpressionSyntax>();
        foreach (var reference in local.DeclaringSyntaxReferences)
        {
            if (reference.GetSyntax(cancellationToken) is VariableDeclaratorSyntax { Initializer: { } initializer })
            {
                values.Add(initializer.Value);
            }
        }

        if (FunctionBody(identifier) is { } body)
        {
            foreach (var node in body.DescendantNodes())
            {
                if (node is AssignmentExpressionSyntax { Left: IdentifierNameSyntax left } assignment &&
                    assignment.IsKind(SyntaxKind.SimpleAssignmentExpression) &&
                    string.Equals(left.Identifier.ValueText, local.Name, StringComparison.Ordinal) &&
                    SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(left, cancellationToken).Symbol, local))
                {
                    values.Add(assignment.Right);
                }
            }
        }

        return values.Count == 1 ? values[0] : null;
    }

    // Why the whole function: the local may be assigned after its declaration, anywhere in the body that declares it.
    private static SyntaxNode? FunctionBody(SyntaxNode node)
    {
        foreach (var ancestor in node.Ancestors())
        {
            if (ancestor is BaseMethodDeclarationSyntax or LocalFunctionStatementSyntax or AnonymousFunctionExpressionSyntax or AccessorDeclarationSyntax)
            {
                return ancestor;
            }
        }

        return null;
    }
}
