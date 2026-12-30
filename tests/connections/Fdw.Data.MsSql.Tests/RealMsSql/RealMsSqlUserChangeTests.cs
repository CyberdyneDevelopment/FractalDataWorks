using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Users.Configuration;

namespace Fdw.Data.MsSql.Tests.RealMsSql;

/// <summary>
/// Overlapping changes to a user on a real SQL Server (FDW-8366), through the real users provider, commands and translators, on the tables
/// the users domain ships (<see cref="UsersDatabaseFixture"/>). Each host has its own provider, gateway and connections. The gateway and its
/// unit of work are this project's, because the SQL Server connection is not in this repository.
/// </summary>
[Collection(nameof(DataMsSqlTestCollection))]
public sealed class RealMsSqlUserChangeTests(UsersDatabaseFixture fixture) : IClassFixture<UsersDatabaseFixture>
{
    // The conflict of a version that was replaced (the retire finds the user's record no longer the version read), of a member whose claim
    // finds another version of its domain row (FDW-9487), and of a user changed while it was read.
    private const string VersionReplaced = "42023";
    private const string MemberReplaced = "42025";
    private const string ChangedWhileRead = "41062";

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task UpdateWritesTheWholeOfAnOldCopyOverANewerRow()
    {
        var host = await UsersHost.Create(fixture);
        var user = await host.Seed();
        var read = await host.Users.Get(user, TestContext.Current.CancellationToken);
        ShouldSucceed(read.WithoutValue());
        var copy = read.ShouldHaveSucceeded().ShouldNotBeNull();
        ShouldSucceed((await Audience(host, user, null)).WithoutValue());
        (await Current(user))["AudienceTenantId"].ShouldBeNull();

        var updated = await host.Users.Update(copy, "Users", "Users", copy.Name, TestContext.Current.CancellationToken);

        ShouldSucceed(updated);
        (await Current(user))["AudienceTenantId"].ShouldBe(UsersHost.Larosai);
        (await Versions(user)).Count.ShouldBe(3);
    }

