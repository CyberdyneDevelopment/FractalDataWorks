using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Data.MsSql.Tests.RealMsSql;

/// <summary>
/// Two writes of one existing user at once, on a real SQL Server, through the real users provider (FDW-9418): a rename against a delete, and a
/// rename against a re-version (a change of the email, which the domain row holds). A rename saves the member's implementation rows before the
/// domain row's name, as a delete and a re-version write them, so none of the pairs takes the two tables in opposite order (FDW-9382). Each
/// round seeds a user and starts both writes together; the check is that no unit of either host was made the victim of a deadlock.
/// The database has ConfigurationDb's options on a server without optimized locking, where FDW-9487's deadlocks were seen: row versions on,
/// no accelerated recovery, no optimized locking. Each write claims the member first (FDW-9487), so the second waits holding nothing of it.
/// </summary>
[Collection(nameof(DataMsSqlTestCollection))]
public sealed class RealMsSqlMemberWriteOrderTests(ConfigurationDbOptionsUsersDatabaseFixture fixture) : IClassFixture<ConfigurationDbOptionsUsersDatabaseFixture>
{
    // SQL Server's number for the statement it ends because two requests wait on each other.
    private const int DeadlockVictim = 1205;

    private const int Rounds = 40;

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public Task ARenameAndADeleteOfOneMemberAtOnceAnswerNoDeadlock()
        => Race((host, user) => host.Users.Delete(user, TestContext.Current.CancellationToken));

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public Task ARenameAndAReVersionOfOneMemberAtOnceAnswerNoDeadlock()
        => Race(async (host, user) => (await host.Users.Change(
            user,
            stored =>
            {
                stored.Email = $"versioned-{Guid.CreateVersion7():N}@example.test";
                return Result.Succeeded();
            },
            TestContext.Current.CancellationToken)).WithoutValue());

    private async Task Race(Func<UsersHost, Guid, Task<Result>> against)
    {
        TestContext.Current.TestOutputHelper.ShouldNotBeNull().WriteLine(await fixture.RequireStatedOptions());
        var renaming = await UsersHost.Create(fixture);
        var racing = await UsersHost.Create(fixture);
        var withoutCode = new List<Result>();
        for (var round = 0; round < Rounds; round++)
        {
            var user = await renaming.Seed();
            var read = await renaming.Users.Get(user, TestContext.Current.CancellationToken);
            read.IsSuccess.ShouldBeTrue(read.CurrentMessage);

            var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var rename = Task.Run(
                async () =>
                {
                    await start.Task;
                    return (Result)await renaming.Users.Update(read.ShouldHaveSucceeded().ShouldNotBeNull(), "Users", "Users", $"renamed-{user:N}", TestContext.Current.CancellationToken);
                },
                TestContext.Current.CancellationToken);
            var other = Task.Run(
                async () =>
                {
                    await start.Task;
                    return await against(racing, user);
                },
                TestContext.Current.CancellationToken);
            start.SetResult();

            foreach (var answer in await Task.WhenAll(rename, other))
            {
                if (answer.IsFailure && answer.Messages.All(message => string.IsNullOrEmpty(message.Code)))
                    withoutCode.Add(answer);
            }
        }

        TestContext.Current.TestOutputHelper.ShouldNotBeNull().WriteLine($"{Rounds} rounds of two writes of one member");
        renaming.Gateway.Errors.Concat(racing.Gateway.Errors).Count(number => number == DeadlockVictim).ShouldBe(0);
        withoutCode.ShouldBeEmpty();
    }
}
