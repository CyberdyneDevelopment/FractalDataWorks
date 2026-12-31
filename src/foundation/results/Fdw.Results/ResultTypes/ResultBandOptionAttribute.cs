using System;
using System.Diagnostics.CodeAnalysis;

namespace Fdw.Results;

/// <summary>
/// States the one result category band a result type option handles (FDW-5475).
/// </summary>
/// <remarks>
/// Band N is every code from N * 10000 to N * 10000 + 9999: <c>ResultTypes.ByCode</c> reaches a band option as the code divided by
/// 10000, after it finds no option for the code itself. See <see cref="ResultCodeOptionAttribute"/> for why this is an attribute.
/// </remarks>
/// <param name="band">The band, 1 to 15, the Id of the option.</param>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
[ExcludeFromCodeCoverage]
public sealed class ResultBandOptionAttribute(int band) : Attribute
{
    /// <summary>Gets the band the option handles.</summary>
    public int Band { get; } = band;
}
