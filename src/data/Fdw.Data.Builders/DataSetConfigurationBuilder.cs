using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Data.Abstractions;
using Fdw.Data.DataContainers.Abstractions;
using Fdw.Data.DataSets;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.ServiceTypes;
using Fdw.Data.Builders.Results;

namespace Fdw.Data.Builders;

/// <summary>
/// Provides a fluent builder API for constructing <see cref="SimpleDataSetConfiguration"/> instances.
/// </summary>
/// <remarks>
/// <para>
/// It builds a Simple data set: fields, key fields, sources and caching. It has no way to state joins, aggregates or a
/// federation strategy, which is what a Compound, Simple-with-aggregates or Federated data set adds, so a data set that
/// needs them is built from its own configuration class (FDW-1031).
/// </para>
/// <para>
/// This builder implements a fluent interface for creating dataset configurations with validation.
/// It ensures all required properties are set and validates the configuration before building.
/// </para>
/// <para>
/// Source configurations are created as separate <see cref="DataSetSourceConfiguration"/> entities
/// and can be accessed via <see cref="SourceConfigurations"/> after building. The caller is
/// responsible for persisting these source configurations separately from the DataSet.
/// </para>
/// </remarks>
public sealed class DataSetConfigurationBuilder
{
    private Guid _dataSetId = Guid.NewGuid();
    private string? _dataSetName;
    private string? _description;
    // The version WithVersion states; left unstated, Build takes the Simple kind's declared version (FDW-3956).
    private string? _version;
    private Guid? _categoryId;
    private string? _recordTypeName;
    private readonly List<DataSetFieldConfiguration> _fields = new();
    private readonly List<string> _keyFields = new();
    // The key type each key was given; a key with none refuses the build (FDW-8042).
    private readonly Dictionary<string, string> _keyTypes = new(StringComparer.Ordinal);
    private readonly List<DataSetSourceConfiguration> _sources = new();
    private CachingConfiguration? _caching;
    // What a call was given that it cannot use; Build refuses with the first (FDW-7937).
    private readonly List<BuilderProblem> _problems = new();
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="DataSetConfigurationBuilder"/> class.
    /// </summary>
    /// <param name="logger">The logger the refusals of <see cref="Build"/> are written to, and handed to the field builders it makes.</param>
    public DataSetConfigurationBuilder(ILogger? logger = null)
    {
        _logger = logger ?? NullLogger.Instance;
    }

    /// <summary>
    /// Gets the source configurations created by this builder.
    /// </summary>
    /// <remarks>
    /// These are populated after <see cref="Build"/> is called. The caller is responsible
    /// for persisting these configurations separately from the SimpleDataSetConfiguration.
    /// </remarks>
    public IReadOnlyList<DataSetSourceConfiguration> SourceConfigurations => _sources;

    /// <summary>
    /// Sets the DataSet ID. If not called, a new GUID is generated.
    /// </summary>
    /// <param name="id">The unique identifier for the dataset.</param>
    /// <returns>This builder instance for method chaining.</returns>
    public DataSetConfigurationBuilder WithId(Guid id)
    {
        _dataSetId = id;
        return this;
    }

    /// <summary>
    /// Sets the dataset name.
    /// </summary>
    /// <param name="name">The unique name identifier for the dataset.</param>
    /// <returns>This builder instance for method chaining.</returns>
    public DataSetConfigurationBuilder WithName(string name)
    {
        _dataSetName = name;
        return this;
    }

    /// <summary>
    /// Sets the dataset description.
    /// </summary>
    /// <param name="description">A detailed description of the dataset purpose and content.</param>
    /// <returns>This builder instance for method chaining.</returns>
    public DataSetConfigurationBuilder WithDescription(string description)
    {
        _description = description;
        return this;
    }

    /// <summary>
    /// Sets the schema version.
    /// </summary>
    /// <param name="version">The schema version string. Left unstated, the Simple kind's declared version applies.</param>
    /// <returns>This builder instance for method chaining.</returns>
    public DataSetConfigurationBuilder WithVersion(string version)
    {
        _version = version;
        return this;
    }

    /// <summary>
    /// Sets the category the data set sits under.
    /// </summary>
    /// <param name="categoryId">The identity of a node of the DataSet category tree; null for none.</param>
    /// <returns>This builder instance for method chaining.</returns>
    public DataSetConfigurationBuilder WithCategoryId(Guid? categoryId)
    {
        _categoryId = categoryId;
        return this;
    }

