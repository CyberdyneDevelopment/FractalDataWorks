using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Data.Builders.Results;

namespace Fdw.Data.Builders;

/// <summary>
/// Provides a fluent builder API for constructing <see cref="DataSetFieldConfiguration"/> instances.
/// </summary>
/// <remarks>
/// This builder implements a fluent interface for creating field configurations with validation.
/// It ensures all required properties are set before building the configuration instance.
/// </remarks>
public sealed class DataSetFieldConfigurationBuilder
{
    private string? _name;
    private string? _description;
    private string? _typeName;
    private bool _isKey;
    private bool _isRequired;
    // Whether the field may hold no value: stated by AsKey, AsRequired or AsOptional, and never assumed (FDW-3931).
    private bool? _isNullable;
    private bool _isIndexed;
    private int? _maxLength;
    private string? _defaultValue;
    // What a call was given that it cannot use; Build refuses with the first (FDW-7938).
    private readonly List<BuilderProblem> _problems = new();
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="DataSetFieldConfigurationBuilder"/> class.
    /// </summary>
    /// <param name="logger">The logger the refusals of <see cref="Build"/> are written to.</param>
    public DataSetFieldConfigurationBuilder(ILogger? logger = null)
    {
        _logger = logger ?? NullLogger.Instance;
    }

    /// <summary>
    /// Sets the field name.
    /// </summary>
    /// <param name="name">The name of the field.</param>
    /// <returns>This builder instance for method chaining.</returns>
    public DataSetFieldConfigurationBuilder WithName(string name)
    {
        _name = name;
        return this;
    }

    /// <summary>
    /// Sets the field description.
    /// </summary>
    /// <param name="description">A human-readable description of the field purpose.</param>
    /// <returns>This builder instance for method chaining.</returns>
    public DataSetFieldConfigurationBuilder WithDescription(string? description)
    {
        _description = description;
        return this;
    }

    /// <summary>
    /// Sets the field's data type to the one <c>DataTypes</c> option that reads a .NET type.
    /// </summary>
    /// <typeparam name="T">The .NET type of the field's values.</typeparam>
    /// <returns>This builder instance for method chaining.</returns>
    /// <remarks>When no option, or more than one, reads <typeparamref name="T"/>, <c>Build</c> refuses with <c>FieldTypeReadByNoDataType</c> or <c>FieldTypeReadByManyDataTypes</c>.</remarks>
    public DataSetFieldConfigurationBuilder WithType<T>() => WithType(typeof(T));

    /// <summary>
    /// Sets the field's data type to the one <c>DataTypes</c> option that reads a .NET type.
    /// </summary>
    /// <param name="type">The .NET type of the field's values.</param>
    /// <returns>This builder instance for method chaining.</returns>
    /// <remarks>
    /// The collection answers <c>DataTypes.ByClrType(type)</c>. When no option, or more than one, reads <paramref name="type"/>, <c>Build</c> refuses with
    /// <c>FieldTypeReadByNoDataType</c> or <c>FieldTypeReadByManyDataTypes</c>: the field's data type is then stated with <see cref="WithDataType"/> or
    /// <see cref="WithTypeName"/>.
    /// </remarks>
    public DataSetFieldConfigurationBuilder WithType(Type type)
    {
        var reading = DataTypes.ByClrType(type);
        if (reading.Count == 1)
        {
            _typeName = reading[0].Name;
            return this;
        }

        _problems.Add(reading.Count == 0
            ? new BuilderProblem(BuilderResultCodes.ByName("FieldTypeReadByNoDataType"), ResultDetails.Create("Type", type.ToString()).With("Call", "WithType"))
            : new BuilderProblem(
                BuilderResultCodes.ByName("FieldTypeReadByManyDataTypes"),
                ResultDetails.Create("Type", type.ToString())
                    .With("DataTypes", string.Join(", ", reading.Select(option => option.Name).OrderBy(name => name, StringComparer.Ordinal)))
                    .With("Call", "WithType")));
        return this;
    }

    /// <summary>
    /// Sets the field's data type to a <c>DataTypes</c> option.
    /// </summary>
    /// <param name="dataType">The option, such as <c>DataTypes.Int32</c>.</param>
    /// <returns>This builder instance for method chaining.</returns>
    public DataSetFieldConfigurationBuilder WithDataType(IDataType dataType)
    {
        _typeName = dataType.Name;
        return this;
    }

    /// <summary>
    /// Sets the field's data type by name.
    /// </summary>
    /// <param name="typeName">The name of a <c>DataTypes</c> option, such as <c>Int32</c> or <c>String</c>.</param>
    /// <returns>This builder instance for method chaining.</returns>
    /// <remarks><see cref="Build"/> refuses a name that is not an option's.</remarks>
    public DataSetFieldConfigurationBuilder WithTypeName(string typeName)
    {
        _typeName = typeName;
        return this;
    }

    /// <summary>
    /// Marks the field as part of the primary key.
    /// </summary>
    /// <returns>This builder instance for method chaining.</returns>
    /// <remarks>
    /// Key fields are automatically marked as required.
    /// </remarks>
    public DataSetFieldConfigurationBuilder AsKey()
    {
        _isKey = true;
        _isRequired = true;
        _isNullable = false;
        return this;
    }

