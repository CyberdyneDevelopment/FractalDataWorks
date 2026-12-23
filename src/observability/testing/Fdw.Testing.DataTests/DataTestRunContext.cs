using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Data.RowSources.Abstractions;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Pipelines.Loads;
using Fdw.Testing.DataTests.Abstractions;
using Fdw.Testing.DataTests.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Testing.DataTests;

/// <summary>
/// What a data test's steps read through: the data gateway and the data set configuration of the caller running the test. A step opens no
/// connection of its own, so the caller's identity and tenant apply to every read. Each scenario runs with a context of its own
/// (<see cref="ForScenario"/>), which holds the parameters and scratch containers that scenario gives.
/// </summary>
public sealed class DataTestRunContext
{
    private readonly Dictionary<string, object?> _parameters = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DataTestScratchRows> _scratch = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Initializes a new instance of the <see cref="DataTestRunContext"/> class.</summary>
    /// <param name="gateway">The data gateway the steps read through; they are given it for reading only.</param>
    /// <param name="dataSets">The data set configuration.</param>
    /// <param name="connections">The connection configuration.</param>
    /// <param name="clock">The clock the run's times are read from.</param>
    /// <param name="logger">The logger of the run.</param>
    public DataTestRunContext(
        IDataGateway gateway,
        IDataSetConfigurationProvider dataSets,
        IConnectionConfigurationProvider connections,
        TimeProvider clock,
        ILogger<DataTestRunContext>? logger = null)
    {
        Logger = logger ?? NullLogger<DataTestRunContext>.Instance;
        Gateway = new ReadOnlyDataGateway(gateway, Logger);
        DataSets = dataSets;
        Connections = connections;
        Clock = clock;
    }

    private DataTestRunContext(DataTestRunContext run)
    {
        Gateway = run.Gateway;
        DataSets = run.DataSets;
        Connections = run.Connections;
        Clock = run.Clock;
        Logger = run.Logger;
    }

    /// <summary>Gets the data gateway the steps read through. It refuses every command that is not a query.</summary>
    public IDataGateway Gateway { get; }

    /// <summary>Gets the data set configuration.</summary>
    public IDataSetConfigurationProvider DataSets { get; }

    /// <summary>Gets the connection configuration.</summary>
    public IConnectionConfigurationProvider Connections { get; }

    /// <summary>Gets the clock the run's times are read from.</summary>
    public TimeProvider Clock { get; }

    /// <summary>Gets the logger of the run.</summary>
    public ILogger Logger { get; }

    /// <summary>Reads a step's filter over a container: its <c>{{name}}</c> references are replaced by the scenario's parameters, and the result is read into a filter expression.</summary>
    /// <param name="owner">What the filter is of, for the refusal.</param>
    /// <param name="text">The filter, in the text grammar of a load step's filter expression.</param>
    /// <returns>The filter; or why it cannot be read, or which parameter the scenario does not give.</returns>
    public IGenericResult<IFilterExpression> Filter(string owner, string text)
    {
        var resolved = PipelineRunParameterReferences.Resolve(owner, text, _parameters, Logger);
        return resolved.IsFailure
            ? resolved.ToNewResult<IFilterExpression>()
            : LoadFilterExpressions.Parse(owner, resolved.Value!, Logger);
    }

    /// <summary>
    /// Reads a step's filter over the rows it reads by name, as <see cref="Filter"/> does, and also takes a field of theirs whose name is not plain, such as
    /// <c>team.abbreviation</c> (FDW-10305).
    /// </summary>
    /// <param name="name">The scratch container or data set.</param>
    /// <param name="text">The filter, in the text grammar of a load step's filter expression.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The filter; or why it cannot be read, which parameter the scenario does not give, or that the data set does not exist.</returns>
    public async Task<IGenericResult<IFilterExpression>> FilterRows(string name, string text, CancellationToken cancellationToken = default)
    {
        var resolved = PipelineRunParameterReferences.Resolve(name, text, _parameters, Logger);
        if (resolved.IsFailure)
            return resolved.ToNewResult<IFilterExpression>();
        if (_scratch.TryGetValue(name, out var scratch))
            return LoadFilterExpressions.Parse(name, resolved.Value!, scratch.Columns, Logger);

        var dataSet = await DataSets.Get(name, cancellationToken).ConfigureAwait(false);
        if (dataSet.IsFailure)
            return dataSet.ToNewResult<IFilterExpression>();

        // By exact case, as a source maps its fields: a name in another case would miss its mapping and reach the store as container.column.
        return dataSet.Value is not { } found
            ? GenericResult<IFilterExpression>.Failure(DataTestRunLog.DataSetNotFound(Logger, name))
            : LoadFilterExpressions.Parse(
                name, resolved.Value!, found.Fields.Select(field => field.Name).ToHashSet(StringComparer.Ordinal), Logger);
    }

    /// <summary>Makes the context one scenario runs with: the same gateway, data sets, clock and logger, and no parameter or scratch container.</summary>
    /// <returns>The scenario's context.</returns>
    internal DataTestRunContext ForScenario() => new(this);

    /// <summary>Keeps a value for the later steps of the scenario.</summary>
    /// <param name="parameter">The parameter.</param>
    /// <param name="value">Its value.</param>
    /// <returns>Success; or that no filter could refer to the parameter, or that the scenario already gives it.</returns>
    internal IGenericResult Give(string parameter, string value)
    {
        if (PipelineRunParameterReferences.Names("{{" + parameter + "}}") is not [var referenced]
            || !string.Equals(referenced, parameter, StringComparison.Ordinal))
            return GenericResult.Failure(DataTestRunLog.ParameterNotReferable(Logger, parameter));

        return _parameters.TryAdd(parameter, value)
            ? GenericResult.Success()
            : GenericResult.Failure(DataTestRunLog.ParameterGivenTwice(Logger, parameter));
    }

    /// <summary>Opens the rows a step reads by name: those of the scratch container the scenario gave under that name, else those of the data set.</summary>
    /// <param name="name">The scratch container or data set.</param>
    /// <param name="filter">The filter, or null for every row.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The rows, or why they cannot be read.</returns>
    public Task<IGenericResult<IRecordSource<DataRecord>>> OpenRows(string name, IFilterExpression? filter, CancellationToken cancellationToken = default) =>
        _scratch.TryGetValue(name, out var scratch)
            ? Task.FromResult(scratch.Open(filter, Logger))
            : Gateway.OpenRecordSource(new QueryCommand<Dictionary<string, object?>> { Filter = filter }, new DataSetTarget(name), cancellationToken);

    /// <summary>Keeps the rows of a scratch container for the later steps of the scenario.</summary>
    /// <param name="container">The scratch container's name.</param>
    /// <param name="table">The rows, the first the column names.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Success; or that a data set has that name, that the scenario already gives it, or that the table has a column twice.</returns>
    internal async Task<IGenericResult> GiveRows(string container, DataTestTable table, CancellationToken cancellationToken)
    {
        // A scratch container that hid a data set would let a test pass on its own rows while it reads as a test of the data set.
        var dataSet = await DataSets.Get(container, cancellationToken).ConfigureAwait(false);
        if (dataSet.IsFailure) return dataSet;
        if (dataSet.Value is not null) return GenericResult.Failure(DataTestRunLog.ScratchIsADataSet(Logger, container));

        var rows = DataTestScratchRows.Read(container, table, Logger);
        if (rows.IsFailure) return rows;

        return _scratch.TryAdd(container, rows.Value!)
            ? GenericResult.Success()
            : GenericResult.Failure(DataTestRunLog.ScratchGivenTwice(Logger, container));
    }
}
