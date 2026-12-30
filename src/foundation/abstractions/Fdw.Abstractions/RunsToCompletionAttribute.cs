using System;
using System.Diagnostics.CodeAnalysis;

namespace Fdw.Abstractions;

/// <summary>
/// The work of a method that takes no CancellationToken, because stopping it halfway leaves a wrong or missing record.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
[ExcludeFromCodeCoverage]
public sealed class RunsToCompletionAttribute : Attribute
{
    /// <summary>Initializes a new instance of the <see cref="RunsToCompletionAttribute"/> class.</summary>
    /// <param name="reason">The record a stop would leave wrong or missing.</param>
    public RunsToCompletionAttribute(string reason) => Reason = reason;

    /// <summary>The record a stop would leave wrong or missing.</summary>
    public string Reason { get; }
}
