using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace Fdw.Results;

/// <summary>
/// Declares result codes a method can return in a failed result, as single codes (FDW-5476).
/// </summary>
/// <remarks>
/// <para>
/// Why an attribute: a result's codes are a property of the method's body, and the caller sees only <see cref="Result"/>.
/// An attribute is written into metadata, so an analyzer reads the list of a method in another package, and through an
/// interface, which the data flow of one compilation cannot reach.
/// </para>
/// <para>
/// Put it on the interface member when the method is reached through an interface: each implementation states its own list
/// (the attribute is not inherited) and the analyzer holds it inside the member's. On a class or interface it is the default for
/// the result-returning members that carry no list of their own. Several attributes on one member add up, and
/// <see cref="ReturnsResultCodeRangeAttribute"/> states a range.
/// </para>
/// </remarks>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class | AttributeTargets.Interface, AllowMultiple = true, Inherited = false)]
[ExcludeFromCodeCoverage]
public sealed class ReturnsResultCodesAttribute : Attribute
{
    /// <summary>
    /// Declares the codes the member can return.
    /// </summary>
    /// <param name="codes">The result codes, each a number whose value divided by 10000 is its category.</param>
    public ReturnsResultCodesAttribute(params int[] codes)
    {
        Codes = codes;
    }

    /// <summary>
    /// Gets the codes the member can return.
    /// </summary>
    public IReadOnlyList<int> Codes { get; }
}
