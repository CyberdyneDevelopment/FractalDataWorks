using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Data.Logging;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Reqnroll;
using Shouldly;

namespace Fdw.Services.Data.Endpoints.Tests.Bindings;

/// <summary>The steps of the statuses a route answers the refusals of a change of an owned path or container with (FDW-8486).</summary>
[Binding]
public sealed class OwnershipRefusalStatusSteps(OwnedWorkspaceWorld world)
{
    [When("^the route answers a tenant administrator outside the workspace who (.*)$")]
    public Task ATenantAdministrator(string change) => world.Answer(OwnedWorkspaceCaller.TenantAdministrator, change);

    [When("^the route answers a caller without the store's write permission who (.*)$")]
    public Task ACallerWithoutTheStoresWritePermission(string change) => world.Answer(OwnedWorkspaceCaller.StoreReader, change);

    [When("^the route answers a caller who is not signed in who (.*)$")]
    public Task ACallerWhoIsNotSignedIn(string change) => world.Answer(OwnedWorkspaceCaller.NotSignedIn, change);

    [When("a data store writer outside the workspace reads what they may do with the container")]
    public Task ADataStoreWriterReadsTheirRights() => world.ReadRights(OwnedWorkspaceCaller.StoreWriter);

    [Then("the answer is {int} with the code {string}")]
    public void TheAnswerIs(int status, string code) => world.Answered.ShouldBe(new OwnedWorkspaceAnswer(status, code));

    [Then("the read answers that the caller may not release it")]
    public void TheCallerMayNotReleaseIt() => world.Standing.ShouldNotBeNull().MayReleaseOwner.ShouldBeFalse();

    [Then("a host answers the owner rule's refusal with {int} and the code {string}")]
    public static void AHostAnswersTheOwnerRulesRefusal(int status, string code)
    {
        var (answered, problem) = ResultHttpStatusMapper.Map(
            Failure.From(DataStoreItemOwnershipLog<OwnershipRefusalStatusSteps>.OwnerRuleRefused(NullLogger<OwnershipRefusalStatusSteps>.Instance, "SharedFeeds/vendor/AcmeFeed", "VendorTeam")),
            new DefaultHttpContext());

        answered.ShouldBe(status);
        problem.Extensions["code"].ShouldBe(code);
    }
}
