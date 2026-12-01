using System;
using System.Collections.Generic;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Data.Builders.Tests.Steps;

/// <summary>
/// What one scenario holds between its steps: the data set builder and the field builder being set up, the last result of a build, the
/// codes of the catalog and the message that was formatted. Reqnroll hands the same instance to every step class of a scenario.
/// </summary>
internal sealed class BuilderScenario
{
    public DataSetConfigurationBuilder DataSet { get; set; } = new();

    public DataSetFieldConfigurationBuilder Field { get; set; } = new();

    public IGenericResult<SimpleDataSetConfiguration>? DataSetResult { get; private set; }

    public IGenericResult<DataSetFieldConfiguration>? FieldResult { get; private set; }

    /// <summary>The result of the last build, whichever builder made it; the shared refusal steps read this one.</summary>
    public IGenericResult? Last { get; private set; }

    /// <summary>The fields built from a table, by the field's name.</summary>
    public Dictionary<string, IGenericResult<DataSetFieldConfiguration>> BuiltFields { get; } = new(StringComparer.Ordinal);


    public IReadOnlyList<IResultCode> Codes { get; set; } = [];

    public string Message { get; set; } = string.Empty;

    public void Record(IGenericResult<SimpleDataSetConfiguration> result)
    {
        DataSetResult = result;
        Last = result;
    }

    public void Record(IGenericResult<DataSetFieldConfiguration> result)
    {
        FieldResult = result;
        Last = result;
    }
}
