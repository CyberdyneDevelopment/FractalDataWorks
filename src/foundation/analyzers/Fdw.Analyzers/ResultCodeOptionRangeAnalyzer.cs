using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Fdw.Analyzers;

/// <summary>
/// FDW067 (FDW-5476): a result type option that handles one code, <c>[ResultCodeOption(n)]</c>, handles a code of the canonical range
/// only: <c>n % 10000</c> is below 1000. A code in a package's own range is handled by the option of its band.
/// </summary>
/// <remarks>
/// <para>
/// Why: RESULTCODE-CATALOG.md fixes, within each band, 0 to 999 for canonical codes, where the same error has the same number in
/// every package, and 1000 and above for each package's own codes, where two packages share a number by design and only the
/// prefix tells them apart. <c>ResultTypes.ByCode</c> sees the number and not the prefix, so an option for one package's own number
/// would handle another package's failure of the same number.
/// </para>
/// <para>
/// FDW064 applies the same reading to coverage: a code in a package's own range is covered by an option of its band only. The attribute
/// is resolved by its real symbol. The rule ships disabled and is switched on with the declarations in <c>public/.editorconfig</c>.
/// </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ResultCodeOptionRangeAnalyzer : DiagnosticAnalyzer
{
    /// <summary>
    /// Diagnostic ID for a single-code result type option on a code of a package's own range.
    /// </summary>
    public const string DiagnosticId = "FDW067";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        "A single-code result type option handles a canonical code",
        "Result type option '{0}' handles code {1}, which is in a package's own range (1000 or more within its band): ByCode cannot tell packages apart by prefix, so leave the code to the option of its band",
        "Usage",
        DiagnosticSeverity.Error,
        isEnabledByDefault: false,
        description: "A single-code option is allowed only for a canonical code, where n % 10000 is below 1000 and the same error has the same number in every package. A code from 1000 up in its band is a package's own, shared by design with other packages, and is handled by the band's option.");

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
            if (symbols.CodeOption is null)
            {
                return;
            }

            compilationContext.RegisterSymbolAction(symbolContext => AnalyzeType(symbolContext, symbols), SymbolKind.NamedType);
        });
    }

    private static void AnalyzeType(SymbolAnalysisContext context, ResultCodeSymbols symbols)
    {
        var type = (INamedTypeSymbol)context.Symbol;
        foreach (var attribute in type.GetAttributes())
        {
            if (SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, symbols.CodeOption) &&
                attribute.ConstructorArguments.Length == 1 &&
                attribute.ConstructorArguments[0].Value is int code &&
                ResultTypeOptions.IsOwnRange(code))
            {
                var reference = attribute.ApplicationSyntaxReference;
                var location = reference is null
                    ? type.Locations[0]
                    : reference.GetSyntax(context.CancellationToken).GetLocation();
                context.ReportDiagnostic(Diagnostic.Create(Rule, location, type.Name, code.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            }
        }
    }
}
