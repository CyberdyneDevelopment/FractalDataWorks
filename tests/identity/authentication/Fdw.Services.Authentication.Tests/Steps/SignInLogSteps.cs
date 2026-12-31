using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authentication.Abstractions.SignIns;
using Fdw.Services.Authentication.Flow;
using Fdw.Services.Authentication.SignIns;
using Fdw.Services.Buffering;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Reqnroll;
using Xunit;

namespace Fdw.Services.Authentication.Tests.Steps;

/// <summary>
/// The steps of SignInLog.feature (FDW-2729, FDW-9639): <see cref="DatabaseSignInLog"/> over <see cref="SignInLogStore"/>, called straight and, for the buffered
/// log, through the generated <c>BufferedSignInLog</c> registered as the host registers it.
/// </summary>
[Binding]
internal sealed class SignInLogSteps : IDisposable
{
    private const string EdgeOnWindows =
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/130.0.0.0 Safari/537.36 Edg/130.0.0.0";

    private static readonly Guid Person = Guid.Parse("0a1b2c3d-0000-0000-0000-00000000000a");
    private static readonly Guid Other = Guid.Parse("0a1b2c3d-0000-0000-0000-00000000000b");
    private static readonly DateTimeOffset At = new(2026, 10, 24, 13, 30, 0, TimeSpan.Zero);

    private readonly SignInLogStore _store = new();
    private ServiceProvider? _host;
    private Result<IReadOnlyDictionary<Guid, DateTimeOffset>>? _last;
    private Result<IReadOnlyList<SignInRecord>>? _listed;
    private SignInCaller? _read;

    [Given("the request in hand comes from {string} with the user agent {string}")]
    public void TheRequestComesFrom(string address, string agent)
        => _store.Caller = new SignInCaller { IpAddress = address, UserAgent = agent == "Edge on Windows" ? EdgeOnWindows : agent };

    [Given("AuthDb refuses the row")]
    public void AuthDbRefusesTheRow() => _store.Written = Failure.From(new GenericMessage("the database refused the row"));

    [Given("the view holds the last sign-in of the person and none of the other")]
    public void TheViewHoldsThePerson()
        => _store.LastRead = Result<IEnumerable<UserLastSignInEntity>>.Succeeded([new UserLastSignInEntity { UserId = Person, LastSignInAt = At }]);

    [Given("the view cannot be read")]
    public void TheViewCannotBeRead()
        => _store.LastRead = Failure.From(new GenericMessage("the view could not be read"));

    [Given("the read of the view is cancelled")]
    public void TheReadOfTheViewIsCancelled()
        => _store.LastRead = Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<IEnumerable<UserLastSignInEntity>>();

    [Given("the table holds one sign-in of the person, into {string} by {string}, from Edge on Windows at {string}")]
    public void TheTableHoldsOneSignIn(string service, string flow, string address)
        => _store.Listed = Result<IEnumerable<UserSignInEntity>>.Succeeded(
        [
            new UserSignInEntity
            {
                Id = Guid.NewGuid(), UserId = Person, SignedInAt = At, ServiceName = service, FlowName = flow,
                IpAddress = address, UserAgent = EdgeOnWindows, Browser = "Edge", OperatingSystem = "Windows",
            },
        ]);

    [Given("the table cannot be read")]
    public void TheTableCannotBeRead()
        => _store.Listed = Failure.From(new GenericMessage("the table could not be read"));

    [Given("the read of the table is cancelled")]
    public void TheReadOfTheTableIsCancelled()
        => _store.Listed = Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<IEnumerable<UserSignInEntity>>();

    [Given("the log of sign-ins is registered as the host registers it")]
    public void TheLogIsRegistered()
    {
        var services = new ServiceCollection();
        services.AddSingleton(_store.Gateways());
        services.AddSingleton<IAuthenticationContextAccessor>(_store.Accessor);
        services.AddSingleton(_store.Callers());
        services.AddSingleton<ILogger<DatabaseSignInLog>>(_store);
        Assert.True(SignInLogRegistration.Register(services, NullLogger<SignInLogSteps>.Instance).IsSuccess);
        _host = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }

    [When("the person's sign-in into {string} by {string} is recorded")]
    public Task TheSignInIsRecorded(string service, string flow) => Record(service == "no service" ? null : service, flow);

    [When("a caller signed in as {string} makes the person's sign-in into {string} by {string} through the host's log")]
    public async Task ACallerMakesTheSignIn(string user, string service, string flow)
    {
        var caller = new Mock<IAuthenticationContext>();
        caller.SetupGet(context => context.UserId).Returns(user);
        _store.Accessor.Current = caller.Object;
        try
        {
            var log = Host.GetRequiredService<ISignInLog>();
            await log.Record(new SignInEntry(Person, service, flow, At, log.Caller()), TestContext.Current.CancellationToken);
        }
        finally
        {
            _store.Accessor.Current = null;
        }
    }

    [When("the host stops")]
    public Task TheHostStops()
        => Assert.Single(Host.GetServices<IHostedService>().OfType<BufferedHostDrain>()).StopAsync(TestContext.Current.CancellationToken);