    /// <summary>
    /// Sets the record type using a generic type parameter.
    /// </summary>
    /// <typeparam name="TRecord">The .NET type of records in this dataset.</typeparam>
    /// <returns>This builder instance for method chaining.</returns>
    public DataSetConfigurationBuilder WithRecordType<TRecord>()
    {
        _recordTypeName = typeof(TRecord).AssemblyQualifiedName ?? throw new InvalidOperationException($"{typeof(TRecord)} has no assembly-qualified name, so it cannot be named as a record type.");
        return this;
    }

    /// <summary>
    /// Sets the record type using a Type instance.
    /// </summary>
    /// <param name="recordType">The .NET type of records in this dataset.</param>
    /// <returns>This builder instance for method chaining.</returns>
    public DataSetConfigurationBuilder WithRecordType(Type recordType)
    {
        _recordTypeName = recordType.AssemblyQualifiedName ?? throw new ArgumentException($"{recordType} has no assembly-qualified name, so it cannot be named as a record type.", nameof(recordType));
        return this;
    }

    /// <summary>
    /// Sets the record type using a type name string.
    /// </summary>
    /// <param name="typeName">The fully qualified .NET type name.</param>
    /// <returns>This builder instance for method chaining.</returns>
    public DataSetConfigurationBuilder WithRecordTypeName(string typeName)
    {
        _recordTypeName = typeName;
        return this;
    }

    /// <summary>
    /// Adds a field to the dataset schema.
    /// </summary>
    /// <param name="field">The field configuration to add.</param>
    /// <returns>This builder instance for method chaining.</returns>
    public DataSetConfigurationBuilder AddField(DataSetFieldConfiguration field)
    {
        if (field is null)
        {
            Refuse("DatasetFieldAbsent", "AddField");
            return this;
        }

        _fields.Add(field);
        if (field.IsKey && !_keyFields.Contains(field.Name, StringComparer.Ordinal))
        {
            _keyFields.Add(field.Name);
        }

        return this;
    }

    /// <summary>
    /// Adds a field using a builder function.
    /// </summary>
    /// <param name="builderFunc">A function that configures a <see cref="DataSetFieldConfigurationBuilder"/> and returns the result.</param>
    /// <returns>This builder instance for method chaining.</returns>
    public DataSetConfigurationBuilder AddField(Func<DataSetFieldConfigurationBuilder, Result<DataSetFieldConfiguration>> builderFunc)
    {
        if (builderFunc is null)
        {
            Refuse("DatasetFieldAbsent", "AddField");
            return this;
        }

        var result = builderFunc(new DataSetFieldConfigurationBuilder(_logger));
        if (result.HasSucceeded(out var resultValue) && resultValue is { } built)
        {
            return AddField(built);
        }

        // A field that failed or was cancelled is kept whole and Build answers it as it is (FDW-6067); it is never refused as a field that is absent.
        if (result.IsFailure || result.IsCancelled)
        {
            _problems.Add(BuilderProblem.Passed(result.WithoutValue()));
            return this;
        }

        // A success with no field is a field nobody gave.
        _problems.Add(BuilderProblem.InCall(BuilderResultCodes.ByName("DatasetFieldAbsent"), "AddField"));
        return this;
    }

    /// <summary>
    /// Adds a simple field with name and type.
    /// </summary>
    /// <param name="name">The field name.</param>
    /// <param name="typeName">The field's data type: the name of a <c>DataTypes</c> option, such as <c>Int32</c>.</param>
    /// <param name="isKey">Whether this field is part of the primary key.</param>
    /// <param name="isRequired">Whether this field is required. A required or key field may not hold no value; any other may.</param>
    /// <returns>This builder instance for method chaining.</returns>
    public DataSetConfigurationBuilder AddField(string name, string typeName, bool isKey, bool isRequired)
    {
        var field = new DataSetFieldConfiguration
        {
            Name = name,
            TypeName = typeName,
            IsKey = isKey,
            IsRequired = isRequired || isKey,
            IsNullable = !(isRequired || isKey)
        };
        return AddField(field);
    }

    /// <summary>
    /// Adds multiple fields to the dataset schema.
    /// </summary>
    /// <param name="fields">The field configurations to add.</param>
    /// <returns>This builder instance for method chaining.</returns>
    public DataSetConfigurationBuilder AddFields(IEnumerable<DataSetFieldConfiguration> fields)
    {
        if (fields is null)
        {
            Refuse("DatasetFieldAbsent", "AddFields");
            return this;
        }

        foreach (var field in fields)
        {
            if (field is null)
            {
                Refuse("DatasetFieldAbsent", "AddFields");
            }
            else
            {
                AddField(field);
            }
        }

        return this;
    }

