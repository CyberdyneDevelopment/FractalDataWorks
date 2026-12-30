using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Data.DataSets;

/// <summary>
/// TypeOption that represents a source binding to another DataSet within the same compound/federated composition.
/// This is a stub implementation — full execution requires the upstream DataSet execution engine which resolves
/// rows by executing the source DataSet and applying join predicates configured on the parent DataSetSource.
/// </summary>
[TypeOption(typeof(DataSetSourceMapperTypes), "DataSet")]
public sealed class DataSetSourceMapper : DataSetSourceMapperTypeBase
{
    private static readonly ILogger<DataSetSourceMapper> Logger = NullLogger<DataSetSourceMapper>.Instance;

    /// <summary>
    /// Initializes a new instance of the <see cref="DataSetSourceMapper"/> class.
    /// </summary>
    public DataSetSourceMapper()
        : base(
            name: "DataSet",
            displayName: "DataSet",
            description: "Resolves rows from another DataSet within the same compound/federated composition.",
            category: "Mapper")
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodes(91004)]
    public override Task<Result<IReadOnlyList<Dictionary<string, object?>>>> MapRecords(
        DataSetSourceMapperContext context,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult<Result<IReadOnlyList<Dictionary<string, object?>>>>(
            Failure.From(DataSetSourceMapperLog<DataSetSourceMapper>.DataSetMapperNotYetImplemented(Logger, Name)));
    }
}
