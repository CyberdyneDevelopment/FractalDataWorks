using System;
using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Fdw.Analyzers;

/// <summary>
/// FDW078 (FDW-8211): a default result union. <c>Result</c>, <c>Result&lt;T&gt;</c> and <c>Unsuccessful</c> of Fdw.Results are structs, and a default
/// one holds no case, so a switch over it throws.
/// </summary>
/// <remarks>
/// <para>Three shapes are reported:</para>
/// <list type="bullet">
/// <item><description><c>default</c>, with or without its type, where the value is one of these types.</description></item>
/// <item><description><c>new</c> of one of them with no argument, which is the same value.</description></item>
/// <item><description>A private field, or a get-only auto-property, that has no initializer and is never assigned in its type. Any write counts, and
/// so does an <c>out</c> or <c>ref</c> use, in every part of the type and in the types nested in it. Other code can assign any other member, so one
/// type cannot show that it is never assigned.</description></item>
/// <item><description>A call whose name ends in <c>OrDefault</c> (<c>FirstOrDefault</c>, <c>LastOrDefault</c>, <c>SingleOrDefault</c>,
/// <c>ElementAtOrDefault</c>, a dictionary's <c>GetValueOrDefault</c>) that answers one of these types and is not given the value to answer when
/// there is none (FDW-8212). <c>Nullable&lt;T&gt;.GetValueOrDefault()</c> is not reported: it is how a nullable union is read after its
/// <c>HasValue</c> check (UnsuccessfulChain walks a cause chain so), and telling a checked call from an unchecked one needs flow analysis this rule
/// does not make.</description></item>
/// </list>
/// <para>
/// The nullable types are left alone: their default is null, which is how "there is none" is stated.
/// </para>
/// <para>
/// Not seen: the elements of a new array, any other generic method that returns <c>default(T)</c>, a member that only some constructors assign,
/// and a default of a struct that holds a result.
/// </para>
/// <para>
/// Why an error by default, unlike FDW069 to FDW076: those rules met code that was already there, and these types are new. There is no code fix,
/// because nothing safe can be written in its place: a failure needs a reason and a success needs a value. The types are found by their symbols, so
/// the rule needs no compiler that can parse a union.
/// </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class DefaultResultAnalyzer : DiagnosticAnalyzer
{
    /// <summary>
    /// Diagnostic ID for a default result union.
    /// </summary>
    public const string DiagnosticId = "FDW078";

    // Tagged CompilationEnd because a member that is never assigned is reported once the whole compilation is read: it may be written from a type
    // nested in its own, which a type's own analysis does not see (r541). One descriptor for every report: the tests' {|FDW078:...|} markup finds
    // the rule by its id, and two descriptors with one id are refused (r542). An IDE then shows the rule only on a full analysis; the build is the same.
    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        "A result holds no case",
        "{0} holds no case, so a switch over it throws: give it a Failure, a Cancelled or a Succeeded result, or use the nullable type where there may be none",
        "Usage",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Result, Result<T> and Unsuccessful are unions, and a default one holds none of their cases. It answers false to IsSuccess, IsFailure and IsCancelled, and a switch over it throws. Return or assign a Failure, a Cancelled or a Succeeded result. Where there may be no result, use the nullable type.",
        customTags: WellKnownDiagnosticTags.CompilationEnd);

    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [Rule];

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterOperationAction(AnalyzeDefault, OperationKind.DefaultValue);
        context.RegisterOperationAction(AnalyzeCreation, OperationKind.ObjectCreation);
        context.RegisterOperationAction(AnalyzeOrDefault, OperationKind.Invocation);
        context.RegisterCompilationStartAction(StartCompilation);
    }

    private static void AnalyzeDefault(OperationAnalysisContext context)
    {
        if (IsResult(context.Operation.Type))
            context.ReportDiagnostic(Diagnostic.Create(Rule, context.Operation.Syntax.GetLocation(), Describe("A default", context.Operation.Type!)));
    }

    private static void AnalyzeCreation(OperationAnalysisContext context)
    {
        if (((IObjectCreationOperation)context.Operation).Arguments.IsEmpty && IsResult(context.Operation.Type))
            context.ReportDiagnostic(Diagnostic.Create(Rule, context.Operation.Syntax.GetLocation(), Describe("A new, empty", context.Operation.Type!)));
    }

    // Why the OrDefault calls (FDW-8212, r728): over results they answer default(T) when nothing matches, a result with no case. The 1.x idiom
    // "FirstOrDefault(r => !r.IsSuccess) is { } refused" is always taken for a struct, which is never null, so three validators and a flow step
    // answered a default for every input that had nothing to refuse (53 tests). The overloads given the value to answer (defaultValue) state one.
    private static void AnalyzeOrDefault(OperationAnalysisContext context)
    {
        var method = ((IInvocationOperation)context.Operation).TargetMethod;
        if (method.Name.EndsWith("OrDefault", StringComparison.Ordinal) &&
            method.ContainingType.OriginalDefinition.SpecialType != SpecialType.System_Nullable_T &&
            IsResult(method.ReturnType) &&
            !method.Parameters.Any(parameter => string.Equals(parameter.Name, "defaultValue", StringComparison.Ordinal)))
            context.ReportDiagnostic(Diagnostic.Create(Rule, context.Operation.Syntax.GetLocation(), $"What '{method.Name}' answers when there is none"));
    }

    // The members of every type, nested types included, are collected with every write the compilation holds, and the ones never written are
    // reported at its end.
    private static void StartCompilation(CompilationStartAnalysisContext context)
    {
        var members = new ConcurrentDictionary<ISymbol, bool>(SymbolEqualityComparer.Default);
        var assigned = new ConcurrentDictionary<ISymbol, bool>(SymbolEqualityComparer.Default);

        context.RegisterSymbolAction(type =>
        {
            foreach (var member in ((INamedTypeSymbol)type.Symbol).GetMembers().Where(member => OnlyItsTypeAssigns(member, type.CancellationToken)))
                members.TryAdd(member, true);
        }, SymbolKind.NamedType);

        context.RegisterOperationAction(operation =>
        {
            foreach (var initialized in Initialized(operation.Operation))
                assigned.TryAdd(initialized.OriginalDefinition, true);
        }, OperationKind.FieldInitializer, OperationKind.PropertyInitializer);

        context.RegisterOperationAction(operation =>
        {
            var reference = (IMemberReferenceOperation)operation.Operation;
            if (IsResult(reference.Type) && IsAssigned(reference))
                assigned.TryAdd(reference.Member.OriginalDefinition, true);
        }, OperationKind.FieldReference, OperationKind.PropertyReference);

        context.RegisterCompilationEndAction(end =>
        {
            foreach (var member in members.Keys)
            {
                if (!assigned.ContainsKey(member))
                    end.ReportDiagnostic(Diagnostic.Create(Rule, member.Locations[0], $"'{member.Name}', which is never assigned,"));
            }
        });
    }

    // Whether only the member's own type can assign it: a private field, or an auto-property with nothing but a get accessor.
    private static bool OnlyItsTypeAssigns(ISymbol member, CancellationToken cancellationToken) => member switch
    {
        IFieldSymbol { IsImplicitlyDeclared: false, DeclaredAccessibility: Accessibility.Private } field => IsResult(field.Type),
        IPropertySymbol { SetMethod: null, IsAbstract: false } property =>
            IsResult(property.Type) && property.ContainingType.TypeKind != TypeKind.Interface && IsAutoProperty(property, cancellationToken),
        _ => false,
    };

    private static bool IsAutoProperty(IPropertySymbol property, CancellationToken cancellationToken) =>
        property.DeclaringSyntaxReferences.Length == 1
        && property.DeclaringSyntaxReferences[0].GetSyntax(cancellationToken) is PropertyDeclarationSyntax { ExpressionBody: null, AccessorList: { } accessors }
        && accessors.Accessors.All(accessor => accessor.Body is null && accessor.ExpressionBody is null);

    private static ImmutableArray<ISymbol> Initialized(IOperation initializer) => initializer switch
    {
        IFieldInitializerOperation fields => [.. fields.InitializedFields],
        IPropertyInitializerOperation properties => [.. properties.InitializedProperties],
        _ => [],
    };

    // Any use that can write the member counts, so a member that may be assigned is never reported.
    private static bool IsAssigned(IOperation reference)
    {
        if (reference.Syntax.Parent is RefExpressionSyntax)
            return true;

        var current = reference;
        while (current.Parent is ITupleOperation or IConversionOperation)
            current = current.Parent;

        return current.Parent switch
        {
            IAssignmentOperation assignment => ReferenceEquals(assignment.Target, current),
            IArgumentOperation argument => argument.Parameter?.RefKind is RefKind.Ref or RefKind.Out,
            _ => false,
        };
    }

    private static string Describe(string what, ITypeSymbol type) => $"{what} '{type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)}'";

    // The nullable types are System.Nullable<T>, so they are not matched.
    private static bool IsResult(ITypeSymbol? type) =>
        type is INamedTypeSymbol { TypeKind: TypeKind.Struct, ContainingType: null } named
        && ((named.ContainingNamespace is { Name: "Results", ContainingNamespace: { Name: "Fdw", ContainingNamespace.IsGlobalNamespace: true } }
             && named is { Name: "Result", Arity: 0 or 1 } or { Name: "Unsuccessful", Arity: 0 })
            || UnionOfFailure.Is(named));
}
