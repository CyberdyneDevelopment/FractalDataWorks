using System.Linq;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Moq;
using Reqnroll;
using Shouldly;

namespace Fdw.Services.Users.Tests.Steps;

/// <summary>
/// The steps of UserAudienceColumn.feature (FDW-8366): the users domain's own initialization, on a host whose store declares what the
/// scenario says.
/// </summary>
[Binding]
internal sealed class UserAudienceColumnSteps
{
    private const string UsersTable = "UsersConfiguration";
    private const string AudienceColumn = "AudienceTenantId";

    private IGenericResult<IConfigurationGateway> _store = GenericResult<IConfigurationGateway>.Success(null!);
    private IGenericResult<IHost>? _initialized;

    [Given("a host whose store declares the users table without the audience column")]
    public void GivenTheTableWithoutTheColumn() => _store = Declaring(UsersTable, "Id", "Username");

    [Given("a host whose store declares the users table with the audience column")]
    public void GivenTheTableWithTheColumn() => _store = Declaring(UsersTable, "Id", "Username", AudienceColumn);

    [Given("a host whose store declares no users table")]
    public void GivenNoTable() => _store = Declaring("ServerSetting", "Id");

    [Given("a host whose store cannot be reached")]
    public void GivenAnUnreachableStore()
        => _store = GenericResult<IConfigurationGateway>.Failure(new GenericMessage("the store is not declared"));

    [Given("a host whose store is answered with nothing")]
    public void GivenAnUnansweredStore() => _store = GenericResult<IConfigurationGateway>.Success(null!);

    [When("the users domain is initialized")]
    public void WhenInitialized()
    {
        var gateways = new Mock<IConfigurationGatewayProvider>();
        gateways.Setup(g => g.Get(UserServiceTypes.ConfigurationConnection)).Returns(_store);
        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddSingleton(gateways.Object);
        using var host = builder.Build();
        _initialized = new DefaultUserServiceType().Initialize(host, null);
    }

    [Then("the host starts")]
    public void ThenItStarts() => _initialized.ShouldNotBeNull().IsSuccess.ShouldBeTrue(_initialized.CurrentMessage);

    [Then("the host does not start")]
    public void ThenItDoesNotStart() => _initialized.ShouldNotBeNull().IsFailure.ShouldBeTrue();

    [Then("the host does not start, with the code {string}")]
    public void ThenItDoesNotStartWith(string code)
    {
        ThenItDoesNotStart();
        _initialized!.Messages.Select(message => message.Code).ShouldContain(code);
    }

    [Then("the reason states the store, the users table and the audience column")]
    public void ThenTheReasonStatesAllThree()
    {
        var reason = string.Join("; ", _initialized.ShouldNotBeNull().Messages.Select(message => message.Message));
        reason.ShouldContain(UserServiceTypes.ConfigurationConnection);
        reason.ShouldContain("usr." + UsersTable);
        reason.ShouldContain(AudienceColumn);
    }

    private static IGenericResult<IConfigurationGateway> Declaring(string container, params string[] columns)
    {
        var schema = new Mock<IContainerSchema>();
        schema.SetupGet(s => s.Fields).Returns([.. columns.Select(column => Mock.Of<IField>(field => field.Name == column))]);
        var table = new Mock<IDataContainer>();
        table.SetupGet(c => c.Name).Returns(container);
        table.SetupGet(c => c.Schema).Returns(schema.Object);
        var path = new Mock<IDataNodePath>();
        path.SetupGet(p => p.Name).Returns("usr");
        path.SetupGet(p => p.Containers).Returns([table.Object]);
        var store = new Mock<IDataStore>();
        store.SetupGet(s => s.Name).Returns(UserServiceTypes.ConfigurationConnection);
        store.SetupGet(s => s.Paths).Returns([path.Object]);
        var gateway = new Mock<IConfigurationGateway>();
        gateway.SetupGet(g => g.DataStores).Returns([store.Object]);
        return GenericResult<IConfigurationGateway>.Success(gateway.Object);
    }
}
