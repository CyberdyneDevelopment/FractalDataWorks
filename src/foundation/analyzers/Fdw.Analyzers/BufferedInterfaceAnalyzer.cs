using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Fdw.Analyzers;

/// <summary>
/// FDW084 and FDW085 (FDW-9639): what an interface marked <c>[Buffered]</c> may hold, and which interfaces may not be marked. The generated writer queues
/// each call and writes it later, so a queued call cannot hand its caller an answer, and a call whose caller must wait for it cannot be queued.
/// </summary>
/// <remarks>
/// <para>
/// FDW084: a member of a buffered interface, its own or one it inherits, that answers its caller (a method that returns a value other than a <c>Task</c> or
/// a <c>ValueTask</c>, or through an <c>out</c> or <c>ref</c> parameter, and every property and event) is refused unless it is marked <c>[Inline]</c>,
/// which the writer calls straight through.
/// </para>
/// <para>
/// FDW085: <c>[Buffered]</c> on an interface marked <c>[MustStayInline("why")]</c>, or on one that extends such an interface, is refused, naming each
/// reason. The interfaces are found by their attribute, never by a list here.
/// </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class BufferedInterfaceAnalyzer : DiagnosticAnalyzer
{
    /// <summary>Diagnostic ID for a member of a buffered interface that answers its caller and is not marked [Inline].</summary>
    public const string AnswersDiagnosticId = "FDW084";

    /// <summary>Diagnostic ID for [Buffered] on an interface that must stay inline.</summary>
    public const string MustStayInlineDiagnosticId = "FDW085";

    private const string BufferedAttributeName = "Fdw.Services.Buffering.BufferedAttribute";
    private const string InlineAttributeName = "Fdw.Services.Buffering.InlineAttribute";
    private const string MustStayInlineAttributeName = "Fdw.Services.Buffering.MustStayInlineAttribute";

    private static readonly DiagnosticDescriptor AnswersRule = new(
        AnswersDiagnosticId,
        "A buffered call answers its caller",
        "'{0}' of the buffered interface '{1}' answers its caller ({2}), and a queued call cannot: mark it [Inline] to call it straight through",
        "Usage",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "The writer generated for a [Buffered] interface queues each call and writes it later, so a member that returns a value, returns one through an out or ref parameter, or is a property or an event cannot be queued. Mark it [Inline], or make the caller state what it would have been answered (an id the caller makes) and return nothing.");

    private static readonly DiagnosticDescriptor MustStayInlineRule = new(
        MustStayInlineDiagnosticId,
        "An interface that must stay inline is buffered",
        "'{0}' is marked [Buffered], and its calls must be made while their caller waits: {1}",
        "Usage",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "An interface marked [MustStayInline(\"why\")], or one that extends it, is called while its caller waits for a reason it states. Its calls cannot be queued by a [Buffered] writer.");

    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [AnswersRule, MustStayInlineRule];

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSymbolAction(AnalyzeInterface, SymbolKind.NamedType);
    }

    private static void AnalyzeInterface(SymbolAnalysisContext context)
    {
        var type = (INamedTypeSymbol)context.Symbol;
        if (type.TypeKind != TypeKind.Interface || Attribute(type, BufferedAttributeName) is null)
            return;

        var at = type.Locations[0];
        var reasons = new[] { type }.Concat(type.AllInterfaces)
            .SelectMany(marked => marked.GetAttributes().Where(attribute => Is(attribute, MustStayInlineAttributeName)).Select(attribute => Reason(marked, attribute)))
            .ToList();
        if (reasons.Count > 0)
            context.ReportDiagnostic(Diagnostic.Create(MustStayInlineRule, at, type.Name, string.Join("; ", reasons)));

        foreach (var member in new[] { type }.Concat(type.AllInterfaces).SelectMany(declaring => declaring.GetMembers()).Where(member => !member.IsStatic && member.IsAbstract))
        {
            if (Answer(member) is { } answer && Attribute(member, InlineAttributeName) is null)
            {
                // Why at the buffered interface for an inherited member: the member may be declared in another assembly, and the buffered interface is what is refused.
                context.ReportDiagnostic(Diagnostic.Create(
                    AnswersRule, SymbolEqualityComparer.Default.Equals(member.ContainingType, type) ? member.Locations[0] : at, member.Name, type.Name, answer));
            }
        }
    }

    // How a member answers its caller, or null when it answers nothing and can be queued. Property and event accessors are judged with their property or event.
    private static string? Answer(ISymbol member)
    {
        if (member is IPropertySymbol)
            return "it is a property";
        if (member is IEventSymbol)
            return "it is an event";
        if (member is not IMethodSymbol { MethodKind: MethodKind.Ordinary } method)
            return null;
        if (method.Parameters.Any(parameter => parameter.RefKind is RefKind.Out or RefKind.Ref))
            return "it returns a value through an out or ref parameter";
        return method.ReturnsVoid || IsTaskWithoutValue(method.ReturnType) ? null : "it returns a value";
    }

    private static bool IsTaskWithoutValue(ITypeSymbol type)
        => type is INamedTypeSymbol { IsGenericType: false } named
            && (string.Equals(named.ToDisplayString(), "System.Threading.Tasks.Task", StringComparison.Ordinal)
                || string.Equals(named.ToDisplayString(), "System.Threading.Tasks.ValueTask", StringComparison.Ordinal));

    private static string Reason(INamedTypeSymbol marked, AttributeData attribute)
        => attribute.ConstructorArguments.FirstOrDefault().Value is string reason && !string.IsNullOrWhiteSpace(reason)
            ? marked.Name + ": " + reason
            : marked.Name + " states no reason";

    private static AttributeData? Attribute(ISymbol symbol, string name) => symbol.GetAttributes().FirstOrDefault(attribute => Is(attribute, name));

    private static bool Is(AttributeData attribute, string name) => string.Equals(attribute.AttributeClass?.ToDisplayString(), name, StringComparison.Ordinal);
}
