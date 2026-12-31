using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Fdw.CodeFixes;

/// <summary>A method whose own exact list names an old number of a move (FDW-6097).</summary>
internal sealed class RefreshCandidate(DocumentId document, MethodDeclarationSyntax syntax, Diagnostic diagnostic, List<RefreshAttributeLine> lines)
{
    /// <summary>Gets the document the method is in.</summary>
    public DocumentId Document { get; } = document;

    /// <summary>Gets the method.</summary>
    public MethodDeclarationSyntax Syntax { get; } = syntax;

    /// <summary>Gets the diagnostic the solver is handed to load the method: the shape FDW066 reports, at the method's name.</summary>
    public Diagnostic Diagnostic { get; } = diagnostic;

    /// <summary>Gets each <c>[ReturnsResultCodes]</c> attribute of the method.</summary>
    public List<RefreshAttributeLine> Lines { get; } = lines;
}
