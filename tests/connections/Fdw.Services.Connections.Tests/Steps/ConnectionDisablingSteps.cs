using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Multitenancy.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Reqnroll;
using Xunit;

namespace Fdw.Services.Connections.Tests.Steps;

/// <summary>The steps of ConnectionDisabling.feature (FDW-3951, FDW-9493): <see cref="ConnectionDisabler"/> over connection states and tenants that record what they were asked.</summary>
[Binding]
internal sealed class ConnectionDisablingSteps
{
    private static readonly Guid ConnectionId = Guid.Parse("66666666-6666-6666-6666-666666666666");
    private static readonly Guid TenantId = Guid.Parse("77777777-7777-7777-7777-777777777777");
    private const string Reason = "3 failures in 10 minutes";

    private readonly List<(Guid Connection, Guid Tenant, bool MayReachOthers, string Reason, string Author)> _disabled = [];
    private readonly Mock<IConnectionDisabledStates> _states = new();
    private readonly Mock<ITenant> _tenant = new();
    private readonly Mock<ITenantProvider> _tenants = new();
    private ConnectionDisablingOption? _option;
    private bool _writeRefused;
    private bool _tenantUnreadable;
    private bool _writeCancelled;
    private bool _tenantReadCancelled;
    private Result? _result;

    public ConnectionDisablingSteps()
    {
        _states
            .Setup(s => s.Disable(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback((Guid connection, Guid tenant, bool others, string reason, string author, CancellationToken _) => _disabled.Add((connection, tenant, others, reason, author)))
            .ReturnsAsync((Guid connection, Guid _, bool _, string _, string _, CancellationToken _) => _writeCancelled ? Cancels.Of<ConnectionDisabledRecord>() : _writeRefused
                ? Failure.From(new Fdw.Messages.GenericMessage("write refused"))
                : Result<ConnectionDisabledRecord>.Succeeded(new ConnectionDisabledRecord(connection, DateTimeOffset.UnixEpoch, "x", "y")));
        _tenants
            .Setup(p => p.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => _tenantReadCancelled ? Cancels.Of<ITenant>() : _tenantUnreadable
                ? Failure.From(new Fdw.Messages.GenericMessage("tenant store down"))
                : Result<ITenant>.Succeeded(_tenant.Object));
    }

    // A platform whose declared default lets a global tenant's rule disable another tenant's connection.
    private sealed class AllowingOption : ConnectionDisablingOption
    {
        public override IReadOnlyDictionary<string, object> DeclaredDefaults { get; } = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            [GlobalRulesMayDisableOtherTenantsConnections] = true,
        };
    }

    private (Guid Connection, Guid Tenant, bool MayReachOthers, string Reason, string Author) Disabled() => Assert.Single(_disabled);

    private async Task Fire(string kind, IReadOnlyDictionary<string, object?> values, string reason) =>
        _result = await new ConnectionDisabler(_states.Object, _tenants.Object, Assert.IsAssignableFrom<ConnectionDisablingOption>(_option), NullLogger<ConnectionDisabler>.Instance)
            .Disable(
                new PolicyFiring<IEvaluationSubject>(new StatedKindSubject(kind, "SalesDb", ConnectionId, TenantId), "SalesDbFailures", 2, values, reason),
                TestContext.Current.CancellationToken);

    [Given("the platform's default connection disabling")]
    public void TheDefaultOption() => _option = new ConnectionDisablingOption();

    [Given("a platform that lets a global tenant's rule disable other tenants' connections")]
    public void TheAllowingOption() => _option = new AllowingOption();

    [Given("the rule's tenant is the global tenant")]
    public void TheTenantIsGlobal() => _tenant.SetupGet(t => t.IsGlobal).Returns(true);

    [Given("the rule's tenant is not the global tenant")]
    public void TheTenantIsNotGlobal() => _tenant.SetupGet(t => t.IsGlobal).Returns(false);

    [Given("the rule's tenant cannot be read")]
    public void TheTenantCannotBeRead() => _tenantUnreadable = true;

    [Given("the connection states refuse the write")]
    public void TheStatesRefuse() => _writeRefused = true;

    [Given("the write of the connection state is cancelled")]
    public void TheWriteIsCancelled() => _writeCancelled = true;

    [Given("the read of the rule's tenant is cancelled")]
    public void TheTenantReadIsCancelled() => _tenantReadCancelled = true;

    [When("the rule {string} {int} fires on a {string} because {string}")]
    public Task TheRuleFires(string evaluation, int rule, string kind, string reason)
    {
        Assert.Equal(("SalesDbFailures", 2), (evaluation, rule));
        return Fire(kind, new Dictionary<string, object?>(StringComparer.Ordinal), reason);
    }

    [When("the rule {string} {int} fires on a {string} whose values state the failed connection {string}")]
    public Task TheRuleFiresWithAConnection(string evaluation, int rule, string kind, string connection)
    {
        Assert.Equal(("SalesDbFailures", 2), (evaluation, rule));
        return Fire(kind, new Dictionary<string, object?>(StringComparer.Ordinal) { [FailedConnectionValue.Name] = connection }, Reason);
    }

    [When("the rule {string} {int} fires on a {string} whose values state no failed connection")]
    public Task TheRuleFiresWithNoConnection(string evaluation, int rule, string kind)
    {
        Assert.Equal(("SalesDbFailures", 2), (evaluation, rule));
        return Fire(kind, new Dictionary<string, object?>(StringComparer.Ordinal), Reason);
    }

    [Then("the connection {string} is disabled with the reason {string} by {string}")]
    public void TheConnectionIsDisabled(string connection, string reason, string author)
    {
        Assert.True(Assert.IsAssignableFrom<Result>(_result).IsSuccess, _result?.CurrentMessage);
        Assert.Equal((Guid.Parse(connection), TenantId, reason, author), (Disabled().Connection, Disabled().Tenant, Disabled().Reason, Disabled().Author));
    }

    [Then("other tenants' connections may be reached")]
    public void OthersMayBeReached() => Assert.True(Disabled().MayReachOthers);

    [Then("other tenants' connections may not be reached")]
    public void OthersMayNotBeReached() => Assert.False(Disabled().MayReachOthers);

    [Then("the rule's tenant is not looked up")]
    public void TheTenantIsNotLookedUp() => _tenants.Verify(p => p.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);

    [Then("the policy fails")]
    public void ThePolicyFails() => Assert.True(Assert.IsAssignableFrom<Result>(_result).IsFailure);

    [Then("the policy fails, and nothing is disabled")]
    public void ThePolicyFailsAndNothingIsDisabled()
    {
        ThePolicyFails();
        Assert.Empty(_disabled);
    }

    [Then("the policy is cancelled")]
    public void ThePolicyIsCancelled() => Cancels.ShouldBeTheCancel(Assert.IsAssignableFrom<Result>(_result));

    [Then("the policy is cancelled, and nothing is disabled")]
    public void ThePolicyIsCancelledAndNothingIsDisabled()
    {
        ThePolicyIsCancelled();
        Assert.Empty(_disabled);
    }
}