    /// <summary>
    /// Adds a calculated field that computes its value from other fields.
    /// </summary>
    /// <param name="name">The calculated field name.</param>
    /// <param name="type">The .NET type of the calculated value; the field takes the one <c>DataTypes</c> option that reads it.</param>
    /// <param name="calculator">Function that computes the value from a data row.</param>
    /// <param name="isNullable">Whether the calculated value may be no value.</param>
    /// <param name="description">Optional description of the calculation.</param>
    /// <returns>This builder instance for method chaining.</returns>
    /// <remarks>
    /// When no <c>DataTypes</c> option, or more than one, reads <paramref name="type"/> the field is not added and <c>Build</c> refuses with
    /// <c>FieldTypeReadByNoDataType</c> or <c>FieldTypeReadByManyDataTypes</c>.
    /// </remarks>
    public DataSetConfigurationBuilder WithCalculatedField(
        string name,
        Type type,
        Func<IDataRow, object> calculator,
        bool isNullable,
        string? description = null)
    {
        var typeName = TypeNameReadBy(type, "WithCalculatedField");
        if (typeName is null)
        {
            return this;
        }

        var field = new DataSetFieldConfiguration
        {
            Name = name,
            TypeName = typeName,
            Description = description,
            IsKey = false,
            IsRequired = false,
            IsNullable = isNullable,
            Calculator = calculator
        };

        return AddField(field);
    }

    /// <summary>
    /// Adds a calculated field using generic type parameter.
    /// </summary>
    /// <typeparam name="T">The type of the calculated value.</typeparam>
    /// <param name="name">The calculated field name.</param>
    /// <param name="calculator">Function that computes the value from a data row.</param>
    /// <param name="isNullable">Whether the calculated value may be no value.</param>
    /// <param name="description">Optional description of the calculation.</param>
    /// <returns>This builder instance for method chaining.</returns>
    public DataSetConfigurationBuilder WithCalculatedField<T>(
        string name,
        Func<IDataRow, T> calculator,
        bool isNullable,
        string? description = null)
    {
        return WithCalculatedField(
            name,
            typeof(T),
            row => calculator(row)!,
            isNullable,
            description);
    }

    /// <summary>
    /// Adds a field name to the primary key with its key type. A field already a key takes the type given here.
    /// </summary>
    /// <param name="fieldName">The name of the field that is part of the primary key.</param>
    /// <param name="keyType">
    /// The name of a <c>KeyTypes</c> option a data set key may have; <see cref="Build"/> refuses any other, and a key given none.
    /// </param>
    /// <returns>This builder instance for method chaining.</returns>
    public DataSetConfigurationBuilder AddKeyField(string fieldName, string keyType)
    {
        if (string.IsNullOrWhiteSpace(fieldName))
        {
            Refuse("DatasetKeyFieldAbsent", "AddKeyField");
        }
        else
        {
            if (!_keyFields.Contains(fieldName, StringComparer.Ordinal))
                _keyFields.Add(fieldName);
            _keyTypes[fieldName] = keyType;
        }

        return this;
    }

    /// <summary>
    /// Adds multiple field names to the primary key, all of one key type.
    /// </summary>
    /// <param name="fieldNames">The names of fields that are part of the primary key.</param>
    /// <param name="keyType">The name of a <c>KeyTypes</c> option a data set key may have.</param>
    /// <returns>This builder instance for method chaining.</returns>
    public DataSetConfigurationBuilder AddKeyFields(IEnumerable<string> fieldNames, string keyType)
    {
        if (fieldNames is null)
        {
            Refuse("DatasetKeyFieldAbsent", "AddKeyFields");
            return this;
        }

        foreach (var fieldName in fieldNames)
        {
            if (string.IsNullOrWhiteSpace(fieldName))
            {
                Refuse("DatasetKeyFieldAbsent", "AddKeyFields");
            }
            else
            {
                AddKeyField(fieldName, keyType);
            }
        }

        return this;
    }

    /// <summary>
    /// Adds a source configuration for this DataSet.
    /// </summary>
    /// <param name="source">The source configuration to add.</param>
    /// <returns>This builder instance for method chaining.</returns>
    /// <remarks>
    /// The source hangs from the DataSet by RowId; saving the DataSet names it as the source's owner,
    /// so nothing is set on the source here.
    /// </remarks>
    public DataSetConfigurationBuilder AddSource(DataSetSourceConfiguration source)
    {
        if (source is null)
        {
            Refuse("DatasetSourceAbsent", "AddSource");
            return this;
        }

        // Remove existing source with same name if present
        _sources.RemoveAll(s => string.Equals(s.SourceName, source.SourceName, StringComparison.OrdinalIgnoreCase));
        _sources.Add(source);
        return this;
    }

