using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections;
using Fdw.Collections.Attributes;
using Fdw.Commands.Data.Abstractions;
using Fdw.Configuration;
using Fdw.Results;
using Fdw.Conventions;
using Fdw.ServiceTypes;
using Microsoft.Extensions.Logging;

namespace Fdw.Data.DataSets.Abstractions;

/// <summary>
/// Abstract base class for dataset type definitions following the Fdw.Collections pattern.
/// Provides common functionality and enforces the structure required for source generation.
/// </summary>
public abstract class DataSetTypeBase : TypeOptionBase<DataSetTypeBase>, IDataSetType, IDeclaresDefaults
{
    /// <summary>The category a type option states none of its own sits under.</summary>
    [PlatformDefault]
    private const string DefaultCategory = "Dataset";

    // The values every data set kind shares (FDW-3956), declared on the type so that registration can change them. A kind adds or replaces its own with ServiceTypeDefaults.With; a host changes one with
    // ServiceTypeDefaults.Override; a value the request states wins over both.
    private static readonly IReadOnlyDictionary<string, object> SharedDefaults = new Dictionary<string, object>(StringComparer.Ordinal)
    {
        [DataSetDeclaredDefaults.Version] = "1.0",
        [DataSetDeclaredDefaults.CachingEnabled] = true,
        [DataSetDeclaredDefaults.CachingDurationMinutes] = 60,
        [DataSetDeclaredDefaults.CachingKeyPattern] = "dataset:{datasetName}:{queryHash}",
    };

    private readonly IReadOnlyCollection<IDataField> _fields;
    private readonly System.Collections.ObjectModel.ReadOnlyCollection<string> _keyFields;

    /// <summary>
    /// Initializes a new instance of the <see cref="DataSetTypeBase"/> class.
    /// </summary>
    /// <param name="name">The name of this dataset.</param>
    /// <param name="description">The description of this dataset.</param>
    /// <param name="recordType">The .NET type of records in this dataset.</param>
    /// <param name="fields">The field definitions for this dataset schema.</param>
    /// <param name="category">The optional category for this dataset. Defaults to "Dataset" if not specified.</param>
    /// <exception cref="ArgumentException">Thrown when fields collection is empty or contains duplicate names.</exception>
    protected DataSetTypeBase(
        string name,
        string description,
        Type recordType,
        IReadOnlyCollection<IDataField> fields,
        string? category = null)
        : base(name, $"DataSets:{name}", $"{name} Data Set", description, category ?? DefaultCategory)
    {
        RecordType = recordType;
        _fields = fields ?? [];
        _keyFields = _fields.Where(f => f.IsKey).Select(f => f.Name).ToList().AsReadOnly();
    }

    /// <inheritdoc/>
    public Type RecordType { get; }

    /// <inheritdoc/>
    public IReadOnlyCollection<IDataField> Fields => _fields;

    /// <inheritdoc/>
    public IReadOnlyCollection<string> KeyFields => _keyFields;

    /// <inheritdoc/>
    public virtual string ConfigurationSection => $"DataSets:{Name}";

    /// <inheritdoc/>
    /// <remarks>
    /// Why a virtual member and not a constructor parameter: the generated NotFound sentinel calls the base constructor, and a virtual member
    /// keeps this answer for it (FDW-2931).
    /// </remarks>
    public virtual IReadOnlyDictionary<string, object> DeclaredDefaults => SharedDefaults;

    /// <inheritdoc />
    /// <remarks>
    /// False unless a kind says otherwise: a caller that pages through a kind which ignores paging
    /// gets the same rows on every page and never reaches the end, so the safe answer is "no" until
    /// the kind proves it (FDW-876).
    /// </remarks>
    public virtual bool PagesInStore => false;

    /// <summary>
    /// Gets a value indicating whether a query's grouping and aggregates are run by the store this kind reads.
    /// </summary>
    /// <value>
    /// False unless a kind says otherwise: a kind that builds its own result from several reads has no one
    /// query to put a GROUP BY in, and would return ungrouped rows, so the safe answer is "no" until the kind
    /// proves it (FDW-1023).
    /// </value>
    public virtual bool AggregatesInStore => false;

