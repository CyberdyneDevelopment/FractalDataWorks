using System;
using System.Diagnostics.CodeAnalysis;

namespace Fdw.Results;

/// <summary>
/// Declares a range of result codes a method can return in a failed result, first and last included (FDW-5476).
/// </summary>
/// <remarks>
/// A category is a range: 20000 to 29999 is band 2. Where a member can return any code of a band, state the band here and the
/// codes there one by one with <see cref="ReturnsResultCodesAttribute"/> only where it returns a few. The rules for where to
/// put it, and why it is not inherited, are on <see cref="ReturnsResultCodesAttribute"/>.
/// </remarks>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class | AttributeTargets.Interface, AllowMultiple = true, Inherited = false)]
[ExcludeFromCodeCoverage]
public sealed class ReturnsResultCodeRangeAttribute : Attribute
{
    /// <summary>
    /// Declares the range of codes the member can return.
    /// </summary>
    /// <param name="first">The first code of the range.</param>
    /// <param name="last">The last code of the range; not below <paramref name="first"/>.</param>
    public ReturnsResultCodeRangeAttribute(int first, int last)
    {
        First = first;
        Last = last;
    }

    /// <summary>
    /// Gets the first code of the range.
    /// </summary>
    public int First { get; }

    /// <summary>
    /// Gets the last code of the range.
    /// </summary>
    public int Last { get; }
}