    [When("the last sign-ins of nobody are read")]
    public async Task TheLastSignInsOfNobodyAreRead() => _last = await _store.Log().LastSignIns([], TestContext.Current.CancellationToken);

    [When("the last sign-ins of the person and the other are read")]
    public async Task TheLastSignInsAreRead() => _last = await _store.Log().LastSignIns([Person, Other], TestContext.Current.CancellationToken);

    [When("the person's sign-ins are read from {int}, at most {int}")]
    public async Task ThePersonsSignInsAreRead(int skip, int take) => _listed = await _store.Log().SignIns(Person, skip, take, TestContext.Current.CancellationToken);

    [When("the log is asked who is calling")]
    public void TheLogIsAskedWhoIsCalling() => _read = _store.Log().Caller();

    [Then("one row was inserted into auth.UserSignIn of the authentication state store, as the system")]
    public void OneRowWasInserted()
    {
        var (_, target) = Assert.Single(_store.Calls);
        Assert.Equal("UserSignIn", target.Container);
        Assert.Equal("auth", target.Path);
        Assert.Equal(AuthenticationStepTypes.StateConnection, target.DataStore);
        Assert.All(_store.SystemWhenCalled, Assert.True);
        Assert.Null(_store.Accessor.Current);
    }

    [Then("the row is the person's sign-in at its time into {string} by {string}, with an id of its own")]
    public void TheRowIsTheSignIn(string service, string flow)
    {
        var row = _store.Row();
        Assert.Equal(Person, row.UserId);
        Assert.Equal(At, row.SignedInAt);
        Assert.Equal(service, row.ServiceName);
        Assert.Equal(flow, row.FlowName);
        Assert.NotEqual(Guid.Empty, row.Id);
    }

    [Then("the row names no service")]
    public void TheRowNamesNoService() => Assert.Null(_store.Row().ServiceName);

    [Then("the log logged the sign-in as not recorded, with its own line")]
    public void LoggedNotRecorded() => Assert.Contains(71007, _store.Logged);

    [Then("nothing was read")]
    public void NothingWasRead()
    {
        Assert.True(Assert.IsAssignableFrom<Result<IReadOnlyDictionary<Guid, DateTimeOffset>>>(_last).IsSuccess);
        Assert.Empty(Assert.IsAssignableFrom<IReadOnlyDictionary<Guid, DateTimeOffset>>(Assert.IsAssignableFrom<Result<IReadOnlyDictionary<Guid, DateTimeOffset>>>(_last).ShouldHaveSucceeded()));
        Assert.Empty(_store.Calls);
    }

    [Then("the person's last sign-in is its time, the other has none, and the view auth.UserLastSignIn was read once for both, as the system")]
    public void TheLastSignInIsRead()
    {
        var last = Assert.IsAssignableFrom<IReadOnlyDictionary<Guid, DateTimeOffset>>(Assert.IsAssignableFrom<Result<IReadOnlyDictionary<Guid, DateTimeOffset>>>(_last).ShouldHaveSucceeded());
        Assert.Equal(At, last[Person]);
        Assert.False(last.ContainsKey(Other));
        var (command, target) = Assert.Single(_store.Calls);
        Assert.Equal("UserLastSignIn", target.Container);
        Assert.Equal("auth", target.Path);
        var condition = Assert.Single(SignInLogStore.Conditions(Assert.IsType<QueryCommand<UserLastSignInEntity>>(command).Filter?.Root));
        Assert.Equal("UserId", condition.PropertyName);
        Assert.Equal(
            new[] { Person, Other }.OrderBy(id => id),
            ((System.Collections.IEnumerable)condition.Value!).Cast<object>().Select(value => Guid.Parse(value.ToString()!)).OrderBy(id => id));
        Assert.All(_store.SystemWhenCalled, Assert.True);
    }

    [Then("the read did not use the result cache")]
    public void TheReadDidNotUseTheCache() => Assert.False(Assert.Single(_store.CacheUsed));

    [Then("the read of the last sign-ins is cancelled")]
    public void TheLastReadWasCancelled()
        => ShouldBeCancelled(Assert.IsAssignableFrom<Result<IReadOnlyDictionary<Guid, DateTimeOffset>>>(_last).WithoutValue());

    [Then("the read of the page is cancelled")]
    public void ThePageReadWasCancelled()
        => ShouldBeCancelled(Assert.IsAssignableFrom<Result<IReadOnlyList<SignInRecord>>>(_listed).WithoutValue());

    private static void ShouldBeCancelled(Result result)
    {
        Assert.False(result.IsSuccess);
        Assert.False(result.IsFailure);
        Assert.Equal(CancelledResult.ResultCode, result.ResultCode());
    }

    [Then("the read of the last sign-ins is a failure")]
    public void TheLastReadFailed() => Assert.True(Assert.IsAssignableFrom<Result<IReadOnlyDictionary<Guid, DateTimeOffset>>>(_last).IsFailure);

