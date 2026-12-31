using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Fdw.Analyzers;

/// <summary>
/// FDW066 (FDW-5476): a method that returns a result, or makes a message with no number of its own (FDW-6005), declares the result codes it can return, with
/// <c>[ReturnsResultCodes]</c> or <c>[ReturnsResultCodeRange]</c> on the method, or on its class or interface as the default for
/// its members. The declaration is what lets a caller, in this assembly or another, check that it deals with each code.
/// </summary>
/// <remarks>
/// <para>
/// A method returns a result when its return type, or the type a Task or ValueTask of it carries, is or implements
/// a result union of Fdw.Results, resolved by the real symbol. An interface member, an abstract method, an override and an
/// implementation each state their own list: the attribute is not inherited, and FDW065 holds the list of an override or
/// implementation inside its base member's.
/// </para>
/// <para>
/// The rule ships disabled. A domain switches the declarations on in <c>public/.editorconfig</c> with
/// <c>dotnet_diagnostic.FDW066.severity = error</c> (and FDW065), and the enforcement, FDW064, after every method of the domain
/// declares its codes. Nothing is reported in a domain that has not switched it on.
/// </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class UndeclaredResultCodesAnalyzer : DiagnosticAnalyzer
{
    /// <summary>
    /// Diagnostic ID for a result-returning method that declares no result codes.
    /// </summary>
    public const string DiagnosticId = "FDW066";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        "A method that returns a result declares the result codes it can return",
        "Method '{0}' {1} but declares no result codes: add [ReturnsResultCodes] or [ReturnsResultCodeRange] to it{2}{3}",
        "Usage",
        DiagnosticSeverity.Error,
        isEnabledByDefault: false,
        description: "A caller can deal with each failure a method returns only if the method says which ones. State them as single codes and ranges on the method (on the interface member where the method is reached through an interface), or as a default on its class. A method that makes a message with no number of its own states them on itself.");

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
            if (!symbols.CanDeclare)
            {
                return;
            }

            compilationContext.RegisterSyntaxNodeAction(nodeContext => AnalyzeMethod(nodeContext, symbols), SyntaxKind.MethodDeclaration);
        });
    }

    private static void AnalyzeMethod(SyntaxNodeAnalysisContext context, ResultCodeSymbols symbols)
    {
        var declaration = (MethodDeclarationSyntax)context.Node;
        if (context.SemanticModel.GetDeclaredSymbol(declaration, context.CancellationToken) is not { } method ||
            method.IsImplicitlyDeclared ||
            !(symbols.IsUnion(method.ReturnType) || symbols.IsMessageHelper(method)) ||
            symbols.IsMachinery(method) ||
            DeclaredResultCodes.ForReturns(method, symbols) is not null)
        {
            return;
        }

        // Why a message-making method is told to declare on itself: its type's list is the default of the members that return a result, and is
        // not read for it (DeclaredResultCodes.ForReturns).
        var message = symbols.IsMessageHelper(method);
        var facts = Facts(declaration, method, context, symbols);
        context.ReportDiagnostic(Diagnostic.Create(
            Rule,
            declaration.Identifier.GetLocation(),
            facts,
            method.Name,
            message ? "makes a message with no number of its own" : "returns a result",
            message ? string.Empty : ", or to its type as the default for its members",
            facts.TryGetValue(ResultCodeProperties.Blocker, out var blocker) ? " (the fix cannot write it: it " + blocker + ")" : string.Empty));
    }

    // Why the codes the returns carry: the fix writes them as the method's list. They are stated only when every return is known,
    // and for a method with a body; an interface member or an abstract method has nothing to read, and a list made up for it would
    // say it returns no failure. When they are not stated, the reasons are: what stopped it, for the message and for whoever counts
    // the roots of a domain. Every return is read, so all the reasons are given, not only the first.
    private static ImmutableDictionary<string, string?> Facts(MethodDeclarationSyntax declaration, IMethodSymbol method, SyntaxNodeAnalysisContext context, ResultCodeSymbols symbols)
    {
        var none = ImmutableDictionary<string, string?>.Empty;
        if (declaration.Body is null && declaration.ExpressionBody is null)
        {
            return none.Add(ResultCodeProperties.Blocker, "has no body (an interface or abstract member)");
        }

        var blockers = new List<string>();
        var assemblies = new List<string>();
        var returns = new ResultReturnCodes(context.SemanticModel, symbols, context.CancellationToken, blockers, assemblies);
        var carried = ResultCodeSet.Empty;
        var known = true;
        foreach (var expression in ResultDealing.ReturnedExpressions(declaration))
        {
            if (returns.OfReturn(expression, method) is not { } codes)
            {
                known = false;
                continue;
            }

            carried = carried.Union(codes);
        }

        if (known)
        {
            return none.Add(ResultCodeProperties.Carried, carried.ToText());
        }

        var stopped = none.Add(ResultCodeProperties.Blocker, string.Join("; ", blockers.Distinct(System.StringComparer.Ordinal).OrderBy(reason => reason, System.StringComparer.Ordinal)));
        return assemblies.Count == 0
            ? stopped
            : stopped.Add(ResultCodeProperties.BlockerAssemblies, string.Join(";", assemblies.Distinct(System.StringComparer.Ordinal).OrderBy(name => name, System.StringComparer.Ordinal)));
    }
}
