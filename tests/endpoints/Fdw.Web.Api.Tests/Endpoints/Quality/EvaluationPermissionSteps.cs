using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Endpoints.Evaluations;
using Fdw.Operations.Evaluations;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Reqnroll;
using Xunit;

namespace Fdw.Web.Api.Tests.Endpoints.Quality;

/// <summary>
/// The steps of EvaluationPermissions.feature (FDW-9867): the permissions the real types declare, the policy a route states over them, and the check
/// <see cref="EvaluationAccess"/> makes of a call. The authorization service answers as a policy does: by <see cref="PermissionCoverage"/> over what the caller holds.
/// </summary>
[Binding]
internal sealed class EvaluationPermissionSteps
{
    private readonly DefaultHttpContext _context = new();
    private Result? _answer;

    [Given("a caller who holds {string}")]
    public void ACallerWhoHolds(string held)
    {
        var permissions = held.Split(", ");
        var authorization = new Mock<IAuthorizationService>();
        authorization
            .Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object?>(), It.IsAny<string>()))
            .ReturnsAsync((ClaimsPrincipal _, object? _, string permission) =>
                PermissionCoverage.Covers(permissions, permission) ? AuthorizationResult.Success() : AuthorizationResult.Failed());
        _context.RequestServices = new ServiceCollection().AddSingleton(authorization.Object).BuildServiceProvider();
    }

    [When("the caller asks to read an evaluation of the type {string}")]
    public Task AsksToRead(string type) => Asks(type, EvaluationPermissions.Read);

    [When("the caller asks to write an evaluation of the type {string}")]
    public Task AsksToWrite(string type) => Asks(type, EvaluationPermissions.Write);

    [When("the caller asks to delete an evaluation of the type {string}")]
    public Task AsksToDelete(string type) => Asks(type, EvaluationPermissions.Delete);

    [Then("the call is admitted: {word}")]
    public void TheCallIsAdmitted(string admitted) =>
        Assert.Equal(bool.Parse(admitted), Assert.IsAssignableFrom<Result>(_answer).IsSuccess);

    [Then("the refusal states the permission {string} and is answered {int}")]
    public void TheRefusalStates(string permission, int status)
    {
        var refused = Assert.IsAssignableFrom<Result>(_answer);
        Assert.True(refused.IsFailure);
        var (answered, problem) = ResultHttpStatusMapper.Map(refused, _context);
        Assert.Equal(status, answered);
        Assert.Contains($"'{permission}'", problem.Detail, StringComparison.Ordinal);
    }

    [Then("of the types {string} the caller reads {string}")]
    public async Task TheCallerReads(string types, string read)
    {
        var held = await EvaluationAccess.TypesHeld(_context, Types(types), EvaluationPermissions.Read, NullLogger<EvaluationPermissionSteps>.Instance);
        Assert.Equal(read.Split(", ").Order(StringComparer.Ordinal), held.Order(StringComparer.Ordinal));
    }

    [Then("the types state these permissions:")]
    public static void TheTypesState(DataTable expected) =>
        Assert.All(expected.Rows, row =>
        {
            var type = Type(row["type"]);
            Assert.Equal(
                (row["read"], row["write"], row["delete"]),
                (Stated(type, EvaluationPermissions.Read), Stated(type, EvaluationPermissions.Write), Stated(type, EvaluationPermissions.Delete)));
        });

    [Then("the read policy over the types {string} is {string}")]
    public static void TheReadPolicy(string types, string policy) => Assert.Equal(policy, EvaluationPermissions.AnyOf(Types(types), EvaluationPermissions.Read));

    [Then("the delete policy over the types {string} is {string}")]
    public static void TheDeletePolicy(string types, string policy) => Assert.Equal(policy, EvaluationPermissions.AnyOf(Types(types), EvaluationPermissions.Delete));

    private async Task Asks(string type, string setting) => _answer = await EvaluationAccess.Require(_context, type, setting, NullLogger<EvaluationPermissionSteps>.Instance);

    private static IEvaluationType Type(string name) => Assert.IsAssignableFrom<IEvaluationType>(EvaluationTypes.ByName(name));

    private static IReadOnlyList<IEvaluationType> Types(string names) => [.. names.Split(", ").Select(Type)];

    private static string Stated(IEvaluationType type, string setting)
    {
        var stated = EvaluationPermissions.Of(type, setting, NullLogger<EvaluationPermissionSteps>.Instance);
        Assert.True(stated.IsSuccess, stated.CurrentMessage);
        return stated.ShouldHaveSucceeded();
    }
}