    [Then("the row keeps the address {string} and the user agent, and names the browser {string} and the system {string}")]
    public void TheRowKeepsTheCaller(string address, string browser, string system)
    {
        var row = _store.Row();
        Assert.Equal(address, row.IpAddress);
        Assert.Equal(EdgeOnWindows, row.UserAgent);
        Assert.Equal(browser, row.Browser);
        Assert.Equal(system, row.OperatingSystem);
    }

    [Then("the row keeps nothing of the caller")]
    public void TheRowKeepsNothing()
    {
        var row = _store.Row();
        Assert.Null(row.IpAddress);
        Assert.Null(row.UserAgent);
        Assert.Null(row.Browser);
        Assert.Null(row.OperatingSystem);
    }

    [Then("the row keeps the user agent {string} and names no browser and no system")]
    public void TheRowKeepsTheRawAgent(string agent)
    {
        var row = _store.Row();
        Assert.Equal(agent, row.UserAgent);
        Assert.Null(row.Browser);
        Assert.Null(row.OperatingSystem);
    }

    [Then("the page holds the one sign-in, into {string} by {string}, from Edge on Windows at {string}")]
    public void ThePageHoldsTheSignIn(string service, string flow, string address)
    {
        var record = Assert.Single(Assert.IsAssignableFrom<IReadOnlyList<SignInRecord>>(Assert.IsAssignableFrom<Result<IReadOnlyList<SignInRecord>>>(_listed).ShouldHaveSucceeded()));
        Assert.Equal(At, record.SignedInAt);
        Assert.Equal(service, record.ServiceName);
        Assert.Equal(flow, record.FlowName);
        Assert.Equal(address, record.IpAddress);
        Assert.Equal(EdgeOnWindows, record.UserAgent);
        Assert.Equal("Edge", record.Browser);
        Assert.Equal("Windows", record.OperatingSystem);
    }

    [Then("the table auth.UserSignIn was read once, for the person, newest first, from {int}, at most {int}, without the result cache, as the system")]
    public void TheTableWasRead(int skip, int take)
    {
        var (command, target) = Assert.Single(_store.Calls);
        Assert.Equal("UserSignIn", target.Container);
        Assert.Equal("auth", target.Path);
        var query = Assert.IsType<QueryCommand<UserSignInEntity>>(command);
        var condition = Assert.Single(SignInLogStore.Conditions(query.Filter?.Root));
        Assert.Equal("UserId", condition.PropertyName);
        Assert.Equal(Person, Guid.Parse(condition.Value!.ToString()!));
        var ordered = Assert.Single(query.Ordering!.OrderedFields);
        Assert.Equal("SignedInAt", ordered.PropertyName);
        Assert.Equal("Descending", ordered.Direction.Name);
        Assert.Equal(skip, query.Paging!.Skip);
        Assert.Equal(take, query.Paging.Take);
        Assert.False(Assert.Single(_store.CacheUsed));
        Assert.All(_store.SystemWhenCalled, Assert.True);
    }

    [Then("the page is empty")]
    public void ThePageIsEmpty()
    {
        var listed = Assert.IsAssignableFrom<Result<IReadOnlyList<SignInRecord>>>(_listed);
        Assert.True(listed.IsSuccess);
        Assert.Empty(Assert.IsAssignableFrom<IReadOnlyList<SignInRecord>>(listed.ShouldHaveSucceeded()));
    }

    [Then("the read of the page is a failure")]
    public void ThePageReadFailed() => Assert.True(Assert.IsAssignableFrom<Result<IReadOnlyList<SignInRecord>>>(_listed).IsFailure);

    [Then("the log answers the request's address {string} and user agent {string}")]
    public void TheLogAnswersTheCaller(string address, string agent)
    {
        var read = Assert.IsType<SignInCaller>(_read);
        Assert.Equal(address, read.IpAddress);
        Assert.Equal(agent, read.UserAgent);
    }

    [Then("a reader of the person's sign-ins through the host's log sees the sign-in into {string} by {string} from {string}")]
    public async Task AReaderSeesTheSignIn(string service, string flow, string address)
    {
        var read = await Host.GetRequiredService<ISignInLog>().SignIns(Person, 0, 10, TestContext.Current.CancellationToken);
        var record = Assert.Single(Assert.IsAssignableFrom<IReadOnlyList<SignInRecord>>(read.ShouldHaveSucceeded()));
        Assert.Equal(service, record.ServiceName);
        Assert.Equal(flow, record.FlowName);
        Assert.Equal(address, record.IpAddress);
    }

    [Then("the row was written as the system, not as the caller")]
    public void WrittenAsTheSystem() => Assert.All(_store.SystemWhenCalled, Assert.True);

    [Then("the host's log holds nothing unwritten")]
    public void NothingUnwritten() => Assert.Equal(0, Assert.IsAssignableFrom<IBufferedWriter>(Host.GetRequiredService<ISignInLog>()).Unwritten);

    /// <inheritdoc />
    public void Dispose() => _host?.Dispose();

    private ServiceProvider Host => Assert.IsType<ServiceProvider>(_host);

    private Task Record(string? service, string flow) => _store.Log().Record(new SignInEntry(Person, service, flow, At, _store.Caller), TestContext.Current.CancellationToken);
}
