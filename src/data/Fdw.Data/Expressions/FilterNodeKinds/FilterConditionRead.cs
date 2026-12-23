using System.Diagnostics.CodeAnalysis;
using Fdw.Data.Abstractions;

namespace Fdw.Data;

/// <summary>A condition of a filter tree and the container whose field it tests.</summary>
/// <param name="Container">The container a related rows node gives; null for the container being filtered.</param>
/// <param name="Condition">The condition.</param>
[ExcludeFromCodeCoverage]
public sealed record FilterConditionRead(string? Container, IFilterCondition Condition);
