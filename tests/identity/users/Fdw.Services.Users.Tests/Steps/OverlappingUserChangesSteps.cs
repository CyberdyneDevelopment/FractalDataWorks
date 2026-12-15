using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Credentials.Abstractions;
using Fdw.Services.Credentials.Abstractions.Outcomes;
using Fdw.Services.Users.Configuration;
using Fdw.Services.Users.Services;
using Fdw.Services.Users.Tests.TestSupport;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Reqnroll;
using Shouldly;
using Xunit;

namespace Fdw.Services.Users.Tests.Steps;

/// <summary>
/// The steps OverlappingUserChanges.feature adds to UserAudienceSteps (FDW-8366): the stored user, the copy this host has cached, and what
/// other hosts do before, during and after a change. <see cref="UserAudienceScenario"/> holds the caller, the routes and what was recorded.
/// </summary>
[Binding]
internal sealed class OverlappingUserChangesSteps
{
    private const string NewerSalt = "bmV3ZXItc2FsdC1vZi1kYW5h";

    private readonly UserAudienceScenario _scenario;
    private readonly ConfigurationStore<UserConfigurationProvider, IUserImplementationConfiguration, UserDomainConfiguration> _store =
        ConfigurationStore.Users();

    private readonly Guid _id = Guid.CreateVersion7();
    private IGenericResult<ICredentialOutcome>? _signIn;
    private IGenericResult<IUserImplementationConfiguration>? _answered;

    public OverlappingUserChangesSteps(UserAudienceScenario scenario) => _scenario = scenario;

    private IUserImplementationConfiguration Stored => _store.Stored(_id);

    [Given("a stored user {string} whose audience is {string}")]
    public void GivenStored(string username, string tenant)
    {
        _store.Holds(new UserImplementationConfiguration
        {
            Id = _id,
            Username = username,
            Email = "dana@example.test",
            IsActive = true,
            AlgorithmName = "Pbkdf2",
            Salt = Convert.ToBase64String(new byte[16]),
            AudienceTenantId = _scenario.Tenant(tenant),
        });
        _scenario.Add(username);
        _scenario.RealUsers = _store.Provider;
    }

    [Given("{string} is stored as homed in {string}")]
    public void GivenHomed(string username, string tenant)
        => Elsewhere(username, user => user.TenantId = _scenario.Tenant(tenant));

    [Given("{string} has {int} failed sign-in")]
    public void GivenFailedSignIns(string username, int count) => Elsewhere(username, user => user.FailedLoginCount = count);

    [Given("the caller is not a platform administrator")]
    public void GivenNoPlatformAdministrator() => _scenario.PlatformAdministrator = false;

    [Given("this host has cached {string}")]
    public void GivenCached(string username)
    {
        _scenario.Username.ShouldBe(username);
        _store.Caches(_id);
    }

    [Given("another host has cleared the stored audience of {string}")]
    public void GivenClearedElsewhere(string username) => Elsewhere(username, user => user.AudienceTenantId = null);

    [Given("another host has set the stored audience of {string} to {string}")]
    public void GivenSetElsewhere(string username, string tenant)
        => Elsewhere(username, user => user.AudienceTenantId = _scenario.Tenant(tenant));

    [Given("another host has replaced the password of {string}")]
    public void GivenPasswordReplaced(string username) => Elsewhere(username, user => user.Salt = NewerSalt);

    [Given("another host has locked {string} out after {int} failed sign-ins")]
    public void GivenLockedOut(string username, int count)
        => Elsewhere(username, user =>
        {
            user.FailedLoginCount = count;
            user.LockoutEnd = DateTimeOffset.UtcNow.AddHours(1);
        });

    [Given("another host has counted {int} failed sign-in(s) of {string}")]
    public void GivenCountedElsewhere(int count, string username) => Elsewhere(username, user => user.FailedLoginCount = count);

    [Given("another host has removed {string}")]
    public void GivenRemoved(string username)
    {
        _scenario.Username.ShouldBe(username);
        _store.RemovedElsewhere(_id);
    }

