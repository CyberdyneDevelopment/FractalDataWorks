using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace Fdw.Registration.SourceGenerators;

/// <summary>
/// What the module initializer generators report where they cannot register an option (FDW-3499).
/// </summary>
internal static class RegistrationDiagnostics
{
    private static readonly DiagnosticDescriptor Unconstructible = new(
        id: "FDWRG001",
        title: "Option Cannot Be Constructed",
        messageFormat: "Option '{0}' of '{1}' has no public parameterless constructor, so it cannot be registered",
        category: "Registration",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "The module initializer registers an option by constructing it. Give the option a public parameterless constructor. A [TypeOption] for its own assembly only can set RestrictToCurrentCompilation instead; [Implementation] has no such setting.");

    private static readonly DiagnosticDescriptor ReplacementConflict = new(
        id: "FDWRG002",
        title: "Two Replacements Of One Type",
        messageFormat: "'{0}' is replaced by more than one type: {1}",
        category: "Registration",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Two [Replaces] attributes name the same type, so neither replacement can be chosen. Keep one.");

    public static void ReportUnconstructible(SourceProductionContext context, string option, string collection) =>
        context.ReportDiagnostic(Diagnostic.Create(Unconstructible, Location.None, option, collection));

    /// <summary>Reports the conflicting replacements of the options one generator registers.</summary>
    public static void ReportConflicts(
        SourceProductionContext context,
        IReadOnlyList<(string Original, string Replacements)> conflicts,
        IEnumerable<string> optionNames)
    {
        var names = new HashSet<string>(optionNames, StringComparer.Ordinal);
        foreach (var (original, replacements) in conflicts.Where(c => names.Contains(c.Original)))
        {
            context.ReportDiagnostic(Diagnostic.Create(ReplacementConflict, Location.None, original, replacements));
        }
    }
}
