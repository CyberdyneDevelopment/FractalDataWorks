using System.Collections.Generic;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Fdw.CodeFixes;

/// <summary>One <c>[ReturnsResultCodes]</c> line and the numbers it is given (FDW-6097).</summary>
internal sealed class RefreshRewrite(AttributeSyntax attribute, List<int> numbers)
{
    /// <summary>Gets the attribute as it was found.</summary>
    public AttributeSyntax Attribute { get; } = attribute;

    /// <summary>Gets the numbers the line holds after the rewrite; none for the bare form.</summary>
    public List<int> Numbers { get; } = numbers;
}
