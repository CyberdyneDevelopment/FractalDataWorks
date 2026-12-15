using Fdw.Operations.Abstractions.Escalation;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Operations.Escalation;
using Fdw.Operations.Policies;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Reqnroll;

namespace Fdw.Operations.Tests.Steps;

/// <summary>The steps of AlertPolicyReads.feature (FDW-4874, FDW-9493): the real escalation service over a policy provider that holds the policies a scenario states.</summary>
[Binding]
internal sealed class AlertPolicyReadSteps
{
    private readonly Mock<IPolicyConfigurationProvider> _provider = new();
    private readonly Dictionary<string, IPolicyImplementationConfiguration> _policies = new(StringComparer.Ordinal);
    private IGenericResult<IReadOnlyList<IEscalationPolicy>>? _read;
    private IGenericResult<IEscalationPolicy>? _one;

    private EscalationService Service() => new(_provider.Object, NullLoggerFactory.Instance);

    private static IPolicyImplementationConfiguration Configuration(string name, string type, bool enabled) =>
        string.Equals(type, "Alert", StringComparison.Ordinal)
            ? new AlertPolicyConfiguration
            {
                Id = Guid.CreateVersion7(), Name = name, IsEnabled = enabled, ScheduleId = Guid.CreateVersion7(), MaxEscalationLevel = 1, CooldownMinutes = 15, MaxRetries = 2,
                RetryDelaySeconds = 60,
            }
            : new StopRunPolicyConfiguration { Id = Guid.CreateVersion7(), Name = name };

    [Given("these policies:")]
    public void ThesePolicies(Table table)
    {
        foreach (var row in table.Rows)
        {
            _policies[row["name"]] = Configuration(row["name"], row["type"], string.Equals(row["enabled"], "yes", StringComparison.Ordinal));
        }

        IReadOnlyList<IPolicyImplementationConfiguration> headers = [.. _policies.Values];
        _provider
            .Setup(p => p.Get(ConfigurationLevels.WholeAggregate, It.Is<ConfigurationReadOptions>(o => !o.FillsMembers), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyList<IPolicyImplementationConfiguration>>.Success(headers));
        foreach (var policy in _policies.Values)
        {
            _provider
                .Setup(p => p.Get(policy.Id, ConfigurationLevels.WholeAggregate, It.Is<ConfigurationReadOptions>(o => !o.FillsMembers), It.IsAny<CancellationToken>()))
                .ReturnsAsync(GenericResult<IPolicyImplementationConfiguration>.Success(policy));
        }
    }

    [When("every escalation policy is read")]
    public async Task EveryPolicyIsRead() => _read = await Service().GetAllPolicies(TestContext.Current.CancellationToken);

    [When("the enabled escalation policies are read")]
    public async Task TheEnabledPoliciesAreRead() => _read = await Service().GetEnabledPolicies(TestContext.Current.CancellationToken);

    [When("the escalation policy {string} is read by its Id")]
    public async Task ThePolicyIsReadByItsId(string name) => _one = await Service().GetPolicy(_policies[name].Id, TestContext.Current.CancellationToken);

    [Then("the policies read are:")]
    public void ThePoliciesReadAre(Table table)
    {
        var read = Assert.IsAssignableFrom<IGenericResult<IReadOnlyList<IEscalationPolicy>>>(_read);
        Assert.True(read.IsSuccess, read.CurrentMessage);
        Assert.Equal(
            table.Rows.Select(row => (row["name"], string.Equals(row["enabled"], "yes", StringComparison.Ordinal))),
            Assert.IsAssignableFrom<IReadOnlyList<IEscalationPolicy>>(read.Value).Select(policy => (policy.Name, policy.IsEnabled)));
    }

    [Then("{string} was read in full {int} time(s)")]
    public void WasReadInFull(string name, int times) =>
        _provider.Verify(
            p => p.Get(_policies[name].Id, ConfigurationLevels.WholeAggregate, It.Is<ConfigurationReadOptions>(o => !o.FillsMembers), It.IsAny<CancellationToken>()),
            Times.Exactly(times));

    [Then("the read is refused")]
    public void TheReadIsRefused() => Assert.True(Assert.IsAssignableFrom<IGenericResult<IEscalationPolicy>>(_one).IsFailure);
}
