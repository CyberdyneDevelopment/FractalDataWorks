using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Messages;
using Fdw.Operations;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Operations.Configuration;
using Fdw.Operations.Endpoints.Evaluations;
using Fdw.Operations.Evaluations;
using Fdw.Operations.Policies;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Quality.Checks;
using Fdw.Services.Quality.Evaluations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Fdw.Web.Api.Tests.Endpoints.Quality;

/// <summary>
/// The evaluations of one scenario that check data sets (FDW-9867). The check service, the evaluators and the runner that fires the policies are the real ones:
/// each evaluator is built by its Quality type's own factory behind the real <see cref="EvaluationServiceProvider"/>, as a host's EvaluationTypes registration
/// builds it, and the rules an evaluation states are judged by the real <see cref="SubjectEvaluations{TSubject}"/>. A configuration is read from its body by the
/// real <see cref="EvaluationMapper"/>, as the create route reads it. The stores are kept in memory: the evaluations and their links, the data sets, the
/// policies (each act is kept), and the gateway the runs are written through (each write is kept).
/// </summary>
internal sealed class QualityEvaluationWorld
{
    private const string ConfigurationStore = "ConfigurationDb";

    private const string DataSetKind = "DataSet";

    // The values a scenario cannot write as text: a null, and text that is only blanks.
    private static readonly Dictionary<string, object?> StandIns = new(StringComparer.Ordinal) { ["(null)"] = null, ["(blank)"] = "  " };

    private readonly Dictionary<Guid, IEvaluationImplementationConfiguration> _stored = [];
    private readonly Dictionary<Guid, List<Guid>> _attachedTo = [];
    private readonly Dictionary<string, Guid> _dataSets = new(StringComparer.Ordinal);
    private readonly Dictionary<Guid, Policy> _policies = [];
    private QualityChecks? _checks;
    private IEvaluationServiceProvider? _evaluators;

    /// <summary>Gets the tenant every read of the scenario is made for.</summary>
    public Guid TenantId { get; } = Guid.NewGuid();

    /// <summary>Gets or sets the store the host keeps the runs in; null when it states none.</summary>
    public string? ExecutionStore { get; set; }

    /// <summary>Gets or sets a value indicating whether the store refuses every write.</summary>
    public bool WritesRefused { get; set; }

    /// <summary>Gets each act of a policy: the policy and the firing.</summary>
    public List<(Guid PolicyId, PolicyFiring<IEvaluationSubject> Firing)> Acted { get; } = [];

    /// <summary>Gets each write through the gateway: the command and the target.</summary>
    public List<(IDataCommand Command, DataStoreTarget Target)> Written { get; } = [];

    /// <summary>Gets the real provider of the evaluators, over the factory of every Quality type.</summary>
    public IEvaluationServiceProvider Evaluators => _evaluators ??= BuildEvaluators();

    /// <summary>Gets the real check service over the scenario's stores.</summary>
    public QualityChecks Checks => _checks ??= BuildChecks();

    /// <summary>A Quality evaluation type.</summary>
    /// <param name="typeName">The type.</param>
    /// <returns>The type.</returns>
    public static IQualityEvaluationType Type(string typeName) => Assert.IsAssignableFrom<IQualityEvaluationType>(EvaluationTypes.ByName(typeName));

    /// <summary>
    /// A configuration body from settings a scenario states as "Setting=value; Setting=value"; "(none)" states none. A number is written as a number when it
    /// is one, a list as its items, and a setting the type does not declare as text.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="severity">The severity.</param>
    /// <param name="stated">The settings.</param>
    /// <returns>The body.</returns>
    public static JsonElement Body(IQualityEvaluationType type, string severity, string stated)
    {
        var body = new JsonObject { ["Severity"] = severity };
        var settings = string.Equals(stated, "(none)", StringComparison.Ordinal) ? [] : stated.Split("; ").Select(pair => pair.Split('=', 2));
        foreach (var setting in settings)
        {
            var (name, value) = (setting[0], setting[1]);
            var declared = type.ConfigurationFields.FirstOrDefault(field => string.Equals(field.Name, name, StringComparison.Ordinal));
            if (string.Equals(declared?.Kind.Name, "ValueList", StringComparison.Ordinal))
            {
                body[name] = new JsonArray([.. value.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(item => (JsonNode?)JsonValue.Create(item))]);
            }
            else if (declared is not null && declared.ValueType != typeof(string) && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out _))
            {
                body[name] = JsonNode.Parse(value);
            }
            else
            {
                body[name] = value;
            }
        }

