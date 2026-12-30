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
    public ILogger<DataTestRunContext> Logger { get; }

    /// <summary>Reads a step's filter over a container: its <c>{{name}}</c> references are replaced by the scenario's parameters, and the result is read into a filter expression.</summary>
    /// <param name="owner">What the filter is of, for the refusal.</param>
    /// <param name="text">The filter, in the text grammar of a load step's filter expression.</param>
    /// <returns>The filter; or why it cannot be read, or which parameter the scenario does not give.</returns>
    [ReturnsResultCodes(20216, 91010)]
    [ReturnsResultCodeRange(20205, 20207)]
    public Result<IFilterExpression> Filter(string owner, string text)
    {
        var resolved = PipelineRunParameterReferences.Resolve(owner, text, _parameters, Logger);
        return !resolved.HasSucceeded(out var resolvedValue)
            ? resolved.PassUp<IFilterExpression>()
            : LoadFilterExpressions.Parse(owner, resolvedValue!, Logger);
    }

    /// <summary>
    /// Reads a step's filter over the rows it reads by name, as <see cref="Filter"/> does, and also takes a field of theirs whose name is not plain, such as
    /// <c>team.abbreviation</c> (FDW-10305).
    /// </summary>
    /// <param name="name">The scratch container or data set.</param>
    /// <param name="text">The filter, in the text grammar of a load step's filter expression.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The filter; or why it cannot be read, which parameter the scenario does not give, or that the data set does not exist.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IFilterExpression>> FilterRows(string name, string text, CancellationToken cancellationToken = default)
    {
        var resolved = PipelineRunParameterReferences.Resolve(name, text, _parameters, Logger);
        if (!resolved.HasSucceeded(out var resolvedValue))
            return resolved.PassUp<IFilterExpression>();
        if (_scratch.TryGetValue(name, out var scratch))
            return LoadFilterExpressions.Parse(name, resolvedValue!, scratch.Columns, Logger);

        var dataSet = await DataSets.Get(name, cancellationToken).ConfigureAwait(false);

        // A data set that is not there is a None: the filter is refused on it, and any other answer is passed up as it is.
        if (dataSet.IsNone)
            return Failure.From(DataTestRunLog<DataTestRunContext>.DataSetNotFound(Logger, name));
        if (!dataSet.HasSucceeded(out var found))
            return dataSet.PassUp<IFilterExpression>();

        // By exact case, as a source maps its fields: a name in another case would miss its mapping and reach the store as container.column.
        return LoadFilterExpressions.Parse(
            name, resolvedValue!, found!.Fields.Select(field => field.Name).ToHashSet(StringComparer.Ordinal), Logger);
    }

    /// <summary>Makes the context one scenario runs with: the same gateway, data sets, clock and logger, and no parameter or scratch container.</summary>
    /// <returns>The scenario's context.</returns>
    internal DataTestRunContext ForScenario() => new(this);

    /// <summary>Keeps a value for the later steps of the scenario.</summary>
    /// <param name="parameter">The parameter.</param>
    /// <param name="value">Its value.</param>
    /// <returns>Success; or that no filter could refer to the parameter, or that the scenario already gives it.</returns>
    [ReturnsResultCodeRange(22015, 22016)]
    internal Result Give(string parameter, string value)
    {
        if (PipelineRunParameterReferences.Names("{{" + parameter + "}}") is not [var referenced]
            || !string.Equals(referenced, parameter, StringComparison.Ordinal))
            return Failure.From(DataTestRunLog<DataTestRunContext>.ParameterNotReferable(Logger, parameter));

        return _parameters.TryAdd(parameter, value)
            ? Result.Succeeded()
            : Failure.From(DataTestRunLog<DataTestRunContext>.ParameterGivenTwice(Logger, parameter));
    }

    /// <summary>Opens the rows a step reads by name: those of the scratch container the scenario gave under that name, else those of the data set.</summary>
    /// <param name="name">The scratch container or data set.</param>
    /// <param name="filter">The filter, or null for every row.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The rows, or why they cannot be read.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<IRecordSource<DataRecord>>> OpenRows(string name, IFilterExpression? filter, CancellationToken cancellationToken = default) =>
        _scratch.TryGetValue(name, out var scratch)
            ? Task.FromResult(scratch.Open(filter, Logger))
            : Gateway.OpenRecordSource(new QueryCommand<Dictionary<string, object?>> { Filter = filter }, new DataSetTarget(name), cancellationToken);

    /// <summary>Keeps the rows of a scratch container for the later steps of the scenario.</summary>
    /// <param name="container">The scratch container's name.</param>
    /// <param name="table">The rows, the first the column names.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Success; or that a data set has that name, that the scenario already gives it, or that the table has a column twice.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal async Task<Result> GiveRows(string container, DataTestTable table, CancellationToken cancellationToken)
    {
        // A scratch container that hid a data set would let a test pass on its own rows while it reads as a test of the data set.
        var dataSet = await DataSets.Get(container, cancellationToken).ConfigureAwait(false);
        if (dataSet.HasSucceeded(out var hidden) && hidden is not null)
            return Failure.From(DataTestRunLog<DataTestRunContext>.ScratchIsADataSet(Logger, container));

        // No data set of that name is a None, which is what lets the container have it; any other answer is passed up as it is.
        if (!dataSet.IsSuccess && !dataSet.IsNone) return dataSet.WithoutValue();

        var rows = DataTestScratchRows.Read(container, table, Logger);
        if (!rows.HasSucceeded(out var kept)) return rows.PassUp();

        return _scratch.TryAdd(container, kept!)
            ? Result.Succeeded()
            : Failure.From(DataTestRunLog<DataTestRunContext>.ScratchGivenTwice(Logger, container));
    }
}
