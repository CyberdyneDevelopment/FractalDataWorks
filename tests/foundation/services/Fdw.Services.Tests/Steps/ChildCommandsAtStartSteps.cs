using System;
using System.Collections.Generic;
using Fdw.Configuration;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Data;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Tests.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Reqnroll;
using Shouldly;

namespace Fdw.Services.Tests.Steps;

/// <summary>
/// The steps of a domain's check as it attaches an implementation, and of the host's start check of the domains it declares (FDW-8295, FDW-8308,
/// FDW-8314): ChildCommandsAtStart.feature.
/// </summary>
[Binding]
internal sealed class ChildCommandsAtStartSteps
{
    private const string OrphanName = "Orphan";

    private readonly IConfigurationGatewayProvider _gateways = new Mock<IConfigurationGatewayProvider>().Object;
    private readonly List<IGenericResult> _attached = [];
    private IGenericResult<IReadOnlyList<string>>? _walk;
    private StartCheckDomainProvider<IDataSetImplementationConfiguration>? _dataSets;
    private Func<IGenericResult>? _attach;
    private Func<IGenericResult<IImplementationConfigurationProvider<IImplementationConfiguration>>>? _use;
    private IHost? _host;
    private Type? _declared;
    private IGenericResult<IHost>? _start;

    [When("the child lists of the Federated data set configuration are checked")]
    public void CheckFederated() => _walk = ConfigurationChildCommands.Check(typeof(FederatedDataSetConfiguration), "DataSet", FederatedDataSetConfiguration.ImplementationName, NullLogger.Instance);

    [Then("the check succeeds")]
    public void CheckSucceeds() => Walk.IsSuccess.ShouldBeTrue(Walk.CurrentMessage);

    [Then("the lists walked include {string}")]
    public void WalkedInclude(string list) => Walk.Value.ShouldNotBeNull().ShouldContain(list);

    [Given("a data set domain")]
    public void DataSetDomain() => _dataSets = new StartCheckDomainProvider<IDataSetImplementationConfiguration>(_gateways);

    [When("it attaches the Federated and Graph data set providers")]
    public void AttachDataSets()
    {
        var domain = _dataSets ?? throw new InvalidOperationException("The scenario attaches before a Given step makes the data set domain.");
        _attached.Add(domain.Register(FederatedDataSetConfiguration.ImplementationName, Federated()));
        _attached.Add(domain.Register(GraphDataSetConfiguration.ImplementationName, new GraphDataSetConfigurationProvider(
            NullLogger<GraphDataSetConfigurationProvider>.Instance, _gateways, "PlatformConfiguration", "data", nameof(GraphDataSetConfiguration))));
    }

    [Given("a domain whose implementation has a child list with no save command")]
    public void OrphanDomain()
    {
        var domain = new StartCheckDomainProvider<IImplementationConfiguration>(_gateways);
        _attach = () => domain.Register(OrphanName, new OrphanListConfigurationProvider(_gateways));
        _use = () => domain.Implementation(OrphanName);
    }

    [Given("a domain whose implementation's configuration type has no mapper")]
    public void UnmappedDomain()
    {
        var domain = new StartCheckDomainProvider<ITestRootImplementationConfiguration>(_gateways);
        _attach = () => domain.Register("Unmapped", new RecursiveCascadeSaveTests.TestUnmappedRootImplementationProvider(_gateways));
    }

    [Given("a domain whose record lists a field that its implementation declares init-only")]
    public void InitOnlyListFieldDomain()
    {
        var domain = new InitOnlyListDomainProvider(_gateways);
        _attach = () => domain.Register("InitOnlyList", new InitOnlyListConfigurationProvider(_gateways));
    }

    [Given("a domain whose record has an init-only property")]
    public void InitOnlyDomainRecordDomain()
    {
        var domain = new InitOnlyDomainRecordProvider(_gateways);
        _attach = () => domain.Register("InitOnlyList", new InitOnlyListConfigurationProvider(_gateways));
    }

    [Given("a domain attaching a stand-in provider that states no configuration type")]
    public void StandInDomain()
    {
        var domain = new StartCheckDomainProvider<IImplementationConfiguration>(_gateways);
        _attach = () => domain.Register("StandIn", new Mock<IConfigurationWriteParticipant<IImplementationConfiguration>>().Object);
    }

    [When("it attaches that implementation's provider")]
    public void Attach() => _attached.Add((_attach ?? throw new InvalidOperationException("The scenario attaches before a Given step makes the domain."))());