    /// <summary>
    /// Marks the field as required (non-nullable).
    /// </summary>
    /// <returns>This builder instance for method chaining.</returns>
    public DataSetFieldConfigurationBuilder AsRequired()
    {
        _isRequired = true;
        _isNullable = false;
        return this;
    }

    /// <summary>
    /// Marks the field as optional (nullable).
    /// </summary>
    /// <returns>This builder instance for method chaining.</returns>
    /// <remarks>
    /// Key fields cannot be optional and will remain required.
    /// </remarks>
    public DataSetFieldConfigurationBuilder AsOptional()
    {
        if (!_isKey)
        {
            _isRequired = false;
            _isNullable = true;
        }
        return this;
    }

    /// <summary>
    /// Marks the field as indexed for searching and filtering.
    /// </summary>
    /// <returns>This builder instance for method chaining.</returns>
    public DataSetFieldConfigurationBuilder AsIndexed()
    {
        _isIndexed = true;
        return this;
    }

    /// <summary>
    /// Sets the maximum length for string fields.
    /// </summary>
    /// <param name="maxLength">The maximum allowed length for string values.</param>
    /// <returns>This builder instance for method chaining.</returns>
    public DataSetFieldConfigurationBuilder WithMaxLength(int maxLength)
    {
        _maxLength = maxLength;
        return this;
    }

    /// <summary>
    /// Sets the default value for the field.
    /// </summary>
    /// <param name="defaultValue">The default value as a string representation.</param>
    /// <returns>This builder instance for method chaining.</returns>
    public DataSetFieldConfigurationBuilder WithDefaultValue(string? defaultValue)
    {
        _defaultValue = defaultValue;
        return this;
    }

    /// <summary>
    /// Sets the default value for the field from an object.
    /// </summary>
    /// <param name="defaultValue">The default value which will be converted to string.</param>
    /// <returns>This builder instance for method chaining.</returns>
    public DataSetFieldConfigurationBuilder WithDefaultValue(object? defaultValue)
    {
        _defaultValue = defaultValue?.ToString();
        return this;
    }

    /// <summary>
    /// Builds a <see cref="DataSetFieldConfiguration"/> instance from the configured values.
    /// </summary>
    /// <returns>
    /// A result containing the constructed <see cref="DataSetFieldConfiguration"/> if validation succeeds,
    /// or a failure result with error details if validation fails.
    /// </returns>
    public IGenericResult<DataSetFieldConfiguration> Build()
    {
        if (_problems.Count > 0)
        {
            return GenericResult<DataSetFieldConfiguration>.Failure(_problems[0].Code, _logger, _problems[0].Details);
        }

        if (string.IsNullOrWhiteSpace(_name))
        {
            return GenericResult<DataSetFieldConfiguration>.Failure(BuilderResultCodes.ByName("FieldNameRequired"), _logger);
        }

        if (string.IsNullOrWhiteSpace(_typeName))
        {
            return GenericResult<DataSetFieldConfiguration>.Failure(BuilderResultCodes.ByName("FieldTypeRequired"), _logger);
        }

        if (ReferenceEquals(DataTypes.ByName(_typeName), DataTypes.NotFound))
        {
            return GenericResult<DataSetFieldConfiguration>.Failure(
                BuilderResultCodes.ByName("FieldTypeUnknown"),
                _logger,
                ResultDetails.Create().With("FieldName", _name).With("DataType", _typeName));
        }

        if (_maxLength.HasValue && _maxLength.Value <= 0)
        {
            return GenericResult<DataSetFieldConfiguration>.Failure(
                BuilderResultCodes.ByName("FieldInvalidMaxLength"),
                _logger,
                ResultDetails.Create().With("FieldName", _name));
        }

        if (_isNullable is not { } isNullable)
        {
            return GenericResult<DataSetFieldConfiguration>.Failure(
                BuilderResultCodes.ByName("FieldNullabilityRequired"),
                _logger,
                ResultDetails.Create().With("FieldName", _name));
        }

        var config = new DataSetFieldConfiguration
        {
            Name = _name,
            Description = _description,
            TypeName = _typeName,
            IsKey = _isKey,
            IsRequired = _isRequired,
            IsNullable = isNullable,
            IsIndexed = _isIndexed,
            MaxLength = _maxLength,
            DefaultValue = _defaultValue
        };

        return GenericResult<DataSetFieldConfiguration>.Success(config);
    }

    /// <summary>
    /// Resets the builder to its initial state, clearing all configured values.
    /// </summary>
    /// <returns>This builder instance for method chaining.</returns>
    public DataSetFieldConfigurationBuilder Reset()
    {
        _name = null;
        _description = null;
        _typeName = null;
        _isKey = false;
        _isRequired = false;
        _isNullable = null;
        _isIndexed = false;
        _maxLength = null;
        _defaultValue = null;
        _problems.Clear();
        return this;
    }
}
