using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Abstractions;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Configuration;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Data.Abstractions.Mappers.PocoMappers;
using Fdw.Data.RowSources.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;

namespace Fdw.Services.Tests.Steps;

/// <summary>
/// The gateway of FederationOptions.feature: rows held in memory by container, written, retired and read as ConfigurationDb answers them. A save
/// writes a new current row (and, when it replaces the current version, retires that version first and answers it); a retire marks the current rows
/// its field values select not current and answers them; a read answers the rows every In and Equal condition of its filter selects.
/// </summary>
/// <remarks>
/// A condition of any other operator, or an Or group, is refused rather than ignored, so a read this fixture cannot answer truly fails the step that
/// made it instead of answering rows the store would not.
/// </remarks>
internal sealed class FederationOptionGateway : IConfigurationGateway
{
    private const string CurrentColumn = "IsCurrent";
    private const string DeletedColumn = "IsDeleted";

    private readonly Dictionary<string, List<Dictionary<string, object?>>> _rows = new(StringComparer.Ordinal);
    private int _rowId;

    internal FederationOptionGateway(IDataStore store) => DataStores = [store];

    public string ConnectionName => FederationOptionTree.StoreName;

    public IReadOnlyList<IDataStore> DataStores { get; }

    /// <inheritdoc/>
    public Guid? SystemContextTenant => null;

    /// <inheritdoc/>
    public Guid? ActiveTenant => null;

    /// <summary>The current rows of a container.</summary>
    /// <param name="container">The container.</param>
    /// <returns>Its current rows.</returns>
    internal IReadOnlyList<Dictionary<string, object?>> Current(string container) => [.. Held(container).Where(row => row[CurrentColumn] is true)];

    /// <summary>Holds a new current row in a container and gives it the next RowId, as an insert does.</summary>
    /// <param name="container">The container.</param>
    /// <param name="row">The row's columns.</param>
    /// <returns>The row as held.</returns>
    internal Dictionary<string, object?> Hold(string container, Dictionary<string, object?> row)
    {
        row[FederationOptionTree.RowIdColumn] = ++_rowId;
        row[CurrentColumn] = true;
        row[DeletedColumn] = false;
        Held(container).Add(row);
        return row;
    }

    public Task<IGenericResult<T>> Execute<T>(IDataCommand command, DataStoreTarget target, CancellationToken cancellationToken = default)
        => Task.FromResult(Answer<T>(command, target));

    public Task<IGenericResult<T>> Execute<T>(IDataCommand command, DataStoreTarget target, bool useCache, CancellationToken cancellationToken = default)
        => Task.FromResult(Answer<T>(command, target));

    public Task<IGenericResult> Execute(IDataCommand command, DataStoreTarget target, CancellationToken cancellationToken = default)
        => Task.FromResult<IGenericResult>(GenericResult.Failure(Unanswered(command, target, "no answer")));

    public Task<IGenericResult<IEnumerable<object>>> Execute(IDataCommand command, DataStoreTarget target, Type rowType, CancellationToken cancellationToken = default)
        => Task.FromResult(GenericResult<IEnumerable<object>>.Failure(Unanswered(command, target, rowType.Name)));

    public Task<IGenericResult<T>> Execute<T>(IDataCommand command, DataSetTarget target, CancellationToken cancellationToken = default)
        => Task.FromResult(GenericResult<T>.Failure(new GenericMessage("A configuration save is not routed through a data set.")));

    public Task<IGenericResult<T>> Execute<T>(IVectorizedDataCommand<T> command, DataStoreTarget target, CancellationToken cancellationToken = default)
        => Task.FromResult(GenericResult<T>.Failure(new GenericMessage("A configuration save sends no vectorized command.")));

    public Task<IGenericResult<IRecordSource<DataRecord>>> OpenRecordSource(IDataCommand command, DataStoreTarget target, CancellationToken cancellationToken = default)
        => Task.FromResult(GenericResult<IRecordSource<DataRecord>>.Failure(new GenericMessage("A configuration read opens no record source.")));

    public Task<IGenericResult<IRecordSource<DataRecord>>> OpenRecordSource(IDataCommand command, DataSetTarget target, CancellationToken cancellationToken = default)
        => Task.FromResult(GenericResult<IRecordSource<DataRecord>>.Failure(new GenericMessage("A configuration read opens no record source.")));

    public Task<IGenericResult<IDataGatewayTransaction>> BeginTransaction(string connectionName, CancellationToken cancellationToken = default)
        => Task.FromResult(GenericResult<IDataGatewayTransaction>.Success(new FederationOptionTransaction(this)));

    public void InvalidateCachedResults(DataStoreTarget target)
    {
        // Nothing is cached here: every read answers the rows held.
    }

    string IPlatformService.Id => nameof(FederationOptionGateway);

    string IPlatformService.ServiceType => "DataGateway";

    bool IPlatformService.IsAvailable => true;

    Task<IGenericResult<T>> IGenericService.Execute<T>(IGenericCommand command, CancellationToken cancellationToken)
        => throw new NotSupportedException("This fixture routes by target, never by a bare command.");

    Task<IGenericResult> IGenericService.Execute(IGenericCommand command, CancellationToken cancellationToken)
        => throw new NotSupportedException("This fixture routes by target, never by a bare command.");

