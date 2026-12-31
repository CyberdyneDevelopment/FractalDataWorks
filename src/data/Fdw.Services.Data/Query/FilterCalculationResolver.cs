using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;

namespace Fdw.Web.RestEndpoints.Query;

/// <summary>
/// Replaces the calculation references in a filter tree with the literal values the calculations yield, so the translator reads a
/// tree of literals and checks each against its field as it always has.
/// </summary>
/// <remarks>
/// <para>
/// Why before translation: the translator is synchronous and sees one condition at a time. The point that sees the whole filter
/// before the query runs is here, so every route that translates a filter resolves it first and the translator never meets a
/// reference.
/// </para>
/// <para>
/// A reference is resolved wherever a literal stands: a condition's value, the ends of a date range, the bounds of a Between. The
/// result is checked against the field's type, and every failure names the field and the calculation and refuses the query.
/// Nothing is dropped and nothing is defaulted. The tree that was given is not changed, so a view's stored filter keeps the
/// calculation's name and inputs.
/// </para>
/// </remarks>
internal sealed class FilterCalculationResolver
{
    private readonly IReadOnlyDictionary<string, QueryableField> _fields;
    private readonly IQueryRefusals _refusals;
    private readonly IFilterCalculations? _calculations;

    public FilterCalculationResolver(
        IReadOnlyDictionary<string, QueryableField> fields, IQueryRefusals refusals, IFilterCalculations? calculations)
    {
        _fields = fields;
        _refusals = refusals;
        _calculations = calculations;
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<QueryFilterNode?>> Resolve(QueryFilterNode? node, CancellationToken cancellationToken)
    {
        if (node is null)
        {
            return Result<QueryFilterNode?>.NoValue();
        }

        var resolved = await Node(node, cancellationToken).ConfigureAwait(false);
        return !resolved.HasSucceeded(out var resolvedValue)
            ? resolved.PassUp<QueryFilterNode?>()
            : resolvedValue is null ? Result<QueryFilterNode?>.NoValue() : Result<QueryFilterNode?>.Succeeded(resolvedValue);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<QueryFilterNode>> Node(QueryFilterNode node, CancellationToken cancellationToken)
    {
        if (node.Nodes is not null)
        {
            return await Group(node, node.Nodes, cancellationToken).ConfigureAwait(false);
        }

        // A condition on a field the resource does not declare is the translator's to refuse, with its own words.
        if (node.Field is null || !_fields.TryGetValue(node.Field, out var field))
        {
            return Result<QueryFilterNode>.Succeeded(node);
        }

        var value = await Value(node.Value, field, cancellationToken).ConfigureAwait(false);
        if (!value.HasSucceeded(out var valueValue))
        {
            return value.PassUp<QueryFilterNode>();
        }

        var start = await Slot(node.StartDate, field, cancellationToken).ConfigureAwait(false);
        if (!start.HasSucceeded(out var startValue))
        {
            return start.PassUp<QueryFilterNode>();
        }

        var end = await Slot(node.EndDate, field, cancellationToken).ConfigureAwait(false);
        return !end.HasSucceeded(out var endValue)
            ? end.PassUp<QueryFilterNode>()
            : Result<QueryFilterNode>.Succeeded(new QueryFilterNode
            {
                Field = node.Field,
                Operator = node.Operator,
                Value = valueValue,
                StartDate = startValue,
                EndDate = endValue,
            });
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<QueryFilterNode>> Group(
        QueryFilterNode node, IReadOnlyList<QueryFilterNode?> children, CancellationToken cancellationToken)
    {
        var resolved = new List<QueryFilterNode?>(children.Count);
        foreach (var child in children)
        {
            var next = child is null ? Result<QueryFilterNode?>.NoValue() : await Resolve(child, cancellationToken).ConfigureAwait(false);
            if (!next.HasSucceeded(out var nextValue))
            {
                return next.PassUp<QueryFilterNode>();
            }

            resolved.Add(nextValue);
        }

        return Result<QueryFilterNode>.Succeeded(new QueryFilterNode { Logic = node.Logic, Nodes = resolved });
    }

    // A condition's value: a reference itself, a Between whose bounds may be references, or a literal that stays as it is.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<JsonElement?>> Value(JsonElement? value, QueryableField field, CancellationToken cancellationToken)
    {
        if (value is not { } given || FilterCalculationReference.IsReference(given) || !IsObject(given))
        {
            return await Slot(value, field, cancellationToken).ConfigureAwait(false);
        }

        return await Bounds(given, field, cancellationToken).ConfigureAwait(false);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<JsonElement?>> Bounds(JsonElement bounds, QueryableField field, CancellationToken cancellationToken)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            foreach (var property in bounds.EnumerateObject())
            {
                writer.WritePropertyName(property.Name);
                var bound = await Slot(property.Value, field, cancellationToken).ConfigureAwait(false);
                if (!bound.HasSucceeded(out var boundValue))
                {
                    return bound;
                }

                boundValue!.Value.WriteTo(writer);
            }

            writer.WriteEndObject();
        }

        using var document = JsonDocument.Parse(stream.ToArray());
        return Result<JsonElement?>.Succeeded(document.RootElement.Clone());
    }

    // One value position: a reference is evaluated and replaced by its literal; anything else is returned as it was.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<JsonElement?>> Slot(JsonElement? value, QueryableField field, CancellationToken cancellationToken)
    {
        if (value is not { } given || !FilterCalculationReference.IsReference(given))
        {
            return value is null ? Result<JsonElement?>.NoValue() : Result<JsonElement?>.Succeeded(value);
        }

        var reference = FilterCalculationReference.Read(given, field.Name, _refusals);
        if (!reference.HasSucceeded(out var referenceValue))
        {
            return reference.PassUp<JsonElement?>();
        }

        var evaluated = await Evaluate(referenceValue!, field, cancellationToken).ConfigureAwait(false);
        return !evaluated.HasSucceeded(out var evaluatedValue)
            ? evaluated.PassUp<JsonElement?>()
            : Result<JsonElement?>.Succeeded(FilterCalculationLiterals.Literal(evaluatedValue!));
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<FilterCalculationValue>> Evaluate(
        FilterCalculationReference reference, QueryableField field, CancellationToken cancellationToken)
    {
        if (_calculations is null)
        {
            return _refusals.Invalid<FilterCalculationValue>(
                $"the filter on '{field.Name}' names calculation '{reference.Name}', but this host has no calculations to evaluate");
        }

        var inputs = new Dictionary<string, object?>(reference.Inputs.Count, StringComparer.Ordinal);
        foreach (var input in reference.Inputs)
        {
            var read = FilterCalculationLiterals.Input(input.Value, input.Key, reference.Name, _refusals);
            if (!read.HasSucceeded(out var readValue))
            {
                return read.PassUp<FilterCalculationValue>();
            }

            inputs[input.Key] = readValue;
        }

        var evaluated = await _calculations.Evaluate(reference.Name, inputs, cancellationToken).ConfigureAwait(false);
        if (evaluated.IsFailure)
        {
            return _refusals.Invalid<FilterCalculationValue>(
                $"calculation '{reference.Name}' for '{field.Name}' could not be evaluated: {evaluated.CurrentMessage}", evaluated.WithoutValue());
        }
        // A result that is neither a success nor a failure is a cancel: it passes up whole, never as this failure (FDW-6064).
        if (!evaluated.HasSucceeded(out var evaluatedValue))
            return evaluated.PassUp<FilterCalculationValue>();

        var checkedType = FilterCalculationLiterals.Check(evaluatedValue!, reference.Name, field, _refusals);
        return !checkedType.IsSuccess ? checkedType.PassUp<FilterCalculationValue>() : evaluated;
    }

    private static bool IsObject(JsonElement element)
    {
        return element.ValueKind == JsonValueKind.Object;
    }
}
