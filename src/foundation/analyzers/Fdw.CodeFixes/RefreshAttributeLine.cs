using System.Collections.Generic;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Fdw.CodeFixes;

/// <summary>One <c>[ReturnsResultCodes(...)]</c> attribute of a member, as written (FDW-6097).</summary>
internal sealed class RefreshAttributeLine(AttributeSyntax syntax, List<int> numbers, bool allNumbers)
{
    /// <summary>Gets the attribute.</summary>
    public AttributeSyntax Syntax { get; } = syntax;

    /// <summary>Gets the numbers written as number literals, in the order written.</summary>
    public List<int> Numbers { get; } = numbers;

    /// <summary>Gets a value indicating whether every argument is a number literal; the refresh rewrites no other line.</summary>
    public bool AllNumbers { get; } = allNumbers;
}