        return JsonSerializer.SerializeToElement(body);
    }

    /// <summary>The configuration the create route would store for a body.</summary>
    /// <param name="typeName">The type.</param>
    /// <param name="id">The evaluation's id.</param>
    /// <param name="name">Its name.</param>
    /// <param name="severity">The severity.</param>
    /// <param name="stated">The settings.</param>
    /// <returns>The configuration, or the refusal.</returns>
    public static Result<IEvaluationImplementationConfiguration> Build(string typeName, Guid id, string name, string severity, string stated) =>
        EvaluationMapper.ToConfiguration(
            new EvaluationPayload { Name = name, Type = typeName, IsEnabled = true, FiresOnEntry = false, Configuration = Body(Type(typeName), severity, stated) },
            id,
            NullLogger.Instance);

    /// <summary>The values a scenario states, as "a, b, c": "(null)" is a null, "(blank)" is blank text and "(none)" is no value at all.</summary>
    /// <param name="stated">The values.</param>
    /// <returns>The values.</returns>
    public static IReadOnlyList<object?> Values(string stated) =>
        string.Equals(stated, "(none)", StringComparison.Ordinal)
            ? []
            : [.. stated.Split(", ").Select(value => StandIns.TryGetValue(value, out var standsFor) ? standsFor : value)];

    /// <summary>A read of a data set whose rows hold the values given in one field.</summary>
    /// <param name="dataSetId">The data set.</param>
    /// <param name="dataSetName">Its name.</param>
    /// <param name="field">The field.</param>
    /// <param name="values">The value of each row.</param>
    /// <returns>The read.</returns>
    public DataSetRead Read(Guid dataSetId, string dataSetName, string field, IReadOnlyList<object?> values) =>
        new(
            dataSetId,
            dataSetName,
            TenantId,
            DateTimeOffset.UnixEpoch,
            values.Count,
            [.. values.Select(value => (IReadOnlyDictionary<string, object?>)new Dictionary<string, object?>(StringComparer.Ordinal) { [field] = value })]);

    /// <summary>Stores a data set.</summary>
    /// <param name="name">Its name.</param>
    public void StoreDataSet(string name) => _dataSets[name] = Guid.NewGuid();

    /// <summary>Removes a stored data set and keeps what is attached to it.</summary>
    /// <param name="name">Its name.</param>
    public void RemoveDataSet(string name) => Assert.True(_dataSets.Remove(name));

    /// <summary>The id of a stored data set.</summary>
    /// <param name="name">Its name.</param>
    /// <returns>The id.</returns>
    public Guid DataSetId(string name) => _dataSets[name];

    /// <summary>Stores an evaluation of a Quality type, attached to nothing.</summary>
    /// <param name="typeName">The type.</param>
    /// <param name="name">The evaluation's name.</param>
    /// <param name="stated">Its settings.</param>
    public void Store(string typeName, string name, string stated)
    {
        var built = Build(typeName, Guid.NewGuid(), name, "Warning", stated);
        Assert.True(built.IsSuccess, built.CurrentMessage);
        Replace(built.ShouldHaveSucceeded());
    }

    /// <summary>Stores an evaluation whose type does not check a data set.</summary>
    /// <param name="typeName">The type.</param>
    /// <param name="name">The evaluation's name.</param>
    public void StoreOfAnotherType(string typeName, string name)
    {
        var id = Guid.NewGuid();
        Replace(Mock.Of<IEvaluationImplementationConfiguration>(evaluation => evaluation.Id == id && evaluation.Name == name && evaluation.Implementation == typeName));
    }

    /// <summary>Stores an evaluation in place of the one of its id.</summary>
    /// <param name="evaluation">The evaluation.</param>
    public void Replace(IEvaluationImplementationConfiguration evaluation) => _stored[evaluation.Id] = evaluation;

    /// <summary>Attaches a stored evaluation to a stored data set.</summary>
    /// <param name="name">The evaluation.</param>
    /// <param name="dataSetName">The data set.</param>
    public void Attach(string name, string dataSetName)
    {
        var id = Evaluation(name).Id;
        if (!_attachedTo.TryGetValue(id, out var subjects))
        {
            _attachedTo[id] = subjects = [];
        }

        subjects.Add(_dataSets[dataSetName]);
    }

    /// <summary>The stored evaluation of a name.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The evaluation.</returns>
    public IEvaluationImplementationConfiguration Evaluation(string name) =>
        Assert.Single(_stored.Values, stored => string.Equals(stored.Name, name, StringComparison.Ordinal));

    /// <summary>Stores a Notify policy.</summary>
    /// <param name="name">Its name.</param>
    /// <returns>Its id.</returns>
    public Guid StorePolicy(string name)
    {
        var notify = PolicyTypes.ByName("Notify");
        var policy = new Policy(Guid.NewGuid(), name, notify, notify.NewConfiguration());
        _policies[policy.Id] = policy;
        return policy.Id;
    }

    /// <summary>The id of a stored policy.</summary>
    /// <param name="name">Its name.</param>
    /// <returns>The id.</returns>
    public Guid PolicyId(string name) => Assert.Single(_policies.Values, policy => string.Equals(policy.Name, name, StringComparison.Ordinal)).Id;

    /// <summary>Gives a stored evaluation a rule of its own: the policy fires when the measured field is at least the value given.</summary>
    /// <param name="ruleName">The evaluation.</param>
    /// <param name="policyName">The policy.</param>
    /// <param name="field">The measured field.</param>
    /// <param name="atLeast">The least value that fires.</param>
    public void Fires(string ruleName, string policyName, string field, long atLeast) =>
        Evaluation(ruleName).Rules.Add(new EvaluationRuleConfiguration
        {
            Id = Guid.NewGuid(), Ordinal = 1, PolicyId = PolicyId(policyName),
            FilterGroups =
            [
                new EvaluationFilterGroupConfiguration
                {
                    Id = Guid.NewGuid(), Operator = "All", Ordinal = 1,
                    Conditions =
                    [
                        new EvaluationFilterConditionConfiguration
                        {
                            Id = Guid.NewGuid(), FieldName = field, Operator = "GreaterThanOrEqual",
                            Value = atLeast.ToString(CultureInfo.InvariantCulture), DataType = "Int64", Ordinal = 1,
                        },
                    ],
                },
            ],
        });

    /// <summary>The gateway the runs are written through: each write is kept, and refused when the scenario says the store refuses them.</summary>
    /// <returns>The gateway.</returns>
    public IDataGateway Gateway()
    {
        var gateway = new Mock<IDataGateway>();
        gateway
            .Setup(g => g.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Returns((IDataCommand command, DataStoreTarget target, CancellationToken _) =>
            {
                Written.Add((command, target));
                return Task.FromResult(WritesRefused
                    ? Failure.From(new GenericMessage("the store refused the write in this scenario"))
                    : Result<int>.Succeeded(1));
            });
        return gateway.Object;
    }

    // The provider a host's EvaluationTypes registration builds: the domain's own, with the provider of each Quality type's factory registered under its name.
    private static EvaluationServiceProvider BuildEvaluators()
    {
        var services = new ServiceCollection()
            .AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance)
            .AddSingleton(typeof(ILogger<>), typeof(NullLogger<>))
            .BuildServiceProvider();
        var provider = new EvaluationServiceProvider(NullLogger<EvaluationServiceProvider>.Instance);
        foreach (var type in EvaluationTypes.All().Values.OfType<IQualityEvaluationType>())
        {
            var arguments = OptionArguments(type.GetType());
            var implementation = Assert.IsAssignableFrom<IImplementationServiceProvider<IEvaluatorService, IEvaluationImplementationConfiguration>>(
                ActivatorUtilities.CreateInstance(
                    services,
                    typeof(EvaluationImplementationServiceProvider<,,>).MakeGenericType(arguments[1], arguments[2], arguments[3]),
                    ActivatorUtilities.CreateInstance(services, arguments[2])));
            Assert.True(provider.Register(type.Name, () => implementation).IsSuccess);
        }

        return provider;
    }

    // The evaluator, factory and configuration a type declares: the type arguments of its EvaluationTypeOptionBase.
    private static Type[] OptionArguments(Type type) =>
        type is { IsGenericType: true } && type.GetGenericTypeDefinition() == typeof(EvaluationTypeOptionBase<,,,>)
            ? type.GetGenericArguments()
            : OptionArguments(Assert.IsAssignableFrom<Type>(type.BaseType));

    private QualityChecks BuildChecks()
    {
        var evaluations = new Mock<IEvaluationConfigurationProvider>();
        evaluations.Setup(p => p.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .Returns((Guid id, CancellationToken _) =>
                Task.FromResult(_stored.TryGetValue(id, out var stored)
                    ? Result<IEvaluationImplementationConfiguration>.Succeeded(stored)
                    : Result<IEvaluationImplementationConfiguration>.NoValue()));
        evaluations.Setup(p => p.Get(It.IsAny<DomainQuery>(), It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .Returns((DomainQuery query, int _, ConfigurationReadOptions _, CancellationToken _) =>
                Task.FromResult(Result<ConfigurationPage<IEvaluationImplementationConfiguration>>.Succeeded(
                    new ConfigurationPage<IEvaluationImplementationConfiguration>(query.Skip, query.Take, false, _ => _stored.Values.ToList().ToAsyncEnumerable()))));

        var links = new Mock<IEvaluationLinks>();
        links.Setup(l => l.SubjectsOf(DataSetKind, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .Returns((string _, Guid evaluationId, CancellationToken _) =>
                Task.FromResult(Result<IReadOnlyList<Guid>>.Succeeded(_attachedTo.TryGetValue(evaluationId, out var subjects) ? subjects : [])));
        links.Setup(l => l.EvaluationsOf(DataSetKind, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .Returns((string _, Guid dataSetId, CancellationToken _) =>
                Task.FromResult(Result<IReadOnlyList<IEvaluationImplementationConfiguration>>.Succeeded(
                    [.. _attachedTo.Where(pair => pair.Value.Contains(dataSetId)).Select(pair => _stored[pair.Key])])));

        var dataSets = new Mock<IDataSetConfigurationProvider>();
        dataSets.Setup(p => p.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .Returns((Guid id, CancellationToken _) =>
                Task.FromResult(_dataSets.Where(pair => pair.Value == id).Select(pair => DataSet(pair.Value, pair.Key)).FirstOrDefault() is { } found
                    ? Result<IDataSetImplementationConfiguration>.Succeeded(found)
                    : Result<IDataSetImplementationConfiguration>.NoValue()));

        var policies = new Mock<IPolicies>();
        policies.Setup(p => p.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .Returns((Guid id, CancellationToken _) => Task.FromResult(Result<Policy>.Succeeded(_policies[id])));
        policies.Setup(p => p.Act(It.IsAny<Guid>(), It.IsAny<PolicyFiring<IEvaluationSubject>>(), It.IsAny<CancellationToken>()))
            .Returns((Guid id, PolicyFiring<IEvaluationSubject> firing, CancellationToken _) =>
            {
                Acted.Add((id, firing));
                return Task.FromResult(Result.Succeeded());
            });

        var runner = new SubjectEvaluations<DataSetRead>(
            new AttachedEvaluations(Mock.Of<IConfigurationGatewayProvider>(), evaluations.Object, ConfigurationStore), Evaluators, policies.Object, new Entries(), new Judgments());
        return new QualityChecks(evaluations.Object, links.Object, dataSets.Object, Evaluators, runner);
    }

    private static IDataSetImplementationConfiguration DataSet(Guid id, string name) =>
        Mock.Of<IDataSetImplementationConfiguration>(dataSet => dataSet.Id == id && dataSet.Name == name);

    // An evaluation states no entry rule here, so nothing enters; the table is kept in memory all the same.
    private sealed class Entries : IEvaluationEntries
    {
        private readonly HashSet<EvaluationEntryKey> _open = [];

        public Task<Result<bool>> Enter(EvaluationEntryKey key, DateTimeOffset at, CancellationToken cancellationToken = default) =>
            Task.FromResult(Result<bool>.Succeeded(_open.Add(key)));

        public Task<Result> Leave(EvaluationEntryKey key, DateTimeOffset at, CancellationToken cancellationToken = default)
        {
            _open.Remove(key);
            return Task.FromResult(Result.Succeeded());
        }
    }

    private sealed class Judgments : IEvaluationJudgments
    {
        public Task<Result> Keep(EvaluationJudgment judgment, CancellationToken cancellationToken = default) => Task.FromResult(Result.Succeeded());
    }
}
