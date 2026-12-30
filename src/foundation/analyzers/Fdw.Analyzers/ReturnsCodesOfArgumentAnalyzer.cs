using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Fdw.Analyzers;

/// <summary>
/// FDW068 (FDW-5881): a <c>[ReturnsCodesOfArgument]</c> names only parameters of its method that are a result or a delegate returning
/// a result, a message or a result code (FDW-6170), or a string looked up in the collection the attribute states with <c>Collection</c>, and
/// names at least one.
/// </summary>
/// <remarks>
/// <para>
/// A name that is not a parameter of the method, a parameter that is neither a result nor a delegate returning a result (or a task of
/// one), and an attribute that names nothing each say something no reader can follow. The declaration is stated as an error.
/// </para>
/// <para>
/// Unlike FDW064 to FDW067 this rule ships enabled. Those rules judge code against declarations a domain is still writing, so a domain
/// switches them on when its declarations are done. This one checks the attribute's own statement, nothing else, and no code carries
/// the attribute yet: a wrong name would otherwise make a reader wait silently, and no domain has anything to finish first.
/// </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ReturnsCodesOfArgumentAnalyzer : DiagnosticAnalyzer
{
    /// <summary>
    /// Diagnostic ID for a declaration that names a parameter that cannot be followed.
    /// </summary>
    public const string DiagnosticId = "FDW068";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        "A declaration of the arguments a method returns the codes of names parameters that can be followed",
        "{0}",
        "Usage",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "[ReturnsCodesOfArgument] names the parameters of its own method whose arguments the method returns the codes of. Each name is a parameter of the method, and the parameter is a result, a delegate that returns a result or a task of one, a message, a result code, or a string the method looks a named code up by; a string parameter is named with Collection = typeof(the collection), in an attribute that names string parameters only. A delegate that returns a boolean or a plain value adds no code and is never named.");

    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [Rule];

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(compilationContext =>
        {
            var symbols = ResultCodeSymbols.For(compilationContext.Compilation);
            if (symbols.ReturnsOfArgument is null || !symbols.KnowsResults)
            {
                return;
            }

            compilationContext.RegisterSyntaxNodeAction(nodeContext => AnalyzeAttribute(nodeContext, symbols), SyntaxKind.Attribute);
        });
    }

    private static void AnalyzeAttribute(SyntaxNodeAnalysisContext context, ResultCodeSymbols symbols)
    {
        var attribute = (AttributeSyntax)context.Node;
        if (context.SemanticModel.GetSymbolInfo(attribute, context.CancellationToken).Symbol is not IMethodSymbol constructor ||
            !SymbolEqualityComparer.Default.Equals(constructor.ContainingType, symbols.ReturnsOfArgument) ||
            attribute.Parent?.Parent is not MethodDeclarationSyntax declaration ||
            context.SemanticModel.GetDeclaredSymbol(declaration, context.CancellationToken) is not { } method)
        {
            return;
        }

        if (attribute.ArgumentList is not { Arguments.Count: > 0 } list)
        {
            context.ReportDiagnostic(Diagnostic.Create(Rule, attribute.GetLocation(), "[ReturnsCodesOfArgument] on '" + method.Name + "' names no parameter"));
            return;
        }

        var collection = list.Arguments.FirstOrDefault(argument => string.Equals(argument.NameEquals?.Name.Identifier.ValueText, "Collection", StringComparison.Ordinal));
        if (collection is not null && !HasByName(collection, context))
        {
            context.ReportDiagnostic(Diagnostic.Create(Rule, collection.GetLocation(), "The Collection on '" + method.Name + "' is not a collection of named result codes: it has no static ByName(string) to look a name up in"));
        }

        if (!list.Arguments.Any(argument => argument.NameEquals is null))
        {
            context.ReportDiagnostic(Diagnostic.Create(Rule, attribute.GetLocation(), "[ReturnsCodesOfArgument] on '" + method.Name + "' names no parameter"));
            return;
        }

        foreach (var argument in list.Arguments.Where(argument => argument.NameEquals is null))
        {
            if (context.SemanticModel.GetConstantValue(argument.Expression, context.CancellationToken).Value is not string name)
            {
                context.ReportDiagnostic(Diagnostic.Create(Rule, argument.GetLocation(), "A parameter of '" + method.Name + "' is named by something that is not a constant string: write it with nameof"));
                continue;
            }

            if (Reason(method, name, symbols, collection is not null) is { } reason)
            {
                context.ReportDiagnostic(Diagnostic.Create(Rule, argument.GetLocation(), reason));
            }
        }
    }

    // Why these kinds: they are the shapes a reader can follow. A result, a delegate returning one, a message and a result code carry codes of
    // their own; a string carries the code it names only in a known collection, so it is named with one, and the collection of an attribute
    // applies to every name in it. A delegate that returns a boolean or a plain value adds no code, and naming it would say the method returns
    // something that no argument can supply.
    private static string? Reason(IMethodSymbol method, string name, ResultCodeSymbols symbols, bool withCollection)
    {
        var parameter = method.Parameters.FirstOrDefault(candidate => string.Equals(candidate.Name, name, StringComparison.Ordinal));
        if (parameter is null)
        {
            return "'" + name + "' is not a parameter of '" + method.Name + "'";
        }

        if (parameter.Type.SpecialType == SpecialType.System_String)
        {
            return withCollection
                ? null
                : "The string parameter '" + name + "' of '" + method.Name + "' is named with no Collection, so no reader knows which code a name handed to it stands for: add Collection = typeof(the collection it is looked up in)";
        }

        if (!(symbols.IsResultParameter(parameter) || symbols.IsResultDelegate(parameter) || symbols.IsMessage(parameter.Type) || symbols.IsResultCode(parameter.Type)))
        {
            return "The parameter '" + name + "' of '" + method.Name + "' is neither a result nor a delegate that returns one, so no argument handed to it carries a code";
        }

        return withCollection
            ? "The parameter '" + name + "' of '" + method.Name + "' is not a string, and the Collection of this attribute states where string parameters are looked up: name it in an attribute of its own"
            : null;
    }

    // Why the base types too: a collection calls ByName as its own, and the method may be declared on a base the collection derives from.
    private static bool HasByName(AttributeArgumentSyntax collection, SyntaxNodeAnalysisContext context)
    {
        if (collection.Expression is not TypeOfExpressionSyntax typeOf ||
            context.SemanticModel.GetTypeInfo(typeOf.Type, context.CancellationToken).Type is not { } type)
        {
            return false;
        }

        for (var current = type; current is not null; current = current.BaseType)
        {
            if (current.GetMembers("ByName").OfType<IMethodSymbol>().Any(byName =>
                    byName.IsStatic && byName.Parameters.Length == 1 && byName.Parameters[0].Type.SpecialType == SpecialType.System_String))
            {
                return true;
            }
        }

        return false;
    }
}
