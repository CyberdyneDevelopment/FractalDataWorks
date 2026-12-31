using System;
using System.Collections.Generic;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Data.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using DataSetFieldConfiguration = Fdw.Data.DataSets.Abstractions.DataSetFieldConfiguration;

namespace Fdw.Services.Data.Runtime;

/// <summary>
/// Runtime implementation of <see cref="IDataField"/> built from a <see cref="DataSetFieldConfiguration"/> record.
/// </summary>
public sealed class DataSetRuntimeField : IDataField
{
    /// <summary>
    /// Initializes a new instance of <see cref="DataSetRuntimeField"/> from a field configuration record.
    /// </summary>
    /// <param name="config">The field configuration record.</param>
    public DataSetRuntimeField(DataSetFieldConfiguration config)
    {
        Name = config.Name;
        Description = config.Description;
        ExplicitType = null;
        Binding = null;
        Ordinal = config.Ordinal;
        IsNullable = !config.IsRequired;
    }

    /// <inheritdoc />
    public string Name { get; }

    /// <inheritdoc />
    public string? Description { get; }

    /// <inheritdoc />
    public IDataType? ExplicitType { get; }

    /// <inheritdoc />
    public IFieldBinding? Binding { get; }

    /// <inheritdoc />
    public int Ordinal { get; }

    /// <inheritdoc />
    public bool IsNullable { get; }

    /// <inheritdoc />
    public IReadOnlyList<IDataNode> Nodes => [];

    /// <inheritdoc />
    [ReturnsResultCodes(31574)]
    public Result<IDataNode> Node(string name) =>
        Failure.From(DataStoreLoaderLog<DataSetRuntimeField>.LeafFieldHasNoChild(NullLogger<DataSetRuntimeField>.Instance, Name, name));
}