    [Given("another host will set the email of {string} to {string} after the version is read")]
    public void GivenEmailAfter(string username, string email)
        => _store.AfterVersionIsRead = () => Elsewhere(username, user => user.Email = email);

    [Given("another host will set the email of {string} to {string} before the version is read")]
    public void GivenEmailBefore(string username, string email)
        => _store.BeforeVersionIsRead = () => Elsewhere(username, user => user.Email = email);

    [Given("another host will set the audience of {string} to {string} after the version is read")]
    public void GivenAudienceAfter(string username, string tenant)
        => _store.AfterVersionIsRead = () => GivenSetElsewhere(username, tenant);

    [Given("another host will remove {string} before the version is read")]
    public void GivenRemovedBefore(string username) => _store.BeforeVersionIsRead = () => GivenRemoved(username);

    [Given("the users cannot be read")]
    public void GivenUnreadable() => _store.CannotBeRead(new GenericMessage("the users store did not answer"));

    [When("this host updates {string} with its cached copy")]
    public async Task WhenUpdated(string username)
    {
        var copy = await _store.Provider.Get(username, TestContext.Current.CancellationToken);
        var user = copy.Value.ShouldNotBeNull(copy.CurrentMessage);
        var updated = await _store.Provider.Update(user, "Users", "Users", username, TestContext.Current.CancellationToken);
        updated.IsSuccess.ShouldBeTrue(updated.CurrentMessage);
    }

    [When("this host clears the audience of {string} by id")]
    public async Task WhenClearedById(string username)
    {
        _scenario.Username.ShouldBe(username);
        _answered = await _store.Provider.Change(
            _id,
            user =>
            {
                user.AudienceTenantId = null;
                return GenericResult.Success();
            },
            TestContext.Current.CancellationToken);
    }

    [When("this host reads {string} without its cache")]
    public async Task WhenReadUncached(string username)
    {
        _scenario.Username.ShouldBe(username);
        _answered = await _store.Provider.GetUncached(_id, TestContext.Current.CancellationToken);
    }

    [When("{string} signs in with a wrong password")]
    public Task WhenWrongPassword(string username) => SignIn(username, matches: false);

    [When("{string} signs in with the right password")]
    public Task WhenRightPassword(string username) => SignIn(username, matches: true);

    [When("a new password is stored for {string}")]
    public async Task WhenPasswordStored(string username)
    {
        _scenario.Username.ShouldBe(username);
        var stored = await Service(matches: true).Store(_id, "Password", "a-new-password", TestContext.Current.CancellationToken);
        stored.IsSuccess.ShouldBeTrue(stored.CurrentMessage);
        Stored.LastPasswordChangedAt.ShouldNotBeNull();
    }

    [When("{string} is required to change their password")]
    public async Task WhenChangeRequired(string username)
    {
        _scenario.Username.ShouldBe(username);
        var required = await Service(matches: true).ForcePasswordChange(_id, TestContext.Current.CancellationToken);
        required.IsSuccess.ShouldBeTrue(required.CurrentMessage);
        Stored.MustChangePasswordOnLogin.ShouldBeTrue();
    }

    [Then("the store holds {string} with the audience {string}")]
    public void ThenStoredAudience(string username, string tenant)
    {
        _scenario.Username.ShouldBe(username);
        Stored.AudienceTenantId.ShouldBe(_scenario.Tenant(tenant));
    }

    [Then("the store holds {string} with no audience")]
    public void ThenNoStoredAudience(string username)
    {
        _scenario.Username.ShouldBe(username);
        Stored.AudienceTenantId.ShouldBeNull();
    }

    [Then("the store holds the newer password of {string}")]
    public void ThenNewerPassword(string username)
    {
        _scenario.Username.ShouldBe(username);
        Stored.Salt.ShouldBe(NewerSalt);
    }

    [Then("the store holds {string} locked out with {int} failed sign-ins")]
    public void ThenLockedOut(string username, int count)
    {
        ThenFailedSignIns(username, count);
        Stored.LockoutEnd.ShouldNotBeNull().ShouldBeGreaterThan(DateTimeOffset.UtcNow);
    }

