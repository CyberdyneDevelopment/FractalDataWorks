using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.MsSql;
using Fdw.Web.Http.Abstractions.Security;

namespace Fdw.Services.Connections.Sql.Tests;

/// <summary>
/// The keys a host adds to a person's session: every one is set, also an empty one, before anything else runs on the connection; what they say is part of what a cached answer is kept under; and a
/// value that is not there, cannot be read or does not fit fails the command and never becomes an empty one.
/// </summary>
[Collection(nameof(UserSessionKeysCollection))]
public sealed class UserSessionKeysTests : IDisposable
{
    private static readonly Guid Tenant = new("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Ann = new("33333333-3333-3333-3333-333333333333");
    private static readonly Guid Ben = new("44444444-4444-4444-4444-444444444444");

    private readonly Clock _clock = new();
    private readonly Key _key = new("SharedPlaces");

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 23, 12, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class Key(string name) : IUserSessionKey
    {
        private int _reads;

        public string Name { get; } = name;

        public int Reads => _reads;

        public Func<Guid, Task<IGenericResult<string>>> Answer { get; set; } = _ => Task.FromResult<IGenericResult<string>>(GenericResult<string>.Success(string.Empty));

        public Task<IGenericResult<string>> ValueOf(Guid userId, Guid? tenantId, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _reads);
            return Answer(userId);
        }
    }

    private sealed class Person(Guid userId) : IAuthenticationContext
    {
        public string UserId { get; } = userId.ToString();

        public string Username => UserId;

        public IDictionary<string, object> Claims { get; } = new Dictionary<string, object>(StringComparer.Ordinal);

        public IEnumerable<string> Roles { get; } = [];

        public IEnumerable<string> Permissions { get; } = [];

        public bool IsAuthenticated => true;

        public Guid? ActiveTenantId => Tenant;

        public Guid? ActiveOrgId => null;

        public bool IsSystemContext => false;

        public SecurityMethodBase AuthenticationMethod => (SecurityMethodBase)SecurityMethods.ByName("None");

        public DateTimeOffset? ExpiresAt => null;
    }

    public void Dispose() => UserSessionKeys.InForce = null;

    private void InForce(params IUserSessionKey[] keys) => UserSessionKeys.InForce = new UserSessionKeys(keys, _clock);

    private void Says(string value) => _key.Answer = _ => Task.FromResult<IGenericResult<string>>(GenericResult<string>.Success(value));

    private static Task<IGenericResult> Prepare(Guid person) => UserSessionKeys.Prepare(new Person(person), TestContext.Current.CancellationToken);

    private static string PartitionOf(Guid person)
    {
        var caller = new Person(person);
        return MsSqlSessionContextTypes.For(caller).CachePartition(caller);
    }

    private static SessionContextStatement StatementFor(Guid person, string prefix = "")
    {
        var caller = new Person(person);
        var context = (MsSqlSessionContextBase)MsSqlSessionContextTypes.For(caller);
        return context.Statement(context.Plan(caller), prefix);
    }