    /// <summary>
    /// Adds a simple source configuration.
    /// </summary>
    /// <param name="sourceName">The source name/identifier (e.g., "Primary", "Fallback").</param>
    /// <param name="connectionType">The connection type (e.g., "MsSql", "Http", "File").</param>
    /// <param name="priority">The priority (lower = higher priority).</param>
    /// <param name="supportsPredicatePushdown">Whether the source takes filters pushed down to it.</param>
    /// <returns>This builder instance for method chaining.</returns>
    public DataSetConfigurationBuilder AddSource(string sourceName, string connectionType, int priority, bool supportsPredicatePushdown)
    {
        if (string.IsNullOrWhiteSpace(sourceName))
        {
            Refuse("DatasetSourceNameRequired", "AddSource");
            return this;
        }

        var source = new DataSetSourceConfiguration
        {
            Id = Guid.NewGuid(),
            SourceName = sourceName,
            ConnectionType = connectionType,
            Priority = priority,
            SupportsPredicatePushdown = supportsPredicatePushdown
        };
        return AddSource(source);
    }

    /// <summary>
    /// Adds multiple source configurations.
    /// </summary>
    /// <param name="sources">The source configurations to add.</param>
    /// <returns>This builder instance for method chaining.</returns>
    public DataSetConfigurationBuilder AddSources(IEnumerable<DataSetSourceConfiguration> sources)
    {
        if (sources is null)
        {
            Refuse("DatasetSourceAbsent", "AddSources");
            return this;
        }

        foreach (var source in sources)
        {
            if (source is null)
            {
                Refuse("DatasetSourceAbsent", "AddSources");
            }
            else
            {
                AddSource(source);
            }
        }

        return this;
    }

    /// <summary>
    /// Sets the caching configuration.
    /// </summary>
    /// <param name="caching">The caching configuration settings.</param>
    /// <returns>This builder instance for method chaining.</returns>
    public DataSetConfigurationBuilder WithCaching(CachingConfiguration? caching)
    {
        _caching = caching;
        return this;
    }

    /// <summary>
    /// Builds a <see cref="SimpleDataSetConfiguration"/> instance from the configured values.
    /// </summary>
    /// <returns>
    /// A result containing the constructed <see cref="SimpleDataSetConfiguration"/> if validation succeeds,
    /// or a failure result with error details if validation fails.
    /// </returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Result<SimpleDataSetConfiguration> Build()
    {
        var validationResult = ValidateBuildInputs(out var dataSetName, out var recordTypeName);
        if (!validationResult.IsSuccess)
        {
            return validationResult.PassUp<SimpleDataSetConfiguration>();
        }

        if (KeyTypeRefusal(dataSetName) is { IsSuccess: false } untyped)
        {
            return untyped.PassUp<SimpleDataSetConfiguration>();
        }

        var config = new SimpleDataSetConfiguration
        {
            Id = _dataSetId,
            Implementation = SimpleDataSetConfiguration.ImplementationName,
            Name = dataSetName,
            Description = _description ?? string.Empty,
            Version = VersionToBuild()!,
            CategoryId = _categoryId,
            RecordTypeName = recordTypeName,
            Fields = new List<DataSetFieldConfiguration>(_fields),
            KeyFields = _keyFields
                .Select((name, i) => new DataSetKeyFieldConfiguration
                {
                    KeyName = name,
                    KeyType = KeyTypes.ByName(_keyTypes[name]).Name,
                    Ordinal = i
                })
                .ToList(),
            Sources = new List<DataSetSourceConfiguration>(_sources),
            Caching = _caching
        };

        DataSetKeys.OrderByFields(config);
        if (DataSetKeys.Validate(config, _logger) is { IsSuccess: false } mismatched)
        {
            return mismatched.PassUp<SimpleDataSetConfiguration>();
        }

        return Result<SimpleDataSetConfiguration>.Succeeded(config);
    }