    [Then("every attachment succeeds")]
    public void EverySucceeds()
    {
        _attached.ShouldNotBeEmpty("The scenario checks attachments before it made any.");
        _attached.ShouldAllBe(result => result.IsSuccess);
    }

    [Then("the attachment fails with the code {word}")]
    public void FailsWith(string code)
    {
        Last.IsFailure.ShouldBeTrue();
        Last.Messages[^1].Code.ShouldBe(code);
    }

    [Then("the refusal states {string}")]
    public void States(string text) => Last.CurrentMessage.ShouldNotBeNull().ShouldContain(text, Case.Sensitive);

    [Then("a use of the implementation answers SERVICES-60005, not that nothing is registered")]
    public void UseAnswersRefusal()
    {
        var used = (_use ?? throw new InvalidOperationException("The scenario uses the implementation before a Given step makes the domain."))();
        used.IsFailure.ShouldBeTrue();
        used.Messages[^1].Code.ShouldBe("SERVICES-60005");
    }

    [Given("a host whose domain provider attaches an implementation with a child list that has no save command")]
    public void HostWithOrphan() => Host<StartCheckDomainProvider<IImplementationConfiguration>>(services => services.AddSingleton(_ =>
    {
        var domain = new StartCheckDomainProvider<IImplementationConfiguration>(_gateways);
        domain.Register(OrphanName, new OrphanListConfigurationProvider(_gateways));
        return domain;
    }));

    [Given("a host whose domain provider needs a service the host does not register")]
    public void HostWithUnbuildable() => Host<StartCheckDomainProvider<IImplementationConfiguration>>(services => services.AddSingleton(sp =>
        new StartCheckDomainProvider<IImplementationConfiguration>(sp.GetRequiredService<IConfigurationGatewayProvider>())));

    [Given("a host that declares a domain provider it does not register")]
    public void HostWithoutRegistration() => Host<StartCheckDomainProvider<IImplementationConfiguration>>(_ => { });

    [Given("a host whose domain provider attaches the Federated data set provider")]
    public void HostWithFederated() => Host<StartCheckDomainProvider<IDataSetImplementationConfiguration>>(services => services.AddSingleton(_ =>
    {
        var domain = new StartCheckDomainProvider<IDataSetImplementationConfiguration>(_gateways);
        domain.Register(FederatedDataSetConfiguration.ImplementationName, Federated());
        return domain;
    }));

    [When("the host's declared domain providers are checked at start")]
    public void CheckAtStart() => _start = DomainAttachments.Check(
        _host ?? throw new InvalidOperationException("The scenario checks the start before a Given step makes the host."),
        NullLoggerFactory.Instance,
        [_declared ?? throw new InvalidOperationException("The scenario checks the start before a Given step declares a domain provider.")],
        "StartCheckTypes");

    [Then("the start fails with the code {word}")]
    public void StartFailsWith(string code)
    {
        Start.IsFailure.ShouldBeTrue();
        Start.Messages[^1].Code.ShouldBe(code);
    }

    [Then("the start refusal states {string}")]
    public void StartStates(string text) => Start.CurrentMessage.ShouldNotBeNull().ShouldContain(text, Case.Sensitive);

    [Then("the start succeeds")]
    public void StartSucceeds() => Start.IsSuccess.ShouldBeTrue(Start.CurrentMessage);

    // A built host over the registrations given, which declares TDomain as the domain provider its collection builds at start.
    private void Host<TDomain>(Action<IServiceCollection> register)
        where TDomain : class
    {
        var services = new ServiceCollection();
        register(services);
        var host = new Mock<IHost>();
        host.SetupGet(built => built.Services).Returns(services.BuildServiceProvider());
        _host = host.Object;
        _declared = typeof(TDomain);
    }

    private FederatedDataSetConfigurationProvider Federated() => new(
        NullLogger<FederatedDataSetConfigurationProvider>.Instance, _gateways, "PlatformConfiguration", "data", nameof(FederatedDataSetConfiguration));

    private IGenericResult<IReadOnlyList<string>> Walk => _walk ?? throw new InvalidOperationException("The scenario reads the walk before it checked one.");

    private IGenericResult<IHost> Start => _start ?? throw new InvalidOperationException("The scenario reads the start before it checked one.");

    private IGenericResult Last => _attached.Count > 0 ? _attached[^1] : throw new InvalidOperationException("The scenario reads an attachment before it made one.");
}
