using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Context;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authentication.Abstractions.Steps;
using Fdw.Services.Authentication.Flow;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Multitenancy.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Authentication.Tests.Flow;

/// <summary>
/// Tests that sign-in admission decides from the methods a federated step's authority permits, read when asked (FDW-4697): the step declares none of its own and keeps nothing, so
/// the methods cannot come from a field a login left behind.
/// </summary>
[Trait("Category", "Security")]
public sealed class AuthorityAssertingStepAdmissionTests
{
    private sealed class FederatedStep(Func<Result<IReadOnlyList<string>>> authority) : IAuthorityAssertingAuthenticationStep
    {
        public string Name => "Federated";

        public IReadOnlyList<IContextElement> Requires => [];

        public IReadOnlyList<IContextElement> Contributes => [ContextElements.Subject];

        public IReadOnlyList<string> AuthenticationMethods => [];

        public Task<Result<IReadOnlyList<string>>> ProvableMethods(CancellationToken cancellationToken = default) => Task.FromResult(authority());

        public Task<Result<StepOutcome>> Execute(AuthenticationContext context, ITenantProvider tenants, ITenantAccess access, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private static Result<IReadOnlyList<string>> Permits(params string[] methods) => Result<IReadOnlyList<string>>.Succeeded(methods);

    private sealed class Proving(params string[] methods) : IAuthenticationStep
    {
        public string Name => "Proving";

        public IReadOnlyList<IContextElement> Requires => [];

        public IReadOnlyList<IContextElement> Contributes => [ContextElements.Subject];

        public IReadOnlyList<string> AuthenticationMethods => methods;

        public Task<Result<StepOutcome>> Execute(AuthenticationContext context, ITenantProvider tenants, ITenantAccess access, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private static SignInMethodAdmission Admission(IAuthorityAssertingAuthenticationStep step, IAuthenticationStep? alongside = null)
    {
        var flow = new AuthenticationFlow
        {
            Name = "federated-flow",
            Steps = alongside is null ? FlowSteps.Named("federated") : FlowSteps.Named("federated", "alongside"),
            RequiredPermissions = [],
            Audience = "test-audience",
            ExecutionLifetime = TimeSpan.FromMinutes(5),
        };
        var steps = new NamedSteps().Add("federated", step);
        if (alongside is not null)
            steps.Add("alongside", alongside);

        return new SignInMethodAdmission(
            new StaticFlowProvider(flow), Mock.Of<ITenantResolver>(), Mock.Of<IUserPermissions>(), new AuthenticationContextAccessor(), steps.Lookup);
    }

    [Fact]
    public async Task AMethodTheAuthorityPermitsIsAdmitted()
    {
        var result = await Admission(new FederatedStep(() => Permits("pwd", "mfa"))).MayUse(Guid.NewGuid(), "mfa", TestContext.Current.CancellationToken);

        result.ShouldHaveSucceeded().ShouldBeTrue();
    }

    [Fact]
    public async Task AMethodTheAuthorityDoesNotPermitIsRefused()
    {
        var result = await Admission(new FederatedStep(() => Permits("pwd"))).MayUse(Guid.NewGuid(), "mfa", TestContext.Current.CancellationToken);

        result.ShouldHaveSucceeded().ShouldBeFalse();
    }

    [Fact]
    public async Task AnAuthorityThatPermitsNothingAdmitsNothing()
    {
        var result = await Admission(new FederatedStep(() => Permits())).MayUse(Guid.NewGuid(), "pwd", TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue.ShouldBeFalse();
    }

    [Fact]
    public async Task AnAuthorityThatCannotBeReadRefusesWithItsOwnReason()
    {
        var unreadable = new FederatedStep(() => Failure.From(new GenericMessage("The foreign authority 'corp' could not be read.")));

        var result = await Admission(unreadable).MayUse(Guid.NewGuid(), "pwd", TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage!.ShouldContain("could not be read");
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task EveryAuthorityThatCannotBeReadIsInTheRefusal()
    {
        var corp = new FederatedStep(() => Failure.From(new GenericMessage("The foreign authority 'corp' could not be read.")));
        var partner = new FederatedStep(() => Failure.From(new GenericMessage("The foreign authority 'partner' could not be read.")));

        var result = await Admission(corp, alongside: partner).MayUse(Guid.NewGuid(), "pwd", TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(message => message.Message.Contains("'corp'", StringComparison.Ordinal));
        result.Messages.ShouldContain(message => message.Message.Contains("'partner'", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AnUnreadableAuthorityDoesNotRefuseAMethodAnotherStepOfTheFlowProves()
    {
        var unreadable = new FederatedStep(() => Failure.From(new GenericMessage("The foreign authority 'corp' could not be read.")));

        var result = await Admission(unreadable, alongside: new Proving("pwd")).MayUse(Guid.NewGuid(), "pwd", TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue.ShouldBeTrue();
    }

    private static SignInMethodAdmission AdmissionNaming(string authority)
    {
        var flow = new AuthenticationFlow
        {
            Name = authority + "-flow",
            Steps = [new AuthenticationFlowStep { Name = "federated", Configuration = TwoAuthorityStep.Settings(authority) }],
            RequiredPermissions = [],
            Audience = "test-audience",
            ExecutionLifetime = TimeSpan.FromMinutes(5),
        };

        return new SignInMethodAdmission(
            new StaticFlowProvider(flow), Mock.Of<ITenantResolver>(), Mock.Of<IUserPermissions>(), new AuthenticationContextAccessor(),
            new NamedSteps().Add("federated", new TwoAuthorityStep()).Lookup);
    }

    [Fact]
    public async Task MayUseStepRowNamingPartnerAdmitsPartnerMethod()
    {
        var result = await AdmissionNaming("partner").MayUse(Guid.NewGuid(), "otp", TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
        result.ShouldHaveSucceeded().ShouldBeTrue();
    }

    [Fact]
    public async Task MayUseStepRowNamingPartnerRefusesCorpMethod()
    {
        var result = await AdmissionNaming("partner").MayUse(Guid.NewGuid(), "mfa", TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
        result.ShouldHaveSucceeded().ShouldBeFalse();
    }

    [Fact]
    public async Task MayUseStepRowNamingCorpAdmitsCorpMethod()
    {
        var result = await AdmissionNaming("corp").MayUse(Guid.NewGuid(), "mfa", TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
        result.ShouldHaveSucceeded().ShouldBeTrue();
    }

    [Fact]
    public async Task TheAnswerFollowsTheAuthorityEachTimeItIsAsked()
    {
        var permitted = new List<string> { "mfa" };
        var admission = Admission(new FederatedStep(() => Permits([.. permitted])));

        (await admission.MayUse(Guid.NewGuid(), "mfa", TestContext.Current.CancellationToken)).ShouldHaveSucceeded().ShouldBeTrue();
        permitted.Clear();
        (await admission.MayUse(Guid.NewGuid(), "mfa", TestContext.Current.CancellationToken)).ShouldHaveSucceeded().ShouldBeFalse();
    }
}
