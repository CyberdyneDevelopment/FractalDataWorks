using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Documents.Records.Abstractions.Results;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Connections;
using Moq;
using Reqnroll;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Tests.DocumentLinks;

/// <summary>The steps of DataStoreItemLinkTargets.feature (FDW-8979): the real source over a mocked store provider that answers the stores and their tenants the scenario says.</summary>
[Binding]
internal sealed class DataStoreItemLinkTargetsSteps
{
    private static readonly Guid OrganizationTenant = new("11111111-0000-0000-0000-000000000003");
    private static readonly Guid OtherTenant = new("11111111-0000-0000-0000-000000000004");

    private readonly Dictionary<string, Guid> _ids = new(StringComparer.Ordinal);
    private readonly List<IDataStoreImplementationConfiguration> _stores = [];
    private readonly Dictionary<Guid, Guid> _tenants = [];
    private bool _readFails;
    private IGenericResult<bool>? _answer;

    [Given("a store {string} of the organization's tenant that holds the path {string} with the container {string}")]
    public void AStoreOfTheTenant(string store, string path, string container) => Add(store, path, container, OrganizationTenant);

    [Given("a store {string} of another tenant that holds the path {string} with the container {string}")]
    public void AStoreOfAnotherTenant(string store, string path, string container) => Add(store, path, container, OtherTenant);

    [Given("the read of the stores fails")]
    public void TheReadFails() => _readFails = true;

    [When("the link target {string} {string} is checked")]
    public async Task TheTargetIsChecked(string kind, string item)
    {
        var stores = new Mock<IDataStoreConfigurationProvider>();
        stores.Setup(s => s.Get(ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => _readFails
                ? GenericResult<IReadOnlyList<IDataStoreImplementationConfiguration>>.Failure(
                    DocumentRecordResultCodes.ByName("DocumentRecordCommandRefused"), ResultDetails.Create("command", "Get", "reason", "unreadable"))
                : GenericResult<IReadOnlyList<IDataStoreImplementationConfiguration>>.Success(_stores));
        stores.Setup(s => s.TenantsOf(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<Guid> ids, CancellationToken _) =>
                GenericResult<IReadOnlyDictionary<Guid, Guid>>.Success(ids.ToDictionary(id => id, id => _tenants[id])));

        _answer = await new DataStoreItemLinkTargetSource(stores.Object)
            .Exists(OrganizationTenant, Guid.CreateVersion7(), kind, IdOf(item), TestContext.Current.CancellationToken);
    }

    [Then("the target is there")]
    public void TheTargetIsThere()
    {
        _answer.ShouldNotBeNull().IsSuccess.ShouldBeTrue();
        _answer.Value.ShouldBeTrue();
    }

    [Then("the target is not there")]
    public void TheTargetIsNotThere()
    {
        _answer.ShouldNotBeNull().IsSuccess.ShouldBeTrue();
        _answer.Value.ShouldBeFalse();
    }

    [Then("the check fails with the stores' own failure")]
    public void TheCheckFails()
    {
        var answer = _answer.ShouldNotBeNull();
        answer.IsSuccess.ShouldBeFalse();
        answer.Code.ShouldBeSameAs(DocumentRecordResultCodes.ByName("DocumentRecordCommandRefused"));
    }

    [Then("the source answers the kinds {string} in any order")]
    public static void TheSourceAnswers(string kinds) =>
        new DataStoreItemLinkTargetSource(Mock.Of<IDataStoreConfigurationProvider>()).Kinds.ShouldBe(kinds.Split(", "), ignoreOrder: true);

    private Guid IdOf(string name)
    {
        if (!_ids.TryGetValue(name, out var id))
        {
            id = Guid.CreateVersion7();
            _ids[name] = id;
        }

        return id;
    }

    private void Add(string store, string path, string container, Guid tenant)
    {
        var configuration = new DataStoreImplementationConfiguration
        {
            Id = IdOf(store),
            Paths = [new DataPathConfiguration { Id = IdOf(path), Containers = [new DataContainerConfiguration { Id = IdOf(container) }] }],
        };
        _stores.Add(configuration);
        _tenants[configuration.Id] = tenant;
    }
}
