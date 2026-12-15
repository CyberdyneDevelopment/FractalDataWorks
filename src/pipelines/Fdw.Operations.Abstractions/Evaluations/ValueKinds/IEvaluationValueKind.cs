using System;
using System.Collections.Generic;
using Fdw.Collections;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>
/// The kind of value a subject's fact or an evaluation's field holds (FDW-9499): the type of the value and the comparisons a rule's condition on it accepts. It replaces the
/// if-chain over CLR types that <c>EvaluationFieldOperators</c> was.
/// </summary>
public interface IEvaluationValueKind : ITypeOption<int, IEvaluationValueKind>
{
    /// <summary>Gets the type of the value.</summary>
    Type ValueType { get; }

    /// <summary>Gets the comparisons a condition on a value of this kind accepts: names of FilterOperators options, in the order a builder offers them.</summary>
    IReadOnlyList<string> Operators { get; }

    /// <summary>Gets a value indicating whether a value of this kind is read as a number, as an HCL-LCL evaluation measures it (FDW-9501).</summary>
    bool IsNumber { get; }

    /// <summary>Reads a value of this kind as a number (FDW-9501): a count or a number as it is, a duration in milliseconds.</summary>
    /// <param name="value">The value, as a subject reports it.</param>
    /// <returns>The number; none when the value is none or the kind is not a number.</returns>
    double? Number(object? value);
}