    private IGenericResult<T> Answer<T>(IDataCommand command, DataStoreTarget target)
    {
        if (command is ConfigurationRetireCommand retire)
            return Written<T>(Retire(target.Container, retire), null);

        if (command is IConfigurationSaveCommand save)
            return Save<T>(target.Container, save);

        return typeof(T) == typeof(IEnumerable<Dictionary<string, object?>>)
            ? GenericResult<T>.Success((T)(object)Read(target.Container, command))
            : GenericResult<T>.Failure(Unanswered(command, target, typeof(T).Name));
    }

    private IGenericResult<T> Save<T>(string container, IConfigurationSaveCommand save)
    {
        if (save.InputData is not IGenericConfiguration record)
            return GenericResult<T>.Failure(new GenericMessage($"A save into '{container}' carried no configuration."));

        var mapper = PocoMapperCollection.ByName(record.GetType().Name);
        if (ReferenceEquals(mapper, PocoMapperCollection.NotFound))
            return GenericResult<T>.Failure(new GenericMessage($"No mapper writes '{record.GetType().Name}'."));

        List<IReadOnlyDictionary<string, object?>> retired = save.ReplacesCurrent
            ? Retire(container, new Dictionary<string, object?>(StringComparer.Ordinal) { [FederationOptionTree.IdColumn] = record.Id }, markDeleted: false)
            : [];
        var columns = new Dictionary<string, object?>(mapper.MapToParameters(record), StringComparer.Ordinal);
        foreach (var (column, value) in save.FieldValues)
            columns[column] = value;

        var held = Hold(container, columns);
        return Written<T>(retired, new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [FederationOptionTree.RowIdColumn] = held[FederationOptionTree.RowIdColumn],
            [FederationOptionTree.IdColumn] = record.Id,
        });
    }

    private List<IReadOnlyDictionary<string, object?>> Retire(string container, ConfigurationRetireCommand retire)
    {
        if (retire.FieldValues is { } fields)
            return Retire(container, fields, retire.MarkDeleted);

        return retire.KeyValues is [Guid id]
            ? Retire(container, new Dictionary<string, object?>(StringComparer.Ordinal) { [FederationOptionTree.IdColumn] = id }, retire.MarkDeleted)
            : throw new NotSupportedException($"A retire of '{container}' that states neither field values nor one durable Id is not answered here.");
    }

    private List<IReadOnlyDictionary<string, object?>> Retire(string container, IReadOnlyDictionary<string, object?> match, bool markDeleted)
    {
        var retired = new List<IReadOnlyDictionary<string, object?>>();
        foreach (var row in Held(container).Where(row => row[CurrentColumn] is true && match.All(field => Same(row.GetValueOrDefault(field.Key), field.Value))))
        {
            row[CurrentColumn] = false;
            row[DeletedColumn] = markDeleted;
            retired.Add(new Dictionary<string, object?>(row, StringComparer.Ordinal));
        }

        return retired;
    }

    private List<Dictionary<string, object?>> Read(string container, IDataCommand command)
    {
        var conditions = command is IQueryCommand { Filter.Root: { } root } ? Conditions(root).ToList() : [];
        return [.. Held(container)
            .Where(row => conditions.TrueForAll(condition => Selects(condition, row)))
            .Select(row => new Dictionary<string, object?>(row, StringComparer.Ordinal))];
    }

    private static IEnumerable<FilterCondition> Conditions(IFilterNode node) => node switch
    {
        FilterCondition condition => [condition],
        FilterGroup group when ReferenceEquals(group.Operator, LogicalOperator.And) => group.Nodes.SelectMany(Conditions),
        _ => throw new NotSupportedException($"A filter node '{node.GetType().Name}' is not answered here: only And groups of In and Equal conditions are."),
    };

    private static bool Selects(FilterCondition condition, Dictionary<string, object?> row)
    {
        var value = row.GetValueOrDefault(condition.PropertyName);
        if (string.Equals(condition.Operator.Name, "Equal", StringComparison.Ordinal))
            return Same(value, condition.Value);

        if (string.Equals(condition.Operator.Name, "In", StringComparison.Ordinal) && condition.Value is IEnumerable wanted and not string)
            return wanted.Cast<object?>().Any(item => Same(value, item));

        throw new NotSupportedException($"A condition '{condition.Operator.Name}' on '{condition.PropertyName}' is not answered here.");
    }

    private static bool Same(object? left, object? right) => string.Equals(Text(left), Text(right), StringComparison.Ordinal);

    private static string Text(object? value) => Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;

    private static IGenericResult<T> Written<T>(IReadOnlyList<IReadOnlyDictionary<string, object?>> retired, IReadOnlyDictionary<string, object?>? written)
        => typeof(T) == typeof(ConfigurationWriteResult)
            ? GenericResult<T>.Success((T)(object)new ConfigurationWriteResult(retired, written))
            : GenericResult<T>.Failure(new GenericMessage($"A write is answered as {nameof(ConfigurationWriteResult)}, not {typeof(T).Name}."));

    private static GenericMessage Unanswered(IDataCommand command, DataStoreTarget target, string answer)
        => new($"The federation option store does not answer {command.GetType().Name} on '{target.Container}' as {answer}.");

    private List<Dictionary<string, object?>> Held(string container)
    {
        if (!_rows.TryGetValue(container, out var held))
        {
            held = [];
            _rows[container] = held;
        }

        return held;
    }
}
