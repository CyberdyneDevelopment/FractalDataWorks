using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Fdw.Analyzers;

/// <summary>
/// FDW065 (FDW-5476): a method returns only result codes it declared. Three things are reported: a returned result that can carry
/// a code outside the method's declared list; a declared list that is not inside the list of the base member the method overrides
/// or the interface member it implements (and a <c>[ReturnsCodesOfArgument]</c> naming a parameter that member does not name, at the same
/// position); and a
/// <c>[ReturnsResultCodeRange]</c> whose last code is below its first.
/// </summary>
/// <remarks>
/// <para>
/// What a returned result can carry is worked out by <see cref="ResultReturnCodes"/> from the real symbols of what it is made of:
/// the number (EventId) of a message-logging method inside <c>Failure.From</c>, the declared list of a called method, a
/// cause passed up through <c>PassUp</c>, <c>WithoutValue</c>, <c>Caused</c> or <c>WithDetails</c>, and the declared lists of the ResultTypes options
/// for a dispatch line. A return whose codes cannot be worked out is not reported.
/// </para>
/// <para>
/// A method that makes a message with no number of its own is checked the same way against the list on itself: its returns are read as
/// messages, and a <c>null</c> return carries nothing (FDW-6005). A method with no list is not checked here: FDW066 reports it. The rule ships disabled and is switched on with the declarations
/// in <c>public/.editorconfig</c>.
/// </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ReturnedCodeOutsideListAnalyzer : DiagnosticAnalyzer
{
    /// <summary>
    /// Diagnostic ID for a returned result code outside the declared list.
    /// </summary>
    public const string DiagnosticId = "FDW065";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        "A method returns only the result codes it declared",
        "{0}",
        "Usage",
        DiagnosticSeverity.Error,
        isEnabledByDefault: false,
        description: "A method that returns a result states the codes it can return, and what it returns stays inside that list: a failure it makes from a message of another code, or passes up from a call that can return one, belongs in the list. An override or implementation lists no code its base member or interface member does not.");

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

            compilationContext.RegisterSymbolAction(symbolContext => AnalyzeDeclaration(symbolContext, symbols), SymbolKind.Method);
            compilationContext.RegisterSyntaxNodeAction(nodeContext => AnalyzeReturn(nodeContext, symbols), SyntaxKind.ReturnStatement);
            compilationContext.RegisterSyntaxNodeAction(nodeContext => AnalyzeExpressionBody(nodeContext, symbols), SyntaxKind.ArrowExpressionClause);
        });
    }

    private static void AnalyzeDeclaration(SymbolAnalysisContext context, ResultCodeSymbols symbols)
    {
        var method = (IMethodSymbol)context.Symbol;
        if (method.MethodKind is not (MethodKind.Ordinary or MethodKind.ExplicitInterfaceImplementation) ||
            !(symbols.IsUnion(method.ReturnType) || symbols.IsMessageHelper(method)) ||
            symbols.IsMachinery(method) ||
            method.Locations.Length == 0)
        {
            return;
        }

        foreach (var empty in DeclaredResultCodes.EmptyRanges(method, symbols))
        {
            var reference = empty.ApplicationSyntaxReference;
            var location = reference is null ? method.Locations[0] : reference.GetSyntax(context.CancellationToken).GetLocation();
            context.ReportDiagnostic(Diagnostic.Create(Rule, location, "A [ReturnsResultCodeRange] on '" + method.Name + "' ends before it starts, so it declares no code"));
        }

        // Why Own and not Of: a type-level list is the default of the members that declare none, so an implementer that declares only at its
        // class is held to its contract all the same (FDW-5806).
        if (DeclaredResultCodes.ForReturns(method, symbols) is not { } own)
        {
            return;
        }

        var named = DeclaredResultCodes.NamedPositions(method, symbols);
        foreach (var (member, bound) in DeclaredResultCodes.Bounds(method, symbols))
        {
            // Why the position and not the name: an override or an implementation may call a parameter something else, and the declaration
            // is about the argument handed there (FDW-5881).
            var memberNamed = DeclaredResultCodes.NamedPositions(member, symbols);
            foreach (var position in named.Where(position => !memberNamed.Contains(position)))
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    Rule,
                    method.Locations[0],
                    "Method '" + method.Name + "' returns the codes of the argument handed to its parameter '" + method.Parameters[position].Name +
                    "', which '" + member.ContainingType.Name + "." + member.Name + "' does not name"));
            }

            var outside = bound.Missing(own);
            if (!outside.IsEmpty)
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    Rule,
                    method.Locations[0],
                    "Method '" + method.Name + "' declares " + outside + ", which '" + member.ContainingType.Name + "." + member.Name + "' does not"));
            }
        }
    }

    private static void AnalyzeReturn(SyntaxNodeAnalysisContext context, ResultCodeSymbols symbols)
    {
        var statement = (ReturnStatementSyntax)context.Node;
        if (statement.Expression is { } returned)
        {
            Check(context, symbols, statement, returned);
        }
    }

    private static void AnalyzeExpressionBody(SyntaxNodeAnalysisContext context, ResultCodeSymbols symbols)
    {
        var body = (ArrowExpressionClauseSyntax)context.Node;
        if (body.Parent is MethodDeclarationSyntax)
        {
            Check(context, symbols, body, body.Expression);
        }
    }

    private static void Check(SyntaxNodeAnalysisContext context, ResultCodeSymbols symbols, SyntaxNode site, ExpressionSyntax returned)
    {
        if (ResultDealing.EnclosingMethod(site) is not { } declaration ||
            context.SemanticModel.GetDeclaredSymbol(declaration, context.CancellationToken) is not { } method ||
            !(symbols.IsUnion(method.ReturnType) || symbols.IsMessageHelper(method)) ||
            symbols.IsMachinery(method) ||
            DeclaredResultCodes.ForReturns(method, symbols) is not { } declared ||
            new ResultReturnCodes(context.SemanticModel, symbols, context.CancellationToken).OfReturn(returned, method) is not { } carried)
        {
            return;
        }

        var outside = declared.Missing(carried);
        if (!outside.IsEmpty)
        {
            // Why only a list of the method's own: the fix adds the codes to it, and a default of the type is not the method's to edit.
            var properties = DeclaredResultCodes.Of(method, symbols) is null
                ? ImmutableDictionary<string, string?>.Empty
                : ImmutableDictionary<string, string?>.Empty.Add(ResultCodeProperties.Missing, outside.ToText());
            context.ReportDiagnostic(Diagnostic.Create(
                Rule,
                returned.GetLocation(),
                properties,
                "Method '" + method.Name + "' can return " + outside + ", which it does not declare (declared: " + declared + ")"));
        }
    }
}
