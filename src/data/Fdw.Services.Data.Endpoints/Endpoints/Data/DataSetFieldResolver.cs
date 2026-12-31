using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Data;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Endpoints;

/// <summary>Resolves a data set and one or all of its fields by name, for the stand-in and samples endpoints.</summary>
internal static class DataSetFieldResolver
{
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    [ReturnsCodesOfArgument(nameof(access))]
    public static async Task<Result<(IDataSetImplementationConfiguration DataSet, DataSetFieldConfiguration Field)?>> Resolve(
        IDataSetConfigurationProvider dataSets, string dataSetName, string fieldName, Func<IDataSetImplementationConfiguration, string, ILogger, Result> access, ILogger logger, CancellationToken ct)
    {
        var dataSet = await dataSets.Get(dataSetName, ct).ConfigureAwait(false);
        if (!dataSet.HasSucceeded(out var dataSetValue)) return dataSet.PassUp<(IDataSetImplementationConfiguration, DataSetFieldConfiguration)?>();
        if (dataSetValue is null) return Result<(IDataSetImplementationConfiguration, DataSetFieldConfiguration)?>.NoValue();

        // Why before the field is looked for: a kind that has no rows of this use for its fields refuses the use by name, however the field is spelled (FDW-5505).
        var allowed = access(dataSetValue, fieldName, logger);
        if (!allowed.IsSuccess) return allowed.PassUp<(IDataSetImplementationConfiguration, DataSetFieldConfiguration)?>();

        var field = dataSetValue.Fields.FirstOrDefault(f => string.Equals(f.Name, fieldName, StringComparison.OrdinalIgnoreCase));
        return field is null ? Result<(IDataSetImplementationConfiguration, DataSetFieldConfiguration)?>.NoValue() : Result<(IDataSetImplementationConfiguration, DataSetFieldConfiguration)?>.Succeeded((dataSetValue, field));
    }

    /// <summary>Resolves a data set and returns all of its fields in ordinal order, or null when the data set does not exist.</summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    [ReturnsCodesOfArgument(nameof(access))]
    public static async Task<Result<IReadOnlyList<DataSetFieldConfiguration>?>> ResolveAll(
        IDataSetConfigurationProvider dataSets, string dataSetName, Func<IDataSetImplementationConfiguration, ILogger, Result> access, ILogger logger, CancellationToken ct)
    {
        var dataSet = await dataSets.Get(dataSetName, ct).ConfigureAwait(false);
        if (!dataSet.HasSucceeded(out var dataSetValue)) return dataSet.PassUp<IReadOnlyList<DataSetFieldConfiguration>?>();
        if (dataSetValue is null) return Result<IReadOnlyList<DataSetFieldConfiguration>?>.NoValue();

        var allowed = access(dataSetValue, logger);
        if (!allowed.IsSuccess) return allowed.PassUp<IReadOnlyList<DataSetFieldConfiguration>?>();

        return Result<IReadOnlyList<DataSetFieldConfiguration>?>.Succeeded(dataSetValue.Fields.OrderBy(f => f.Ordinal).ToList());
    }
}