    /// <inheritdoc />
    /// <remarks>Abstract, with no answer of the base's own: whether a kind has a Graph form is a fact of that kind, which each kind states (FDW-7986).</remarks>
    public abstract bool ConvertsToGraph { get; }

    /// <summary>
    /// Gets a field by name.
    /// </summary>
    /// <param name="fieldName">The name of the field to retrieve.</param>
    /// <returns>The field with the specified name.</returns>
    /// <exception cref="ArgumentException">Thrown when no field with the specified name exists.</exception>
    public IDataField Get(string fieldName)
    {
        var field = _fields.FirstOrDefault(f => string.Equals(f.Name, fieldName, StringComparison.OrdinalIgnoreCase));
        if (field == null)
        {
            throw new ArgumentException($"Field '{fieldName}' not found in dataset '{Name}'.", nameof(fieldName));
        }

        return field;
    }

    /// <summary>
    /// Determines whether this dataset has a field with the specified name.
    /// </summary>
    /// <param name="fieldName">The name of the field to check for.</param>
    /// <returns><c>true</c> if a field with the specified name exists; otherwise, <c>false</c>.</returns>
    public bool HasField(string fieldName)
    {
        if (fieldName == null) return false;
        return _fields.Any(f => string.Equals(f.Name, fieldName, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Gets all fields of the specified type.
    /// </summary>
    /// <param name="fieldType">The .NET type to filter fields by.</param>
    /// <returns>A collection of fields that match the specified type.</returns>
    public IEnumerable<IDataField> Get(Type fieldType)
    {
        return _fields.Where(f => f.FieldType == fieldType);
    }

    /// <summary>
    /// Gets all key fields for this dataset.
    /// </summary>
    /// <returns>A collection of fields that are marked as key fields.</returns>
    public IEnumerable<IDataField> GetKeyFieldDefinitions()
    {
        return _fields.Where(f => f.IsKey);
    }

    /// <summary>
    /// Creates a LINQ query builder for this dataset.
    /// </summary>
    /// <typeparam name="TRecord">The record type to query.</typeparam>
    /// <returns>A query builder that supports LINQ operations.</returns>
    /// <remarks>
    /// This method enables LINQ syntax on datasets:
    /// <code>
    /// var query = myDataSet.CreateQuery&lt;MyRecord&gt;()
    ///     .Where(r => r.Status == "Active")
    ///     .Select(r => new { r.Id, r.Name });
    /// </code>
    /// The returned query builder captures LINQ expressions for translation by connection providers.
    /// </remarks>
    public DataQueryBuilder<TRecord> CreateQuery<TRecord>()
    {
        return new DataQueryBuilder<TRecord>(Name);
    }

    /// <summary>
    /// Creates a LINQ query builder using the dataset's record type.
    /// </summary>
    /// <returns>A query builder that supports LINQ operations.</returns>
    /// <remarks>
    /// Implementations should return <c>new DataQueryBuilder&lt;TRecord&gt;(Name)</c>
    /// where TRecord is the dataset's record type known at compile time.
    /// This avoids reflection by letting each implementation create the typed query builder directly.
    /// </remarks>
    public abstract IDataQuery CreateQuery();

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public abstract Task<Result<T>> Execute<T>(IDataSetExecutionContext context, IDataCommand command, CancellationToken ct = default);

    /// <inheritdoc/>
    /// <remarks>
    /// Abstract, with no answer of the base's own (FDW-8269): what a read of a data set uses is a fact of its kind, and the start of a run judges exactly
    /// that, so a kind that does not state it does not compile. A run is never admitted to a data set whose reads nobody stated.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public abstract Result<DataSetReach> Reads(IGenericConfiguration dataSet, ILogger logger);

    /// <inheritdoc/>
    /// <remarks>Abstract for the same reason as <see cref="Reads"/>: what a load of a data set writes is a fact of its kind (FDW-8269).</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public abstract Result<DataSetReach> Writes(IGenericConfiguration dataSet, ILogger logger);

    /// <summary>
    /// Returns a string representation of this dataset.
    /// </summary>
    /// <returns>A string containing the name and description of this dataset.</returns>
    public override string ToString()
    {
        return $"DataSet: {Name} - {Description} ({_fields.Count} fields)";
    }
}