using System;
using System.Diagnostics.CodeAnalysis;

namespace Fdw.Results;

/// <summary>
/// States the one result code a result type option handles (FDW-5475).
/// </summary>
/// <remarks>
/// Why an attribute beside the option's Id: the Id is passed to a base constructor, which an analyzer in another assembly cannot
/// read (a compiled constructor shows no initializer). A constant argument on the class can be read from metadata, so the analyzer
/// that checks every declared result code has an option reads this. A test pins that the argument equals the option's Id.
/// </remarks>
/// <param name="code">The code, 10000 or more; a number below 10000 is a band, stated with <see cref="ResultBandOptionAttribute"/>.</param>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
[ExcludeFromCodeCoverage]
public sealed class ResultCodeOptionAttribute(int code) : Attribute
{
    /// <summary>Gets the code the option handles.</summary>
    public int Code { get; } = code;
}
