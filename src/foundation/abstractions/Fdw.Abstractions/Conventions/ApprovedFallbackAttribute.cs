using System;
using System.Diagnostics.CodeAnalysis;

namespace Fdw.Conventions;

/// <summary>
/// Marks a member whose <c>??</c> or <c>??=</c> fallbacks are approved, with the reason for the approval. FDW055 reports
/// every other fallback: a missing value fails loud (a MessageLogging message and a non-success result) instead of
/// being replaced with an assumed one.
/// </summary>
/// <remarks>
/// Why a reason is required: the no-fallbacks rule allows a fallback only with explicit approval, and the
/// reason is the record of that approval where the code is read. An empty reason is itself reported (FDW-3580).
/// </remarks>
[AttributeUsage(
    AttributeTargets.Method | AttributeTargets.Constructor | AttributeTargets.Property | AttributeTargets.Field,
    AllowMultiple = false,
    Inherited = false)]
[ExcludeFromCodeCoverage]
public sealed class ApprovedFallbackAttribute : Attribute
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ApprovedFallbackAttribute"/> class.
    /// </summary>
    /// <param name="reason">Why the fallback was approved.</param>
    public ApprovedFallbackAttribute(string reason)
    {
        Reason = reason;
    }

    /// <summary>
    /// Gets why the fallback was approved.
    /// </summary>
    public string Reason { get; }
}