    [Then("the store holds {string} with the email {string}")]
    public void ThenEmail(string username, string email)
    {
        _scenario.Username.ShouldBe(username);
        Stored.Email.ShouldBe(email);

        // The email is the domain row's: a change of it writes a new domain row, so an old one written back would show here.
        _store.Writes.ShouldBeEmpty();
    }

    [Then("the store holds {string} with {int} failed sign-ins")]
    public void ThenFailedSignIns(string username, int count)
    {
        _scenario.Username.ShouldBe(username);
        Stored.FailedLoginCount.ShouldBe(count);
    }

    [Then("the store holds no user")]
    public async Task ThenNoUser()
    {
        _store.Writes.ShouldBeEmpty();
        var users = await _store.Provider.Get(_scenario.Username, TestContext.Current.CancellationToken);
        users.IsSuccess.ShouldBeTrue(users.CurrentMessage);
        users.Value.ShouldBeNull();
    }

    [Then("the old audience recorded is {string}")]
    public void ThenOldAudienceRecorded(string tenant)
        => _scenario.Recorded.ShouldHaveSingleItem().OldValue.ShouldBe(_scenario.Tenant(tenant).ToString());

    [Then("the sign-in is answered {string}")]
    public void ThenSignInAnswered(string outcome)
    {
        _signIn.ShouldNotBeNull().IsSuccess.ShouldBeTrue(_signIn.CurrentMessage);
        _signIn.Value.ShouldNotBeNull().Name.ShouldBe(outcome);
    }

    [Then("the change is refused because there is no such user")]
    public void ThenNoSuchUser()
    {
        _answered.ShouldNotBeNull().IsFailure.ShouldBeTrue();
        FailureCategory.IsMissing(_answered).ShouldBeTrue();
    }

    [Then("the user read has no audience")]
    public void ThenReadHasNoAudience()
    {
        _answered.ShouldNotBeNull().IsSuccess.ShouldBeTrue(_answered.CurrentMessage);
        _answered.Value.ShouldNotBeNull().AudienceTenantId.ShouldBeNull();
    }

    [Then("that read made {int} domain row read and {int} version reads")]
    public void ThenReadsMade(int domainRows, int versions)
    {
        _store.DomainReads.Count.ShouldBe(domainRows);
        _store.VersionReads.ShouldBe(versions);
    }

    [Then("the read fails and answers no user")]
    public void ThenReadFails()
    {
        _answered.ShouldNotBeNull().IsFailure.ShouldBeTrue();
        _answered.CurrentMessage.ShouldBe("the users store did not answer");
    }

    private void Elsewhere(string username, Action<IUserImplementationConfiguration> change)
    {
        _scenario.Username.ShouldBe(username);
        _store.ChangedElsewhere(_id, change);
    }

    private async Task SignIn(string username, bool matches)
    {
        _scenario.Username.ShouldBe(username);
        _signIn = await Service(matches).Verify(_id, "Password", "a-password", TestContext.Current.CancellationToken);
        _signIn.IsSuccess.ShouldBeTrue(_signIn.CurrentMessage);
    }

    private UserCredentialService Service(bool matches)
    {
        var credentials = new Mock<ICredentialService>();
        credentials.Setup(c => c.Validate(_id, It.IsAny<byte[]>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<ICredentialOutcome>.Success(Mock.Of<ICredentialOutcome>(o => o.GrantsAccess == matches)));
        credentials.Setup(c => c.Create(_id, It.IsAny<byte[]>(), It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult.Success());
        var services = new Mock<ICredentialServiceProvider>();
        services.Setup(p => p.Get(It.IsAny<CredentialServiceRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<ICredentialService>.Success(credentials.Object));

        return new UserCredentialService(
            services.Object,
            ConfigurationStore.UsersService(new UsersServiceImplementationConfiguration
            {
                Id = Guid.CreateVersion7(),
                Name = "UsersService",
                CredentialServiceName = "Vault",
                PasswordHashAlgorithm = "Pbkdf2",
                MaxFailedLoginAttempts = 5,
                LockoutDurationMinutes = 15,
            }).Provider,
            _store.Provider,
            new AuthenticationContextAccessor(),
            NullLogger<UserCredentialService>.Instance);
    }
}
