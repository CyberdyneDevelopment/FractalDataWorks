using System;
using System.Buffers.Text;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>Makes, signs in and deletes the first administrator of a scenario's own tenant (FDW-11063).</summary>
internal static class FirstAdministratorCalls
{
    private const string Routes = "/api/v1";
    private const string SignInRole = "PasswordSignIn";
    private const string SignInFlow = "PasswordLogin";

    // A first password must be changed before the first sign-in. Both passwords are random and are in no message.
    internal static async Task<(Guid Id, string Token)> Make(ScenarioState state, string username, CancellationToken cancellationToken)
    {
        var first = NewPassword();
        var password = NewPassword();
        var answer = await NewTenantCalls.Send(state, NewTenantCalls.AdministratorToken, HttpMethod.Post, "/users", new
        {
            username, signInMethods = new { password = new { initialPassword = first } }, roles = new[] { SignInRole },
        }, cancellationToken).ConfigureAwait(false);
        answer.Status.ShouldBe(201, answer.Body);
        var changed = await SendAnonymous(state, "/auth/password", new { username, currentPassword = first, newPassword = password }, cancellationToken).ConfigureAwait(false);
        changed.Status.ShouldBeOneOf([200, 204], changed.Body);
        using var made = answer.Json();
        return (made.RootElement.GetProperty("id").GetGuid(), await SignIn(state, username, password, cancellationToken).ConfigureAwait(false));
    }

    internal static Task<Answer> Delete(ScenarioState state, string username, CancellationToken cancellationToken) =>
        NewTenantCalls.Send(state, NewTenantCalls.AdministratorToken, HttpMethod.Delete, $"/users/{username}", null, cancellationToken);

    // The answer holds a token, so a failed check shows the status only.
    private static async Task<string> SignIn(ScenarioState state, string username, string password, CancellationToken cancellationToken)
    {
        var answer = await SendAnonymous(state, "/auth/login", new { username, password, flowName = SignInFlow }, cancellationToken).ConfigureAwait(false);
        answer.Status.ShouldBe(200);
        using var signedIn = answer.Json();
        return signedIn.RootElement.GetProperty("accessToken").GetString().ShouldNotBeNull();
    }

    private static Task<Answer> SendAnonymous(ScenarioState state, string route, object body, CancellationToken cancellationToken) =>
        state.SendWithoutTokenAsync(HttpMethod.Post, $"{Routes}{route}", JsonSerializer.Serialize(body), cancellationToken);

    private static string NewPassword() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(24));
}
