using Fdw.Operations.Abstractions.Policies;
using Fdw.Operations.Policies;
using Fdw.Results;
using Fdw.Results.Abstractions;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Fdw.Tests.Shared;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Reqnroll;

namespace Fdw.Operations.Tests.Steps;

/// <summary>The steps of AlertPolicyChannels.feature (FDW-10864): the real policy provider over the rows a save reads, held in memory.</summary>
[Binding]
internal sealed class AlertPolicyChannelSteps
{
    private static readonly Dictionary<string, Guid> Tenants = new(StringComparer.Ordinal)
    {
        ["our tenant"] = Guid.Parse("11111111-1111-1111-1111-111111111111"),
        ["another tenant"] = Guid.Parse("11111111-1111-1111-1111-111111111112"),
        ["the global tenant"] = PlatformTenants.GlobalTenant,
        ["the default tenant"] = PlatformTenants.DefaultTenant,
    };

    private readonly NotificationChannelRows _rows = new();
    private readonly Mock<IDescriptionWriter> _writer = new();
    private IGenericResult? _saved;

    [Given("the stored channel {string} of {string}")]
    public void TheStoredChannel(string channel, string tenant) => _rows.Channel(channel, Tenants[tenant]);

    [When("an Alert policy of {string} is saved with levels on the channels {string}")]
    public Task AnAlertPolicyIsSaved(string tenant, string channels)
        => Save(tenant, new AlertPolicyConfiguration
        {
            Id = Guid.NewGuid(), Name = "Ops",
            Levels = [.. channels.Split(", ").Select((channel, at) => new AlertPolicyLevelConfiguration
            {
                Id = Guid.NewGuid(), Name = $"Level{at + 1}", Level = at + 1, DelayMinutes = 0, NotificationChannel = channel, Severity = "Info",
            })],
        });

    [When("a policy of {string} that has no level is saved")]
    public Task APolicyWithoutALevelIsSaved(string tenant) => Save(tenant, new StopRunPolicyConfiguration { Id = Guid.NewGuid(), Name = "Stop" });

    [Then("the Alert policy is taken")]
    public void ThePolicyIsTaken()
    {
        var saved = Assert.IsAssignableFrom<IGenericResult>(_saved);
        Assert.True(saved.IsSuccess, saved.CurrentMessage);
    }

    [Then("the Alert policy is refused with {string}, saying {string}, and is not described")]
    public void ThePolicyIsRefused(string code, string words)
    {
        var saved = Assert.IsAssignableFrom<IGenericResult>(_saved);
        Assert.True(saved.IsFailure);
        Assert.Equal(code, Assert.IsAssignableFrom<IResultCode>(saved.Code).Name);
        Assert.Contains(words, saved.CurrentMessage ?? string.Empty, StringComparison.Ordinal);
        _writer.VerifyNoOtherCalls();
    }

    private async Task Save(string tenant, IPolicyImplementationConfiguration policy)
    {
        _rows.Holder(policy.Id, Tenants[tenant]);
        _writer
            .Setup(w => w.Describe(
                "Policy", "Text", policy.Id, policy.Name, It.IsAny<string?>(), It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult.Success());
        await using var unit = await _rows.Unit(TestContext.Current.CancellationToken);
        _saved = await new PolicyConfigurationProvider(
            NullLogger<PolicyConfigurationProvider>.Instance, new Mock<IConfigurationGatewayProvider>(MockBehavior.Strict).Object, "PlatformConfiguration", "workflow", "Policy",
            _writer.Object, new Mock<IDescriptionReader>().Object, new Mock<IDescriptionQueries>().Object).Written(policy, unit, TestContext.Current.CancellationToken);
    }
}
