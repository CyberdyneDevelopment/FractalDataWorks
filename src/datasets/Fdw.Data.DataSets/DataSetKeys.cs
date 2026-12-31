using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Data.DataSets.Results;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Data.DataSets;

/// <summary>A data set's key: the fields marked as key and the stored keys.</summary>
public static class DataSetKeys
{
    /// <summary>The fields marked as key, in name order.</summary>
    /// <param name="dataSet">The data set.</param>
    /// <returns>The marked fields' names.</returns>
    public static IReadOnlyList<string> Marked(IDataSetImplementationConfiguration dataSet) =>
        [.. Live(dataSet).Where(field => field.IsKey).Select(field => field.Name).OrderBy(name => name, StringComparer.Ordinal)];

    /// <summary>Puts the stored keys in field order.</summary>
    /// <param name="dataSet">The data set.</param>
    public static void OrderByFields(IDataSetImplementationConfiguration dataSet)
    {
        var fields = Live(dataSet).OrderBy(field => field.Ordinal).Select(field => field.Name).ToList();
        dataSet.KeyFields = [.. (dataSet.KeyFields ?? []).OrderBy(key => fields.IndexOf(key.KeyName))];
        for (var ordinal = 0; ordinal < dataSet.KeyFields.Count; ordinal++)
        {
            dataSet.KeyFields[ordinal].Ordinal = ordinal;
        }
    }

    /// <summary>Refuses stored keys that are not one for each field marked as key. A kind that stores no keys is accepted.</summary>
    /// <param name="dataSet">The data set.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>Success, or the refusal.</returns>
    [ReturnsResultCodeRange(20001, 20003)]
    public static Result Validate(IDataSetImplementationConfiguration dataSet, ILogger logger)
    {
        if (dataSet is GraphDataSetConfiguration or VariationDataSetConfiguration)
            return Result.Succeeded();

        var marked = Marked(dataSet);
        var keyed = new HashSet<string>(StringComparer.Ordinal);
        // A request can state the list as null, which is no keys.
        foreach (var key in dataSet.KeyFields ?? [])
        {
            if (!marked.Contains(key.KeyName, StringComparer.Ordinal))
                return Failure.From(DataSetKeyResultCodes.KeyForUnmarkedField, logger, ResultDetails.Create("name", dataSet.Name, "field", key.KeyName));

            if (!keyed.Add(key.KeyName))
                return Failure.From(DataSetKeyResultCodes.KeyStatedTwice, logger, ResultDetails.Create("name", dataSet.Name, "field", key.KeyName));
        }

        return marked.FirstOrDefault(field => !keyed.Contains(field)) is { } unkeyed
            ? Failure.From(DataSetKeyResultCodes.MarkedFieldWithoutKey, logger, ResultDetails.Create("name", dataSet.Name, "field", unkeyed))
            : Result.Succeeded();
    }

    private static IEnumerable<DataSetFieldConfiguration> Live(IDataSetImplementationConfiguration dataSet) =>
        dataSet.Fields.Where(field => field.IsCurrent && !field.IsDeleted);
}
