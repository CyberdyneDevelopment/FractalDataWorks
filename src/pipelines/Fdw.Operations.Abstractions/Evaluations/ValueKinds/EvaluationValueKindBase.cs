using System;
using System.Collections.Generic;
using Fdw.Collections;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>Base class for the options of <see cref="EvaluationValueKinds"/> (FDW-9499), using the CRTP pattern.</summary>
public abstract class EvaluationValueKindBase : TypeOptionBase<EvaluationValueKindBase>, IEvaluationValueKind
{
    /// <summary>The comparisons a value with an order accepts.</summary>
    protected static readonly IReadOnlyList<string> Ordered = ["Equal", "NotEqual", "GreaterThan", "GreaterThanOrEqual", "LessThan", "LessThanOrEqual"];

    /// <summary>The comparisons a text accepts.</summary>
    protected static readonly IReadOnlyList<string> Textual = ["Equal", "NotEqual", "Contains", "StartsWith", "EndsWith"];

    /// <summary>The comparisons a value with no order accepts.</summary>
    protected static readonly IReadOnlyList<string> Identity = ["Equal", "NotEqual"];

    // How a value of a number kind is read as a number; none for a kind that is not a number.
    private readonly Func<object, double>? _toNumber;

    /// <summary>Initializes a new instance of the <see cref="EvaluationValueKindBase"/> class.</summary>
    /// <param name="name">The option name.</param>
    /// <param name="description">What a value of the kind is, as the console shows it.</param>
    /// <param name="valueType">The type of the value.</param>
    /// <param name="operators">The comparisons a condition on the value accepts.</param>
    protected EvaluationValueKindBase(string name, string description, Type valueType, IReadOnlyList<string> operators)
        : base(name, name, description, "EvaluationValueKinds")
    {
        ValueType = valueType;
        Operators = operators;
    }

    /// <summary>Initializes a new instance of the <see cref="EvaluationValueKindBase"/> class for a kind whose values are numbers (FDW-9501).</summary>
    /// <param name="name">The option name.</param>
    /// <param name="description">What a value of the kind is, as the console shows it.</param>
    /// <param name="valueType">The type of the value.</param>
    /// <param name="operators">The comparisons a condition on the value accepts.</param>
    /// <param name="toNumber">How a value of the kind is read as a number.</param>
    protected EvaluationValueKindBase(string name, string description, Type valueType, IReadOnlyList<string> operators, Func<object, double> toNumber)
        : this(name, description, valueType, operators)
    {
        _toNumber = toNumber;
    }

    /// <inheritdoc/>
    public Type ValueType { get; }

    /// <inheritdoc/>
    public IReadOnlyList<string> Operators { get; }

    /// <inheritdoc/>
    public bool IsNumber => _toNumber is not null;

    /// <inheritdoc/>
    public double? Number(object? value) => value is null || _toNumber is null ? null : _toNumber(value);
}
