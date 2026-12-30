using System.Diagnostics.CodeAnalysis;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Data.DataSets.Results;

/// <summary>
/// Base class for data set key result codes.
/// </summary>
[ExcludeFromCodeCoverage]
public abstract class DataSetKeyResultCodeBase : ResultCodeBase
{
    /// <summary>
    /// Initializes a new instance for the Empty sentinel.
    /// </summary>
    protected DataSetKeyResultCodeBase()
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="DataSetKeyResultCodeBase"/> class.
    /// </summary>
    protected DataSetKeyResultCodeBase(
        int id,
        string name,
        string code,
        int eventId,
        IResultSeverity severity,
        string messageTemplate,
        bool isRetryable = false)
        : base(id, name, code, eventId, severity, "DataSets", messageTemplate, isRetryable)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="DataSetKeyResultCodeBase"/> class from a categorized number.
    /// </summary>
    protected DataSetKeyResultCodeBase(
        int number,
        string name,
        IResultSeverity severity,
        string messageTemplate,
        bool isRetryable = false)
        : base(number, name, severity, messageTemplate, "DATASETKEY", isRetryable)
    {
    }
}
