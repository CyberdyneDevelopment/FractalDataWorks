using Fdw.Commands.Data.Abstractions;
using Fdw.Configuration;
using Fdw.Data.Abstractions.Mappers.PocoMappers;
using Fdw.Messages;
using Fdw.Operations.Configuration;
using Fdw.Operations.Evaluations;
using Fdw.Operations.Evaluations.ScheduleFails;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Reqnroll;

namespace Fdw.Operations.Tests.Steps;

/// <summary>
/// The steps of EvaluationDescriptions.feature (FDW-7205, FDW-9589, FDW-9492): the real evaluation provider over a description writer and query part that stand in
/// strictly; <c>DescriptionServiceTests</c> and <c>DescriptionQueriesTests</c> cover what they do. A ScheduleFails evaluation is the record, as every evaluation is
/// the record of a type of EvaluationTypes.
/// </summary>
[Binding]
internal sealed class EvaluationDescriptionSteps
{
    private static readonly Dictionary<string, Guid> Ids = new(StringComparer.Ordinal)
    {
        ["ScheduleFailureLimit"] = Guid.Parse("00000000-0000-0000-0000-0000000007e1"),
    };

    private readonly Mock<IDescriptionWriter> _writer = new(MockBehavior.Strict);
    private readonly Mock<IDescriptionQueries> _queries = new(MockBehavior.Strict);
    private readonly Dictionary<string, string> _stored = new(StringComparer.Ordinal);
    private readonly List<(string Type, Guid Owner)> _ownedRemoved = [];
    private Result? _answer;
    private Result<IEvaluationImplementationConfiguration>? _read;
    private IGenericMessage? _describeFails;
    private IGenericMessage? _readFails;
    private IGenericMessage? _removeFails;
    private string? _described;
    private string? _describedUnder;
    private Guid? _describedId;
    private string? _expected;
    private string? _removedUnder;
    private Guid? _removedId;

    private EvaluationConfigurationProvider Provider() =>
        new(
            NullLogger<EvaluationConfigurationProvider>.Instance, new Mock<IConfigurationGatewayProvider>(MockBehavior.Strict).Object, "PlatformConfiguration", "workflow",
            "Evaluation", _writer.Object, new Mock<IDescriptionReader>(MockBehavior.Strict).Object, _queries.Object, new Mock<IServiceScopeFactory>(MockBehavior.Strict).Object);

    private static ScheduleFailsEvaluationConfiguration Record(string name, string? text = null) =>
        new() { Id = Ids[name], Name = name, Domain = "Evaluation", Implementation = "ScheduleFails", Description = text };

