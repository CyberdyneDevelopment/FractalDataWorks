using System;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Testing;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// The references the result-code tests compile their source against: the reference assemblies of the framework the tests run on, and the
/// real Fdw assemblies and the Microsoft.Extensions packages they use, as the test project's output folder holds them (FDW-5476, FDW-5478).
/// </summary>
/// <remarks>
/// Why the running framework and the real assemblies: the Microsoft.Extensions.Logging.Abstractions the Fdw assemblies reference uses
/// that framework's System.Runtime, and older reference assemblies fail every compilation that touches one of its types (CS1705). From
/// net11.0 the Microsoft.Extensions abstractions are in the framework itself, so the output folder holds none of them and only net11.0's
/// own reference assemblies have them (FDW-5472, r485: CS0246 for ILogger). The rules and the fix resolve the real symbols, so a test
/// against types declared in its source would pass while they matched nothing.
/// </remarks>
internal static class FdwTestReferences
{
    /// <summary>Gets the reference assemblies of the framework the tests target.</summary>
    // Why it is declared here: Microsoft.CodeAnalysis.Testing 1.1.4 has no set for net11.0.
    public static ReferenceAssemblies Framework { get; } =
        new("net11.0", new PackageIdentity("Microsoft.NETCore.App.Ref", "11.0.0"), Path.Combine("ref", "net11.0"));

    /// <summary>Gets the Fdw assemblies and Microsoft.Extensions packages of the test output folder, except the analyzers.</summary>
    public static MetadataReference[] All { get; } = Directory
        .GetFiles(AppContext.BaseDirectory, "*.dll")
        .Where(IsFramework)
        .Select(path => (MetadataReference)MetadataReference.CreateFromFile(path))
        .ToArray();

    private static bool IsFramework(string path)
    {
        var name = Path.GetFileName(path);
        var isAssembly = name.StartsWith("Fdw.", StringComparison.Ordinal) || name.StartsWith("Microsoft.Extensions.", StringComparison.Ordinal);
        return isAssembly && !name.Contains("Analyzers", StringComparison.Ordinal) && !name.Contains("CodeFixes", StringComparison.Ordinal);
    }
}
