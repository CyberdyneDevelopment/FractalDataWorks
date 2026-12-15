using Fdw.Data.Abstractions.Mappers.PocoMappers;
using Fdw.Messages;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Operations.Policies;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Reqnroll;

namespace Fdw.Operations.Tests.Steps;

/// <summary>
/// The steps of PolicyDescriptions.feature (FDW-7205, FDW-9493): the real policy provider over a description writer and reader that stand in strictly;
/// <c>DescriptionServiceTests</c> covers what they do.
/// </summary>
[Binding]
internal sealed class PolicyDescriptionSteps
{
    private static readonly Dictionary<string, Guid> Ids = new(StringComparer.Ordinal)
    {
        ["DevFailureAlerts"] = Guid.Parse("00000000-0000-0000-0000-0000000007d1"),
        ["other"] = Guid.Parse("00000000-0000-0000-0000-0000000007d2"),
    };

    private readonly Mock<IDescriptionWriter> _writer = new(MockBehavior.Strict);
    private readonly Mock<IDescriptionReader> _reader = new(MockBehavior.Strict);
    private readonly Mock<IDescriptionQueries> _queries = new(MockBehavior.Strict);
    private readonly Dictionary<string, string> _stored = new(StringComparer.Ordinal);
    private readonly List<IPolicyImplementationConfiguration> _read = [];
    private IGenericResult? _answer;
    private IGenericMessage? _describeFails;
    private IGenericMessage? _fillFails;
    private string? _described;
    private string? _describedUnder;
    private Guid? _describedId;
    private CancellationToken _handed;
    private CancellationToken _cancelled;
    private string? _removedUnder;
    private Guid? _removedId;
    private string? _expected;
    private Guid? _expectedRemoved;

    private PolicyConfigurationProvider Provider() =>
        new(
            NullLogger<PolicyConfigurationProvider>.Instance, new Mock<IConfigurationGatewayProvider>(MockBehavior.Strict).Object, "PlatformConfiguration", "workflow", "Policy",
            _writer.Object, _reader.Object, _queries.Object);

    private static AlertPolicyConfiguration Record(string name, string? text = null) => new() { Id = Ids[name], Name = name, Description = text };

    [Given("describing fails with {string}")]
    public void DescribingFails(string reason) => _describeFails = new GenericMessage(reason);

    [Given("the description of {string} is {string}")]
    public void TheDescriptionIs(string name, string text) => _stored[name] = text;

    [Given("filling fails with {string}")]
    public void FillingFails(string reason) => _fillFails = new GenericMessage(reason);

    [When("the policy {string} is saved with the description {string}")]
    public Task SavedWithText(string name, string text) => Save(name, text);