    // The refusal of the first key that was given no key type, or one a data set key may not have (FDW-8042); a success when every key has one.
    [ReturnsResultCodes(21036)]
    private Result KeyTypeRefusal(string dataSetName)
    {
        foreach (var key in _keyFields)
        {
            var stated = _keyTypes.GetValueOrDefault(key);
            if (string.IsNullOrWhiteSpace(stated) || KeyTypes.ByName(stated) is not { AllowsDataSetKey: true })
            {
                return Failure.From(BuilderResultCodes.ByName("DatasetKeyTypeNotAllowed"), _logger,
                    ResultDetails.Create()
                        .With("DatasetName", dataSetName)
                        .With("KeyField", key)
                        .With("KeyType", stated ?? string.Empty)
                        .With("Allowed", AllowedDataSetKeyTypes.Listed()));
            }
        }

        return Result.Succeeded();
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Result ValidateBuildInputs(out string dataSetName, out string recordTypeName)
    {
        dataSetName = _dataSetName ?? string.Empty;
        recordTypeName = _recordTypeName ?? string.Empty;

        if (_problems.Count > 0)
        {
            return _problems[0].Answer(_logger);
        }

        if (string.IsNullOrWhiteSpace(_dataSetName))
        {
            return Failure.From(BuilderResultCodes.ByName("DatasetNameRequired"), _logger);
        }

        if (string.IsNullOrWhiteSpace(_recordTypeName))
        {
            return Failure.From(BuilderResultCodes.ByName("RecordTypeNameRequired"), _logger);
        }

        if (VersionToBuild() is null)
        {
            return Failure.From(BuilderResultCodes.ByName("DatasetVersionRequired"), _logger,
                ResultDetails.Create().With("DatasetName", _dataSetName));
        }

        if (_fields.Count == 0)
        {
            return Failure.From(BuilderResultCodes.ByName("DatasetMissingFields"), _logger,
                ResultDetails.Create().With("DatasetName", _dataSetName));
        }

        if (_keyFields.Count == 0)
        {
            return Failure.From(BuilderResultCodes.ByName("DatasetMissingKeyFields"), _logger,
                ResultDetails.Create().With("DatasetName", _dataSetName));
        }

        var fieldNames = new HashSet<string>(_fields.Select(f => f.Name), StringComparer.OrdinalIgnoreCase);
        var duplicateFields = _fields.GroupBy(f => f.Name, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1)
            .Select(g => g.Key)
            .ToList();

        if (duplicateFields.Count > 0)
        {
            return Failure.From(BuilderResultCodes.ByName("DatasetDuplicateFields"), _logger,
                ResultDetails.Create()
                    .With("DatasetName", _dataSetName)
                    .With("DuplicateFields", string.Join(", ", duplicateFields)));
        }

        var invalidKeyFields = _keyFields.Where(kf => !fieldNames.Contains(kf)).ToList();
        if (invalidKeyFields.Count > 0)
        {
            return Failure.From(BuilderResultCodes.ByName("DatasetInvalidKeyFields"), _logger,
                ResultDetails.Create()
                    .With("DatasetName", _dataSetName)
                    .With("InvalidKeyFields", string.Join(", ", invalidKeyFields)));
        }

        return Result.Succeeded();
    }

    /// <summary>
    /// Resets the builder to its initial state, clearing all configured values.
    /// </summary>
    /// <returns>This builder instance for method chaining.</returns>
    public DataSetConfigurationBuilder Reset()
    {
        _dataSetId = Guid.NewGuid();
        _dataSetName = null;
        _description = null;
        _version = null;
        _categoryId = null;
        _recordTypeName = null;
        _fields.Clear();
        _keyFields.Clear();
        _keyTypes.Clear();
        _sources.Clear();
        _caching = null;
        _problems.Clear();
        return this;
    }

    // Records that a call was given an input it cannot use; Build refuses with the first one recorded.
    private void Refuse(string codeName, string call) =>
        _problems.Add(BuilderProblem.InCall(BuilderResultCodes.ByName(codeName), call));

    // The one data type the collection says reads a .NET type, else null after recording why Build must refuse.
    private string? TypeNameReadBy(Type type, string call)
    {
        var reading = DataTypes.ByClrType(type);
        if (reading.Count == 1)
        {
            return reading[0].Name;
        }

        _problems.Add(reading.Count == 0
            ? new BuilderProblem(BuilderResultCodes.ByName("FieldTypeReadByNoDataType"), ResultDetails.Create("Type", type.ToString()).With("Call", call))
            : new BuilderProblem(
                BuilderResultCodes.ByName("FieldTypeReadByManyDataTypes"),
                ResultDetails.Create("Type", type.ToString())
                    .With("DataTypes", string.Join(", ", reading.Select(option => option.Name).OrderBy(name => name, StringComparer.Ordinal)))
                    .With("Call", call)));
        return null;
    }

    // The stated version, else the one the Simple kind declares (or a host's override of it); null when neither is there.
    private string? VersionToBuild() =>
        !string.IsNullOrWhiteSpace(_version)
            ? _version
            : ServiceTypeDefaults.TryResolve(DataSetTypes.ByName(SimpleDataSetConfiguration.ImplementationName), DataSetDeclaredDefaults.Version, out var declared)
              && declared is string { Length: > 0 } text
                ? text
                : null;
}
