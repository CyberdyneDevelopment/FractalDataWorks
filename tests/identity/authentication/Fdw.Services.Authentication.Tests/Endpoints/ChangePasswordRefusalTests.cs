using System.IO;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Models;
using Fdw.Services.Authentication.Endpoints;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Authentication.Tests.Endpoints;

/// <summary>
/// POST /users/me/password answers a wrong current password with 400, and any other failure as itself (FDW-10709).
/// </summary>
[Trait("Priority", "P0")]
[Trait("Category", "Authentication")]
public sealed class ChangePasswordRefusalTests
{
    private sealed class Probe(Result change) : ChangePasswordEndpointBase(NullLogger<ChangePasswordEndpointBase>.Instance)
    {
        protected override Task<Result> PerformChangePassword(string username, string currentPassword, string newPassword, CancellationToken ct)
            => Task.FromResult(change);
    }

    [Theory]
    [InlineData("TEST-50001", 400)]
    [InlineData("TEST-71000", 502)]
    public async Task AFailedChangeIsAnsweredWithTheStatusOfItsReason(string code, int status)
    {
        Result change = Failure.From(new GenericMessage(MessageSeverity.Error, "the change failed", code, "Test"));
        var endpoint = Factory.Create<Probe>(
            ctx =>
            {
                ctx.Response.Body = new MemoryStream();
                ctx.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "ada")], "test", ClaimTypes.Name, ClaimTypes.Role));
            },
            change);

        await endpoint.HandleAsync(new ChangePasswordRequest { CurrentPassword = "Current#Pass1", NewPassword = "Changed#Pass1" }, TestContext.Current.CancellationToken);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(status);
    }
}
