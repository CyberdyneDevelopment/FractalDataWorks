using System;
using System.Collections.Generic;
using Fdw.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Data.DataContainers.Abstractions.Results;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Data.DataContainers.Abstractions;

/// <summary>
/// Represents a field in a schema.
/// </summary>
public class SchemaField : ISchemaField
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SchemaField"/> class.
    /// </summary>
    /// <param name="name">The field name.</param>
    /// <param name="dataType">The field data type.</param>
    /// <param name="ordinal">The ordinal position.</param>
    public SchemaField(string name, Type dataType, int ordinal)
    {
        Name = name;
        DataType = dataType;
        Ordinal = ordinal;
    }

    /// <summary>
    /// Gets the field name.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// Gets the display name for UI purposes.
    /// </summary>
    public string DisplayName => Name;

    /// <summary>
    /// Gets the field's data type.
    /// </summary>
    public Type DataType { get; }

    /// <summary>
    /// Gets the ordinal position of this field in the schema.
    /// </summary>
    public int Ordinal { get; }

    /// <summary>
    /// Gets a value indicating whether this field is required.
    /// </summary>
    public bool IsRequired { get; init; }

    /// <summary>
    /// Gets a value indicating whether this field should be indexed.
    /// </summary>
    public bool IsIndexed { get; init; }

    /// <summary>
    /// Gets the maximum length for string fields.
    /// </summary>
    public int? MaxLength { get; init; }

    /// <summary>
    /// Gets the default value for this field.
    /// </summary>
    public object? DefaultValue { get; init; }

    /// <summary>
    /// Gets the field description.
    /// </summary>
    public string? Description { get; init; }

    /// <summary>
    /// Gets validation constraints for this field.
    /// </summary>
    public IReadOnlyList<IFieldConstraint> Constraints { get; init; } = Array.Empty<IFieldConstraint>();

    /// <summary>
    /// Gets metadata about this field.
    /// </summary>
    public IReadOnlyDictionary<string, object> Metadata { get; init; } = new Dictionary<string, object>(StringComparer.Ordinal);

    /// <summary>
    /// Validates a value for this field.
    /// </summary>
    /// <param name="value">The value to validate.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>A result indicating whether the value is valid.</returns>
    [ReturnsResultCodeRange(20000, 20001)]
    public Result ValidateValue(object? value, ILogger logger)
    {
        // Basic validation
        if (value == null)
        {
            return IsRequired
                ? Failure.From(DataContainerResultCodes.ByName("FieldRequired"),
                    logger, ResultDetails.Create("FieldName", Name))
                : Result.Succeeded();
        }

        if (!DataType.IsInstanceOfType(value))
        {
            return Failure.From(DataContainerResultCodes.ByName("FieldTypeMismatch"),
                logger, ResultDetails.Create("FieldName", Name, "ExpectedType", DataType.Name, "ActualType", value.GetType().Name));
        }

        return Result.Succeeded();
    }

    /// <summary>
    /// Attempts to convert a value to the field's data type.
    /// </summary>
    /// <param name="value">The value to convert.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>A result containing the converted value or failure.</returns>
    [ReturnsResultCodes(20000, 90002)]
    public Result<object?> ConvertValue(object? value, ILogger logger)
    {
        if (value == null)
        {
            return IsRequired
                ? Failure.From(DataContainerResultCodes.ByName("FieldRequired"),
                    logger, ResultDetails.Create("FieldName", Name))
                : Result<object?>.NoValue();
        }

        try
        {
            if (DataType.IsInstanceOfType(value))
                return Result<object?>.Succeeded(value);

            var converted = DecimalValues.ChangeType(value, DataType);
            return converted is null ? Result<object?>.NoValue() : Result<object?>.Succeeded(converted);
        }
        catch (Exception ex)
        {
            return Failure.From(DataContainerResultCodes.ByName("FieldConversionFailed"),
                logger, ResultDetails.Create("TargetType", DataType.Name, "ErrorMessage", ex.Message));
        }
    }
}