using System.Security.Claims;
using Fdw.Claims.Abstractions;
using Fdw.Commands.Data.Abstractions;
using Fdw.Configuration;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Descriptions;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Pipelines.Endpoints;
using Fdw.Services.Pipelines.Webhooks;
using Fdw.Tests.Shared;
using FastEndpoints;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Web.Api.Tests.Endpoints.Pipelines;

/// <summary>Whoever has a webhook's secret starts its pipeline with its stored run roles, so only somebody who holds those roles gets a new one (FDW-11056).</summary>
[Trait("Category", "Security")]
public sealed class WebhookNewSecretRightsTests
{
    private const string Name = "Orders-arrived";
    private const string StoredRole = "finance-runner";

    private static readonly Guid Tenant = Guid.Parse("11056000-0000-0000-0000-0000000000a1");
    private static readonly Guid Trigger = Guid.Parse("11056000-0000-0000-0000-000000000002");

    private readonly List<IWebhookTriggerImplementationConfiguration> _saved = [];

    internal IReadOnlyList<IWebhookTriggerImplementationConfiguration> Saved => _saved;

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ACallerWithoutTheStoredRunRolesGetsNoNewSecret()
    {
        var status = await NewSecret("etl-runner", StoredRole);

        _saved.Select(saved => saved.Name).ShouldBeEmpty("a new secret was saved for");
        status.ShouldBe(403);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ACallerWithTheStoredRunRolesGetsANewSecret()
    {
        var status = await NewSecret(StoredRole, StoredRole);

        status.ShouldBe(200);
        _saved.ShouldHaveSingleItem().Name.ShouldBe(Name);
    }

    internal async Task<int> NewSecret(string role, string storedRole)
    {
        var grants = new Mock<IRoleGrants>();
        grants.Setup(r => r.Get(It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyCollection<string>>.Success(["pipelines:execute"]));
        var caller = new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim(ClaimDefinitions.sub.Name, Guid.NewGuid().ToString()),
                new Claim(ClaimDefinitions.tenantId.Name, Tenant.ToString()),
                new Claim(ClaimDefinitions.roles.Name, role),
            ],
            "Test"));
        var endpoint = Factory.Create<Endpoint>(
            context =>
            {
                context.User = caller;
                context.AddTestServices(services => services.AddLogging());
            },
            Triggers(storedRole),
            Mock.Of<IPipelineConfigurationProvider>(),
            grants.Object);

        await endpoint.HandleAsync(new WebhookNameRequest { Name = Name }, TestContext.Current.CancellationToken);

        return endpoint.HttpContext.Response.StatusCode;
    }

    // The real provider over one stored trigger; what is saved is recorded.
    private WebhookTriggerConfigurationProvider Triggers(string storedRole)
    {
        var rows = TenantRows<DomainConfiguration>.ActingIn(
            Tenant, "WebhookTrigger", (new DomainConfiguration { Id = Trigger, Name = Name, Domain = "WebhookTrigger", Implementation = "Webhook" }, Tenant));

        var writer = new Mock<IDescriptionWriter>();
        writer.Setup(w => w.Describe(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult.Success());
        var queries = new Mock<IDescriptionQueries>();
        queries.Setup(q => q.OwnTexts(It.IsAny<string>(), It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyDictionary<Guid, string>>.Success(new Dictionary<Guid, string>()));

        var implementation = new Mock<IConfigurationWriteParticipant<IWebhookTriggerImplementationConfiguration>>();
        implementation.SetupGet(p => p.ConfigurationType).Returns(typeof(WebhookTriggerConfiguration));
        implementation.Setup(p => p.Get(It.IsAny<Guid>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => GenericResult<IWebhookTriggerImplementationConfiguration>.Success(Stored(storedRole)));
        implementation.Setup(p => p.Save(
                It.IsAny<IWebhookTriggerImplementationConfiguration>(), It.IsAny<IDataContainer>(), It.IsAny<IReadOnlyDictionary<string, object?>>(),
                It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .Callback((IWebhookTriggerImplementationConfiguration record, IDataContainer _, IReadOnlyDictionary<string, object?> _, ConfigurationWriteScope _, CancellationToken _) => _saved.Add(record))
            .ReturnsAsync(GenericResult<ConfigurationWriteResult>.Success(new ConfigurationWriteResult([], null)));

        var provider = new WebhookTriggerConfigurationProvider(
            NullLogger<WebhookTriggerConfigurationProvider>.Instance, rows.Gateways, TenantRows<DomainConfiguration>.Store, TenantRows<DomainConfiguration>.Schema, "WebhookTrigger",
            writer.Object, queries.Object);
        var registered = provider.Register("Webhook", implementation.Object);
        registered.IsSuccess.ShouldBeTrue(registered.CurrentMessage);
        return provider;
    }

    private static WebhookTriggerConfiguration Stored(string storedRole)
    {
        var stored = new WebhookTriggerConfiguration
        {
            Id = Trigger,
            Name = Name,
            Domain = "WebhookTrigger",
            Implementation = "Webhook",
            PipelineId = Guid.Parse("11056000-0000-0000-0000-0000000000b1"),
            PipelineName = "Orders",
            IsEnabled = true,
            TenantId = Tenant,
            SecretHash = "stored-hash",
            SecretPrefix = "stored",
            SecretCreatedAt = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero),
        };
        stored.ReplaceRunRoles([storedRole]);
        return stored;
    }

    /// <summary>The endpoint as a host closes it.</summary>
    public sealed class Endpoint(WebhookTriggerConfigurationProvider provider, IPipelineConfigurationProvider pipelines, IRoleGrants grants)
        : NewWebhookSecretEndpointBase(NullLogger<NewWebhookSecretEndpointBase>.Instance, provider, pipelines, grants);
}