    [Theory]
    [InlineData("a;b")]
    [InlineData("")]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task EveryKeyIsSetReadOnlyAfterTheFrameworksOwnAlsoWithAnEmptyValue(string value)
    {
        InForce(_key);
        Says(value);
        (await Prepare(Ann)).IsSuccess.ShouldBeTrue();

        var statement = StatementFor(Ann, "p");

        statement.Sql.ShouldEndWith(" EXEC sp_set_session_context @key = N'SharedPlaces', @value = @phostKey0, @read_only = 1;");
        statement.Sql.IndexOf("N'TenantId'", StringComparison.Ordinal).ShouldBeLessThan(statement.Sql.IndexOf("N'SharedPlaces'", StringComparison.Ordinal));
        statement.Parameters[^1].ShouldBe(new SessionContextParameter("phostKey0", SqlDbType.VarChar, value));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AHostWithoutKeysSaysAndKeepsWhatItDidBefore()
    {
        var before = (PartitionOf(Ann), StatementFor(Ann).Sql);
        InForce();
        (await Prepare(Ann)).IsSuccess.ShouldBeTrue();

        (PartitionOf(Ann), StatementFor(Ann).Sql).ShouldBe(before);
        before.Item2.ShouldNotContain("hostKey");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ACachedAnswerIsKeptPerValueAndNeverUnderTheValueItself()
    {
        InForce(_key);
        Says("one");
        await Prepare(Ann);
        var one = PartitionOf(Ann);
        Says("two");
        _clock.Now += UserSessionKeys.RefreshAfter;
        await Prepare(Ann);
        var two = PartitionOf(Ann);

        one.ShouldNotBe(two);
        one.ShouldNotContain("one:");
        one.ShouldNotEndWith("one");
        two.Length.ShouldBe(one.Length);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AValueThatCannotBeReadFailsTheCommandAndTheSessionIsNotPlanned()
    {
        InForce(_key);
        _key.Answer = _ => Task.FromResult<IGenericResult<string>>(GenericResult<string>.Failure(new GenericMessage("the store is down")));

        (await Prepare(Ann)).IsFailure.ShouldBeTrue();
        Should.Throw<InvalidOperationException>(() => StatementFor(Ann));

        _key.Answer = _ => throw new TimeoutException("the store is slow");
        (await Prepare(Ann)).IsFailure.ShouldBeTrue();

        Says("one");
        (await Prepare(Ann)).IsSuccess.ShouldBeTrue("the next command asks again");
        StatementFor(Ann).Parameters[^1].Value.ShouldBe("one");
    }

    [Theory]
    [InlineData(8000, "a", true)]
    [InlineData(8001, "a", false)]
    [InlineData(1, "é", false)]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AValueASessionCannotHoldFailsAndIsNeverCut(int length, string character, bool fits)
    {
        InForce(_key);
        Says(string.Concat(Enumerable.Repeat(character, length)));

        (await Prepare(Ann)).IsSuccess.ShouldBe(fits);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task APersonNobodyPreparedIsRefusedAndSoIsAValueNobodyAskedForInAMinute()
    {
        InForce(_key);
        await Prepare(Ann);

        Should.Throw<InvalidOperationException>(() => StatementFor(Ben));
        Should.NotThrow(() => StatementFor(Ann));
        _clock.Now += TimeSpan.FromMinutes(1);
        Should.Throw<InvalidOperationException>(() => StatementFor(Ann));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Performance")]
    public async Task ManyCommandsAtOnceReadTheValueOnceAndItIsReadAgainAfterTenSeconds()
    {
        InForce(_key);
        var open = new TaskCompletionSource<IGenericResult<string>>();
        _key.Answer = _ => open.Task;

        var commands = Enumerable.Range(0, 20).Select(_ => Prepare(Ann)).ToList();
        open.SetResult(GenericResult<string>.Success("one"));
        (await Task.WhenAll(commands)).ShouldAllBe(result => result.IsSuccess);
        await Prepare(Ann);
        _key.Reads.ShouldBe(1);

        _clock.Now += UserSessionKeys.RefreshAfter;
        await Prepare(Ann);
        _key.Reads.ShouldBe(2);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AKeyThatReadsItsValueAsThePersonFailsInsteadOfWaitingForItself()
    {
        InForce(_key);
        _key.Answer = async person =>
        {
            var inner = await Prepare(person);
            return inner.IsFailure ? inner.ToNewResult<string>() : GenericResult<string>.Success("one");
        };

        (await Prepare(Ann).WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ASystemElevationATenantRunAndNobodyHaveNoKeyAndReadNone()
    {
        InForce(_key);
        IAuthenticationContext?[] others = [null, new SystemAuthenticationContext(), new TenantRunAuthenticationContext(Ann, "NightlyLoad", Tenant, [], [])];

        foreach (var caller in others)
        {
            (await UserSessionKeys.Prepare(caller, TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();
            var context = (MsSqlSessionContextBase)MsSqlSessionContextTypes.For(caller);
            context.Statement(context.Plan(caller), string.Empty).Sql.ShouldNotContain("SharedPlaces");
        }

        _key.Reads.ShouldBe(0);
    }

    [Theory]
    [InlineData("TenantId")]
    [InlineData("userid")]
    [InlineData("System")]
    [InlineData("TenantRun")]
    [InlineData("Bad'Name")]
    [InlineData("1st")]
    [InlineData("")]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public void ANameTheFrameworkSetsOrTheStatementCannotCarryIsRefused(string name) =>
        Should.Throw<InvalidOperationException>(() => new UserSessionKeys([new Key(name)], _clock));

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public void ANameThatIsThereTwiceIsRefused() =>
        Should.Throw<InvalidOperationException>(() => new UserSessionKeys([new Key("Places"), new Key("places")], _clock));
}