    // A real provider over a store that holds one domain row, and the implementation read that answers its record: the read the base makes for one member by Id.
    private EvaluationConfigurationProvider Holding(ScheduleFailsEvaluationConfiguration record)
    {
        PocoMapperCollection.RegisterMember(new DomainConfigurationPocoMapper());
        var gateway = new Mock<IConfigurationGateway>();
        gateway
            .Setup(g => g.Execute<IEnumerable<DomainConfiguration>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IEnumerable<DomainConfiguration>>.Succeeded(
                [new DomainConfiguration { Id = record.Id, Name = record.Name, Domain = "Evaluation", Implementation = "Held" }]));
        var gateways = new Mock<IConfigurationGatewayProvider>();
        gateways.Setup(p => p.Get("PlatformConfiguration")).Returns(Result<IConfigurationGateway>.Succeeded(gateway.Object));
        var implementation = new Mock<IImplementationConfigurationProvider<IEvaluationImplementationConfiguration>>();
        implementation.Setup(p => p.Get(record.Id, It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IEvaluationImplementationConfiguration>.Succeeded(record));
        var provider = new EvaluationConfigurationProvider(
            NullLogger<EvaluationConfigurationProvider>.Instance, gateways.Object, "PlatformConfiguration", "workflow", "Evaluation", _writer.Object,
            new Mock<IDescriptionReader>(MockBehavior.Strict).Object, _queries.Object, new Mock<IServiceScopeFactory>(MockBehavior.Strict).Object);
        Assert.True(provider.Register("Held", implementation.Object).IsSuccess);
        return provider;
    }

    private static IReadOnlyList<string> Described() =>
        [.. EvaluationTypes.All().Values.OfType<IDescribesItsChildren>().Select(type => type.ChildDescriptionType).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

    [Given("describing an evaluation fails with {string}")]
    public void DescribingFails(string reason) => _describeFails = new GenericMessage(reason);

    [Given("the stored description of the evaluation {string} is {string}")]
    public void TheDescriptionIs(string name, string text) => _stored[name] = text;

    [Given("reading evaluation descriptions fails with {string}")]
    public void ReadingFails(string reason) => _readFails = new GenericMessage(reason);

    [Given("removing evaluation descriptions fails with {string}")]
    public void RemovingFails(string reason) => _removeFails = new GenericMessage(reason);

    [When("the evaluation {string} is saved with the description {string}")]
    public Task SavedWithText(string name, string text) => Save(name, text);

    [When("the evaluation {string} is saved with the description none")]
    public Task SavedWithNone(string name) => Save(name, null);

    private async Task Save(string name, string? text)
    {
        _writer
            .Setup(w => w.Describe(It.IsAny<string>(), "Text", It.IsAny<Guid>(), name, It.IsAny<string?>(), It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .Callback<string, string, Guid, string, string?, ConfigurationWriteScope, CancellationToken>((type, _, id, _, described, _, _) =>
            {
                _describedUnder = type;
                _describedId = id;
                _described = described;
            })
            .ReturnsAsync(_describeFails is { } reason ? Failure.From(reason) : Result.Succeeded());
        _answer = await Provider().Written(Record(name, text), null!, TestContext.Current.CancellationToken);
        _expected = text;
    }

    [When("the evaluation {string} is read by its Id")]
    public async Task ReadById(string name)
    {
        var record = Record(name);
        _queries
            .Setup(q => q.OwnTexts("Evaluation", It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(_readFails is { } reason
                ? Failure.From(reason)
                : Result<IReadOnlyDictionary<Guid, string>>.Succeeded(
                    _stored.Where(pair => Ids.ContainsKey(pair.Key)).ToDictionary(pair => Ids[pair.Key], pair => pair.Value)));
        _read = await Holding(record).Get(record.Id, TestContext.Current.CancellationToken);
    }

    [When("the references of the evaluation {string} are removed")]
    public async Task TheReferencesAreRemoved(string name)
    {
        _writer
            .Setup(w => w.DeleteAbout(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .Callback<string, Guid, ConfigurationWriteScope, CancellationToken>((type, id, _, _) =>
            {
                _removedUnder = type;
                _removedId = id;
            })
            .ReturnsAsync(_removeFails is { } reason ? Failure.From(reason) : Result.Succeeded());
        _writer
            .Setup(w => w.DeleteOwnedBy(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .Callback<string, Guid, ConfigurationWriteScope, CancellationToken>((type, owner, _, _) => _ownedRemoved.Add((type, owner)))
            .ReturnsAsync(Result.Succeeded());
        _answer = await Provider().RemoveReferences(Ids[name], null!, TestContext.Current.CancellationToken);
    }

    [Then("the evaluation provider observes writes, removes references and searches the field {string} and the descriptions under {string}")]
    public void TheProviderDeclares(string field, string descriptionType)
    {
        var provider = Provider();
        Assert.IsAssignableFrom<IConfigurationWriteObserver<IEvaluationImplementationConfiguration>>(provider);
        Assert.IsAssignableFrom<IReferencedConfigurationProvider<IEvaluationImplementationConfiguration>>(provider);
        var declared = Assert.IsAssignableFrom<IConfigurationOwnText<IEvaluationImplementationConfiguration>>(provider);
        Assert.Equal(descriptionType, declared.DescriptionType);
        Assert.Equal([field], declared.SearchedFields);
    }

    [Then("the evaluation provider's contained description types are those of the evaluation types that describe their children")]
    public void TheContainedTypes() =>
        Assert.Equal(Described(), [.. Provider().ContainedDescriptionTypes.Order(StringComparer.Ordinal)]);

    [Then("they hold {string}")]
    public void TheyHold(string descriptionType) => Assert.Contains(descriptionType, Provider().ContainedDescriptionTypes);

    [Then("the mapper of the evaluation configuration {string} has no property {string}")]
    public static void TheMapperHasNo(string configuration, string property)
    {
        var mapper = PocoMapperCollection.ByName(configuration);
        Assert.NotSame(PocoMapperCollection.NotFound, mapper);
        Assert.DoesNotContain(property, mapper.GetPropertyNames());
    }

    [Then("the evaluation is described under {string} with that text")]
    public void ItIsDescribed(string descriptionType)
    {
        Assert.True(_answer?.IsSuccess, _answer?.CurrentMessage);
        Assert.Equal(descriptionType, _describedUnder);
        Assert.Equal(Ids["ScheduleFailureLimit"], _describedId);
        Assert.Equal(_expected, _described);
    }

    [Then("the evaluation save fails with {string}")]
    public void TheSaveFails(string reason)
    {
        Assert.True(_answer?.IsFailure);
        Assert.Contains(reason, Assert.IsAssignableFrom<Result>(_answer).CurrentMessage, StringComparison.Ordinal);
    }

    [Then("the evaluation read carries {string}")]
    public void TheReadCarries(string text)
    {
        Assert.True(_read?.IsSuccess, _read?.CurrentMessage);
        Assert.True(Assert.IsAssignableFrom<Result<IEvaluationImplementationConfiguration>>(_read).HasSucceeded(out var readValue));
        Assert.Equal(text, readValue?.Description);
    }

    [Then("the evaluation read fails with {string}")]
    public void TheReadFails(string reason)
    {
        Assert.True(_read?.IsFailure);
        Assert.Contains(reason, Assert.IsAssignableFrom<Result<IEvaluationImplementationConfiguration>>(_read).CurrentMessage, StringComparison.Ordinal);
    }

    [Then("the evaluation's descriptions under {string} are removed")]
    public void ItsDescriptionsAreRemoved(string descriptionType)
    {
        Assert.True(_answer?.IsSuccess, _answer?.CurrentMessage);
        Assert.Equal(descriptionType, _removedUnder);
        Assert.Equal(Ids["ScheduleFailureLimit"], _removedId);
    }

    [Then("the descriptions it owns under each contained description type are removed")]
    public void ItsOwnedAreRemoved() =>
        Assert.Equal(
            Described().Select(type => (Type: type, Owner: Ids["ScheduleFailureLimit"])).ToList(),
            _ownedRemoved.OrderBy(removed => removed.Type, StringComparer.Ordinal).ToList());

    [Then("the evaluation removal fails with {string}")]
    public void TheRemovalFails(string reason)
    {
        Assert.True(_answer?.IsFailure);
        Assert.Contains(reason, Assert.IsAssignableFrom<Result>(_answer).CurrentMessage, StringComparison.Ordinal);
    }

    [Then("no description it owns was removed")]
    public void NoneOwnedRemoved() => Assert.Empty(_ownedRemoved);
}