    [When("the policy {string} is saved with the description none")]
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
            .ReturnsAsync(_describeFails is { } reason ? GenericResult.Failure(reason) : GenericResult.Success());
        _answer = await Provider().Written(Record(name, text), null!, TestContext.Current.CancellationToken);
        _expected = text;
    }

    [When("the policies {string} are read")]
    public Task TheyAreRead(string names) => Read(names, TestContext.Current.CancellationToken);

    [When("the policies {string} are read with a cancelled token")]
    public async Task TheyAreReadCancelled(string names)
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        _cancelled = cancelled.Token;
        await Read(names, cancelled.Token);
    }

    private async Task Read(string names, CancellationToken cancellationToken)
    {
        _read.AddRange(names.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(name => Record(name)));
        _reader
            .Setup(r => r.Fill(
                It.IsAny<string>(), "Text", It.IsAny<IReadOnlyList<IPolicyImplementationConfiguration>>(), It.IsAny<Func<IPolicyImplementationConfiguration, Guid>>(),
                It.IsAny<Action<IPolicyImplementationConfiguration, string>>(), It.IsAny<CancellationToken>()))
            .Callback<string, string, IReadOnlyList<IPolicyImplementationConfiguration>, Func<IPolicyImplementationConfiguration, Guid>, Action<IPolicyImplementationConfiguration, string>, CancellationToken>(
                (type, _, found, idOf, fill, token) =>
                {
                    _describedUnder = type;
                    _handed = token;
                    foreach (var policy in found)
                    {
                        var name = Ids.Single(pair => pair.Value == idOf(policy)).Key;
                        if (_stored.TryGetValue(name, out var text))
                        {
                            fill(policy, text);
                        }
                    }
                })
            .ReturnsAsync(_fillFails is { } reason ? GenericResult.Failure(reason) : GenericResult.Success());
        _answer = await Provider().Read(_read, null, cancellationToken);
    }

    [When("the references of the policy {string} are removed")]
    public async Task TheReferencesAreRemoved(string name)
    {
        _writer
            .Setup(w => w.DeleteAbout(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .Callback<string, Guid, ConfigurationWriteScope, CancellationToken>((type, id, _, _) =>
            {
                _removedUnder = type;
                _removedId = id;
            })
            .ReturnsAsync(GenericResult.Success());
        _answer = await Provider().RemoveReferences(Ids[name], null!, TestContext.Current.CancellationToken);
        _expectedRemoved = Ids[name];
    }

    [Then("the policy provider observes writes and reads and removes references")]
    public void TheProviderObserves()
    {
        var provider = Provider();
        Assert.IsAssignableFrom<IConfigurationWriteObserver<IPolicyImplementationConfiguration>>(provider);
        Assert.IsAssignableFrom<IConfigurationReadObserver<IPolicyImplementationConfiguration>>(provider);
        Assert.IsAssignableFrom<IReferencedConfigurationProvider<IPolicyImplementationConfiguration>>(provider);
    }

    [Then("the policy provider searches the field {string} and the descriptions under {string}")]
    public void TheProviderSearches(string field, string descriptionType)
    {
        var search = Assert.IsAssignableFrom<IConfigurationListSearch>(Provider());
        Assert.Equal([field], search.SearchedFields);
        Assert.Equal(descriptionType, search.DescriptionType);
        Assert.Empty(search.ContainedDescriptionTypes);
        Assert.Same(_queries.Object, search.Descriptions);
    }

    [Then("the mapper of {string} has no property {string}")]
    public static void TheMapperHasNoProperty(string configuration, string property)
    {
        var mapper = PocoMapperCollection.ByName(configuration);
        Assert.NotSame(PocoMapperCollection.NotFound, mapper);
        Assert.DoesNotContain(property, mapper.GetPropertyNames());
    }

    [Then("it is described under {string} with that text")]
    public void ItIsDescribedUnder(string type)
    {
        Assert.True(Assert.IsAssignableFrom<IGenericResult>(_answer).IsSuccess, _answer?.CurrentMessage);
        Assert.Equal(type, _describedUnder);
        Assert.Equal(Ids["DevFailureAlerts"], _describedId);
        Assert.Equal(_expected, _described);
    }

    [Then("the save fails with {string}")]
    [Then("the read fails with {string}")]
    public void ItFailsWith(string reason)
    {
        var answer = Assert.IsAssignableFrom<IGenericResult>(_answer);
        Assert.True(answer.IsFailure);
        Assert.Contains(reason, answer.CurrentMessage ?? string.Empty, StringComparison.Ordinal);
    }

    [Then("{string} carries {string}")]
    public void Carries(string name, string text)
    {
        Assert.True(Assert.IsAssignableFrom<IGenericResult>(_answer).IsSuccess, _answer?.CurrentMessage);
        Assert.Equal(text, _read.Single(policy => policy.Id == Ids[name]).Description);
    }

    [Then("{string} carries no description")]
    public void CarriesNone(string name) => Assert.Null(_read.Single(policy => policy.Id == Ids[name]).Description);

    [Then("the fill was handed that token")]
    public void TheFillWasHandedThatToken() => Assert.Equal(_cancelled, _handed);

    [Then("its descriptions under {string} are removed")]
    public void ItsDescriptionsAreRemoved(string type)
    {
        Assert.True(Assert.IsAssignableFrom<IGenericResult>(_answer).IsSuccess, _answer?.CurrentMessage);
        Assert.Equal(type, _removedUnder);
        Assert.Equal(_expectedRemoved, _removedId);
    }
}
