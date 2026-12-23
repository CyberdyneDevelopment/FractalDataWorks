using System.Text.Json;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Messages;
using Fdw.Operations.Evaluations;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Web.RestEndpoints.Query;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Tests.Evaluations;

/// <summary>
/// The operational store the hosts of a scenario share (FDW-9548): the rows of ops.EvaluationEntry and ops.EvaluationJudgment, read and written through a gateway that
/// answers each query by the command's own filter and hands out copies, as a database does. Like the filtered unique index of ops.EvaluationEntry, it refuses an insert of
/// a second open entry of one key.
/// </summary>
internal sealed class OperationalStore
{
    /// <summary>The name the hosts state for their operational store.</summary>
    internal const string Name = "OpsDb";

    private const string Path = "ops";
    private const string EntryContainer = "EvaluationEntry";
    private const string JudgmentContainer = "EvaluationJudgment";

    private readonly Table<EvaluationEntryRow> _entries;
    private readonly Table<EvaluationJudgmentRow> _judgments = new((_, _) => false);
    private bool _missNextEntryRead;
    private bool _refusesEntries;

    /// <summary>Initializes a new instance of the <see cref="OperationalStore"/> class.</summary>
    public OperationalStore() => _entries = new((rows, row) => _refusesEntries || rows.Exists(held => held.LeftAt is null && SameKey(held, row)));

    /// <summary>Gets the rows of ops.EvaluationEntry.</summary>
    public IReadOnlyList<EvaluationEntryRow> Entries => _entries.Rows;

    /// <summary>Gets the rows of ops.EvaluationJudgment.</summary>
    public IReadOnlyList<EvaluationJudgmentRow> Judgments => _judgments.Rows;

    /// <summary>Answers the next read of the entries as it stood before another host's insert: with no row.</summary>
    public void MissNextEntryRead() => _missNextEntryRead = true;

    /// <summary>Refuses every insert of an entry, as a store that cannot be written does.</summary>
    public void RefuseEntries() => _refusesEntries = true;

    /// <summary>Builds the gateways of one host onto this store.</summary>
    /// <returns>The gateways, whose main gateway reads and writes this store.</returns>
    public IDataGatewayProvider Gateways()
    {
        var writes = new Dictionary<string, Func<IDataCommand, IGenericResult<int>>>(StringComparer.Ordinal)
        {
            [EntryContainer] = _entries.Write,
            [JudgmentContainer] = _judgments.Write,
        };
        var gateway = new Mock<IDataGateway>();
        gateway.Setup(g => g.Execute<IEnumerable<EvaluationEntryRow>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Returns((IDataCommand command, DataStoreTarget target, CancellationToken _) => Task.FromResult(ReadEntries(command, Held(target, EntryContainer))));
        gateway.Setup(g => g.Execute<IEnumerable<EvaluationJudgmentRow>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Returns((IDataCommand command, DataStoreTarget target, CancellationToken _) => Task.FromResult(_judgments.Query(command, Held(target, JudgmentContainer))));
        gateway.Setup(g => g.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Returns((IDataCommand command, DataStoreTarget target, CancellationToken _) => Task.FromResult(writes[Held(target, target.Container)](command)));
        var gateways = new Mock<IDataGatewayProvider>();
        gateways.Setup(p => p.ByName(DataGatewayNames.Main)).Returns(gateway.Object);
        return gateways.Object;
    }

    private static bool SameKey(EvaluationEntryRow held, EvaluationEntryRow row) =>
        held.TenantId == row.TenantId && held.EvaluationId == row.EvaluationId && held.RuleOrdinal == row.RuleOrdinal && held.SubjectId == row.SubjectId
        && string.Equals(held.SubjectKind, row.SubjectKind, StringComparison.Ordinal) && string.Equals(held.OccurrenceKey, row.OccurrenceKey, StringComparison.Ordinal);

    // Every call names this store, its path and a container it holds.
    private static string Held(DataStoreTarget target, string container)
    {
        Assert.Equal((Name, Path, container), (target.DataStore, target.Path, target.Container));
        return container;
    }

    private IGenericResult<IEnumerable<EvaluationEntryRow>> ReadEntries(IDataCommand command, string container)
    {
        if (!_missNextEntryRead)
        {
            return _entries.Query(command, container);
        }

        _missNextEntryRead = false;
        return GenericResult<IEnumerable<EvaluationEntryRow>>.Success([]);
    }

    // One table: a query answers copies of the rows its filter matches; an insert adds copies unless the table refuses them; an update writes the members it sets.
    private sealed class Table<TRow>(Func<List<TRow>, TRow, bool> refuses)
        where TRow : class
    {
        public List<TRow> Rows { get; } = [];

        public IGenericResult<IEnumerable<TRow>> Query(IDataCommand command, string container)
        {
            var filter = Assert.IsType<QueryCommand<TRow>>(command).Filter?.Root;
            Assert.NotNull(filter);
            return GenericResult<IEnumerable<TRow>>.Success([.. Rows.Where(row => InMemoryQuery.Matches(Values(row), filter, NullLogger.Instance).Value).Select(Copy)]);
        }

        public IGenericResult<int> Write(IDataCommand command) =>
            command is InsertCommand<TRow> insert ? Insert([.. insert.Data]) : Update(Assert.IsType<UpdateCommand<TRow>>(command));

        private static Dictionary<string, object?> Values(TRow row) =>
            typeof(TRow).GetProperties().ToDictionary(property => property.Name, property => property.GetValue(row), StringComparer.Ordinal);

        private static TRow Copy(TRow row) => Assert.IsType<TRow>(JsonSerializer.Deserialize<TRow>(JsonSerializer.Serialize(row)));

        private IGenericResult<int> Insert(IReadOnlyList<TRow> rows)
        {
            if (rows.Any(row => refuses(Rows, row)))
            {
                return GenericResult<int>.Failure(new GenericMessage($"Cannot insert a duplicate key row in object '{typeof(TRow).Name}'."));
            }

            Rows.AddRange(rows.Select(Copy));
            return GenericResult<int>.Success(rows.Count);
        }

        private IGenericResult<int> Update(UpdateCommand<TRow> command)
        {
            var filter = command.Filter?.Root;
            Assert.NotNull(filter);
            var sets = Assert.IsAssignableFrom<IReadOnlyList<string>>(command.Sets);
            var matched = Rows.Where(row => InMemoryQuery.Matches(Values(row), filter, NullLogger.Instance).Value).ToList();
            foreach (var property in sets.Select(set => Assert.IsAssignableFrom<System.Reflection.PropertyInfo>(typeof(TRow).GetProperty(set))))
            {
                matched.ForEach(row => property.SetValue(row, property.GetValue(command.Data)));
            }

            return GenericResult<int>.Success(matched.Count);
        }
    }
}
