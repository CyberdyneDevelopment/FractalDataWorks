using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections;
using Fdw.Commands.Data.Abstractions;
using Fdw.Configuration;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Data.DataSets.Abstractions;

/// <summary>
/// Represents a dataset definition with schema information and query capabilities.
/// Datasets define the structure and metadata for collections of typed data records.
/// </summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IDataSetType : ITypeOption<int, DataSetTypeBase>
{
    /// <summary>
    /// Gets the detailed description of this dataset.
    /// </summary>
    /// <value>A comprehensive description explaining the purpose and content of this dataset.</value>
    string Description { get; }

    /// <summary>
    /// Gets the .NET type of the record/entity that this dataset represents.
    /// </summary>
    /// <value>The System.Type of the data record or entity class.</value>
    Type RecordType { get; }

    /// <summary>
    /// Gets the collection of fields that define the schema of this dataset.
    /// </summary>
    /// <value>A collection of field metadata describing the structure of records in this dataset.</value>
    IReadOnlyCollection<IDataField> Fields { get; }

    /// <summary>
    /// Gets the names of fields that form the primary key for this dataset.
    /// </summary>
    /// <value>A collection of field names that uniquely identify records in this dataset.</value>
    IReadOnlyCollection<string> KeyFields { get; }

    /// <summary>
    /// Gets the configuration section name where this dataset's settings are stored.
    /// </summary>
    /// <value>The configuration section path for dataset-specific settings.</value>
    string ConfigurationSection { get; }

    /// <summary>
    /// Gets whether this kind applies a query's ordering and paging in the store, so that a page asked
    /// for is the page returned.
    /// </summary>
    bool PagesInStore { get; }

    /// <summary>
    /// Gets whether this kind runs a query's grouping and aggregates in the store it reads, so a grouped
    /// query comes back grouped. A kind that builds its rows from several reads has no one query to group.
    /// </summary>
    bool AggregatesInStore { get; }

    /// <summary>
    /// Gets whether a data set of this kind can be converted to a Graph data set (<c>PATCH /datasets/{name}/convert</c>, FDW-6972, FDW-6973).
    /// </summary>
    bool ConvertsToGraph { get; }

    /// <summary>
    /// Executes a data command against an instance of this dataset type.
    /// </summary>
    /// <typeparam name="T">The expected result type.</typeparam>
    /// <param name="context">The execution context carrying the resolved dataset configuration and the
    /// providers the strategy needs to pull and join sources. The strategy reads the instance's
    /// structure (sources, joins, fields) from <see cref="IDataSetExecutionContext.Configuration"/>.</param>
    /// <param name="command">The data command to execute.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A result containing the typed execution outcome.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result<T>> Execute<T>(IDataSetExecutionContext context, IDataCommand command, CancellationToken ct = default);

    /// <summary>States what a run reads through a data set of this kind (FDW-8269): the data sets, data stores and containers its read uses.</summary>
    /// <param name="dataSet">The data set, as the data set provider reads it whole.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>The reach, or the kind's failure when the record is not one of its own.</returns>
    Result<DataSetReach> Reads(IGenericConfiguration dataSet, ILogger logger);

    /// <summary>States what a run writes through a data set of this kind (FDW-8269): what a load of it writes.</summary>
    /// <param name="dataSet">The data set, as the data set provider reads it whole.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>The reach, or the kind's failure when the record is not one of its own.</returns>
    Result<DataSetReach> Writes(IGenericConfiguration dataSet, ILogger logger);
}

