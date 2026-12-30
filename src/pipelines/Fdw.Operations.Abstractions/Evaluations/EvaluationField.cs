using System;
using System.Collections.Generic;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>
/// One value an evaluation measures or a subject reports (FDW-3936; its kind is an option of <see cref="EvaluationValueKinds"/> since FDW-9499): the field a rule criteria may
/// name.
/// </summary>
/// <param name="Name">The field name, as a rule's condition states it.</param>
/// <param name="Kind">The kind of value the field holds.</param>
/// <param name="Unit">The unit of the value, as the console shows it; empty for a value with none.</param>
/// <param name="Description">What the value is.</param>
public sealed record EvaluationField(string Name, IEvaluationValueKind Kind, string Unit, string Description)
{
    /// <summary>Gets the type of the value, from its kind.</summary>
    public Type ValueType => Kind.ValueType;

    /// <summary>Gets the comparisons the field accepts: the names of FilterOperators options, from its kind (FDW-4001).</summary>
    public IReadOnlyList<string> Operators => Kind.Operators;
}