    // The control for run r513, where the read below failed and recorded no message. It is the same read of the same user, twice: first as
    // r513 made it, with no connection setting bound, then with the setting a connection binds. Nothing else differs. The first one's code
    // and message are written to the test's output.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task TheOrdinaryReadFailsOnlyWithoutTheConnectionsSettingAndNeverAtTheServer()
    {
        var host = await UsersHost.Create(fixture);
        var user = await host.Seed();

        host.Gateway.BindsSettings = false;
        var unbound = await host.Users.Get(user, TestContext.Current.CancellationToken);
        TestContext.Current.TestOutputHelper.ShouldNotBeNull().WriteLine(
            "r513 read without the setting: "
            + (unbound.IsSuccess ? "succeeded" : string.Join(" | ", unbound.Messages.Select(message => $"{message.Code}: {message.Message}"))));

        host.Gateway.BindsSettings = true;
        var bound = await host.Users.Get(user, TestContext.Current.CancellationToken);

        ShouldSucceed(bound.WithoutValue());
        bound.ShouldHaveSucceeded().ShouldNotBeNull().AudienceTenantId.ShouldBe(UsersHost.Larosai);
        unbound.IsFailure.ShouldBeTrue();
        unbound.Messages.ShouldContain(message => message.Message.Contains("MaxParametersBeforeTempTable", StringComparison.Ordinal));
        host.Gateway.Errors.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AChangeWritesOnlyWhatItChangesOnTheStoredUser()
    {
        var host = await UsersHost.Create(fixture);
        var user = await host.Seed();
        ShouldSucceed((await Audience(host, user, null)).WithoutValue());

        var counted = await Count(host, user);

        ShouldSucceed(counted.WithoutValue());
        var current = await Current(user);
        current["FailedLoginCount"].ShouldBe(1);
        current["AudienceTenantId"].ShouldBeNull();
        current["Salt"].ShouldBe("first-salt");
        (await Versions(user)).Count.ShouldBe(3);

        // What an uncached read costs: the domain row, and the record joined to it, in one unit of work. The statements go to the output.
        host.Gateway.Statements.Clear();
        var unitsBefore = host.Gateway.Units;
        var read = await host.Users.GetUncached(user, TestContext.Current.CancellationToken);
        TestContext.Current.TestOutputHelper.ShouldNotBeNull().WriteLine(
            $"GetUncached: {host.Gateway.Statements.Count} statements, {host.Gateway.Units - unitsBefore} unit of work"
            + string.Concat(host.Gateway.Statements.Select((sql, i) => $"{Environment.NewLine}{i + 1}: {sql}")));
        ShouldSucceed(read.WithoutValue());
        read.ShouldHaveSucceeded().ShouldNotBeNull().AudienceTenantId.ShouldBeNull();
        host.Gateway.Statements.Count.ShouldBe(2);
        (host.Gateway.Units - unitsBefore).ShouldBe(1);
    }

    // Both read the same version; the second commits before the first claims the user (FDW-9487). The second changes only the user's record,
    // so the first's claim finds the same domain row and the first's retire finds its record replaced. No unique index is reached, because
    // nothing is inserted. The second cannot commit between the first's claim and its retire: it waits on the claim.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AChangeWhoseVersionWasReplacedIsAConflictThatInsertsNothing()
    {
        var first = await UsersHost.Create(fixture);
        var second = await UsersHost.Create(fixture);
        var user = await first.Seed();
        List<Dictionary<string, object?>> afterSecond = [];
        first.Gateway.OnClaiming = async () =>
        {
            ShouldSucceed((await Audience(second, user, UsersHost.Cyberdyne)).WithoutValue());
            afterSecond = await Versions(user);
        };

        var refused = await Audience(first, user, null);

        await ShouldBeRefusedAndLeave(refused.WithoutValue(), first, user, afterSecond);
        (await Current(user))["AudienceTenantId"].ShouldBe(UsersHost.Cyberdyne);

        var sentAgain = await Audience(first, user, null);
        ShouldSucceed(sentAgain.WithoutValue());
        (await Current(user))["AudienceTenantId"].ShouldBeNull();
    }

    // The second has claimed and written the user and holds its commit when the first claims it (FDW-9487). The first's claim waits on the
    // second's locks and goes on when the second commits. A second that replaced the domain row is found by the claim; one that replaced only
    // the user's record is found by the retire, which runs after the claim.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AChangeThatWaitsForAnotherIsAConflictThatInsertsNothing(bool secondReplacesTheDomainRow)
    {
        var first = await UsersHost.Create(fixture);
        var second = await UsersHost.Create(fixture);
        var user = await first.Seed();
        var (holding, release) = HoldsItsCommit(second);
        Task<Result<IUserImplementationConfiguration>>? secondChange = null;
        first.Gateway.OnClaiming = async () =>
        {
            secondChange = secondReplacesTheDomainRow ? Email(second, user, "new@example.test") : Audience(second, user, UsersHost.Cyberdyne);
            await holding.Task.WaitAsync(Limit, TestContext.Current.CancellationToken);
        };

        var firstChange = Audience(first, user, null);
        await ReleaseOnceOneWaits(release);
        var refused = await firstChange;

        ShouldSucceed((await secondChange.ShouldNotBeNull()).WithoutValue());
        refused.IsFailure.ShouldBeTrue();
        refused.Messages.ShouldContain(m => m.Code!.EndsWith(secondReplacesTheDomainRow ? MemberReplaced : VersionReplaced, StringComparison.Ordinal));
        first.Gateway.Errors.ShouldBeEmpty();
        second.Gateway.Errors.ShouldBeEmpty();
        (await Versions(user)).Count.ShouldBe(2);
        var current = await Current(user);
        current["AudienceTenantId"].ShouldBe(secondReplacesTheDomainRow ? UsersHost.Larosai : UsersHost.Cyberdyne);
        current["Email"].ShouldBe(secondReplacesTheDomainRow ? "new@example.test" : "old@example.test");
    }

    // The first starts while the second has replaced the domain row and has not committed, so its reads meet the second's locks. The user
    // exists throughout: it is never answered as missing. It either goes on from the new row or is a conflict, and the new email stays.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AChangeThatStartsWhileTheDomainRowIsBeingReplacedNeverSaysThereIsNoSuchUser()
    {
        var first = await UsersHost.Create(fixture);
        var second = await UsersHost.Create(fixture);
        var user = await first.Seed();
        var (holding, release) = HoldsItsCommit(second);
        var secondChange = Email(second, user, "new@example.test");
        await holding.Task.WaitAsync(Limit, TestContext.Current.CancellationToken);

        var firstChange = Audience(first, user, null);
        await ReleaseOnceOneWaits(release);
        var answered = await firstChange;

        ShouldSucceed((await secondChange).WithoutValue());
        FailureCategory.IsMissing(answered).ShouldBeFalse();
        first.Gateway.Errors.ShouldBeEmpty();
        second.Gateway.Errors.ShouldBeEmpty();
        var current = await Current(user);
        current["Email"].ShouldBe("new@example.test");
        if (answered.HasSucceeded(out _))
        {
            current["AudienceTenantId"].ShouldBeNull();
            return;
        }

        answered.Messages.ShouldContain(m =>
            m.Code!.EndsWith(VersionReplaced, StringComparison.Ordinal) || m.Code.EndsWith(ChangedWhileRead, StringComparison.Ordinal));
        current["AudienceTenantId"].ShouldBe(UsersHost.Larosai);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AChangeToNoUserOrADeletedOneIsMissingAndInsertsNothing()
    {
        var host = await UsersHost.Create(fixture);
        var user = await host.Seed();
        ShouldSucceed(await host.Users.Delete(user, TestContext.Current.CancellationToken));
        var before = await fixture.Rows("SELECT RowId FROM usr.Users UNION ALL SELECT RowId FROM usr.UsersConfiguration");

        foreach (var id in new[] { user, Guid.CreateVersion7() })
        {
            var refused = await Audience(host, id, null);

            refused.IsFailure.ShouldBeTrue();
            FailureCategory.IsMissing(refused).ShouldBeTrue(refused.CurrentMessage);
            var read = await host.Users.GetUncached(id, TestContext.Current.CancellationToken);
            ShouldSucceed(read.WithoutValue());
            read.ShouldHaveSucceeded().ShouldBeNull();
        }

        (await fixture.Rows("SELECT RowId FROM usr.Users UNION ALL SELECT RowId FROM usr.UsersConfiguration")).Count.ShouldBe(before.Count);
        host.Gateway.Errors.ShouldBeEmpty();
    }

    // A failure shows its own message, which the value of a failed result does not.
    private static void ShouldSucceed(Result result) => result.IsSuccess.ShouldBeTrue(result.CurrentMessage);

    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    private static Task<Result<IUserImplementationConfiguration>> Audience(UsersHost host, Guid user, Guid? audience)
        => Change(host, user, stored => stored.AudienceTenantId = audience);

    private static Task<Result<IUserImplementationConfiguration>> Email(UsersHost host, Guid user, string email)
        => Change(host, user, stored => stored.Email = email);

    private static Task<Result<IUserImplementationConfiguration>> Count(UsersHost host, Guid user)
        => Change(host, user, stored => stored.FailedLoginCount++);

    private static Task<Result<IUserImplementationConfiguration>> Change(
        UsersHost host, Guid user, Action<IUserImplementationConfiguration> change)
        => host.Users.Change(
            user,
            stored =>
            {
                change(stored);
                return Result.Succeeded();
            },
            TestContext.Current.CancellationToken);

    // The host's next commit waits until it is released, and says when it has got there.
    private static (TaskCompletionSource Holding, TaskCompletionSource Release) HoldsItsCommit(UsersHost host)
    {
        var holding = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        host.Gateway.OnCommitting = async () =>
        {
            holding.SetResult();
            await release.Task.WaitAsync(Limit, TestContext.Current.CancellationToken);
        };
        return (holding, release);
    }

    private async Task ShouldBeRefusedAndLeave(
        Result refused, UsersHost host, Guid user, List<Dictionary<string, object?>> expected)
    {
        refused.IsFailure.ShouldBeTrue();
        refused.Messages.ShouldContain(m => m.Code!.EndsWith(VersionReplaced, StringComparison.Ordinal));
        host.Gateway.Errors.ShouldBeEmpty();

        // The same rows as before, the same one current, and no other.
        expected.Count.ShouldBe(2);
        var versions = await Versions(user);
        versions.Select(version => (version["RowId"], version["IsCurrent"])).ShouldBe(
            expected.Select(version => (version["RowId"], version["IsCurrent"])));
        versions.Count(version => version["IsCurrent"] is true).ShouldBe(1);
    }

    // Every version of the user's record, under whichever version of its domain row, the oldest first.
    private Task<List<Dictionary<string, object?>>> Versions(Guid user)
        => fixture.Rows(
            "SELECT c.RowId, c.IsCurrent FROM usr.UsersConfiguration c JOIN usr.Users u ON u.RowId = c.UsersRowId WHERE u.Id = @id ORDER BY c.RowId",
            ("@id", user));

    private async Task<Dictionary<string, object?>> Current(Guid user)
        => (await fixture.Rows(
            "SELECT c.*, u.Email FROM usr.UsersConfiguration c JOIN usr.Users u ON u.RowId = c.UsersRowId "
            + "WHERE u.Id = @id AND u.IsCurrent = 1 AND c.IsCurrent = 1",
            ("@id", user))).ShouldHaveSingleItem();

    // Lets the held host go once another waits on a lock in this database. The held one goes either way, so a failure here does not hang it.
    private async Task ReleaseOnceOneWaits(TaskCompletionSource release)
    {
        try
        {
            var until = DateTimeOffset.UtcNow + Limit;
            while (!await OneWaits())
            {
                DateTimeOffset.UtcNow.ShouldBeLessThan(until, "no request waited on a lock, so the two changes did not overlap");
                await Task.Delay(50, TestContext.Current.CancellationToken);
            }
        }
        finally
        {
            release.SetResult();
        }
    }

    private async Task<bool> OneWaits()
        => (await fixture.Rows(
            "SELECT TOP (1) request_session_id FROM sys.dm_tran_locks WHERE resource_database_id = DB_ID() AND request_status = 'WAIT'")).Count > 0;
}
