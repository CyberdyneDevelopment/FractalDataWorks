using System.Collections.Generic;
using Fdw.CodeFixes;
using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Testing;

namespace Fdw.Analyzers.Tests;

/// <summary>
/// A code fix test that runs the three analyzers whose diagnostics the result-code fix handles, FDW064, FDW065 and FDW066, with the
/// fix, and applies the fix and Fix All to the source (FDW-5478).
/// </summary>
/// <remarks>
/// Why a class of its own: one fix provider serves three analyzers, and the test framework runs the analyzer it is given as a type
/// argument. The framework applies the fix one diagnostic at a time and through Fix All in the document, the project and the solution,
/// compiles the result, and checks that it equals the expected source and that no diagnostic of these analyzers is left.
/// </remarks>
internal sealed class ResultCodeFixTest : CSharpCodeFixTest<UndeclaredResultCodesAnalyzer, ResultCodeFixProvider, DefaultVerifier>
{
    /// <inheritdoc/>
    protected override IEnumerable<DiagnosticAnalyzer> GetDiagnosticAnalyzers()
    {
        yield return new UndeclaredResultCodesAnalyzer();
        yield return new ReturnedCodeOutsideListAnalyzer();
        yield return new ReceivedFailureNotDealtWithAnalyzer();
    }
}
