using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Claims;
using System.Text.Json;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Claims.Abstractions;
using Fdw.Web.RestEndpoints.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Reqnroll;

namespace Fdw.Web.RestEndpoints.Tests.Steps;

/// <summary>
/// The steps of AnonymousRouteTargets.feature (FDW-9803): the target check run on a call whose routed endpoint admits anonymous calls, or does not,
/// for the verb served. The endpoint's anonymous verbs are set through FastEndpoints' own <see cref="EndpointDefinition.AllowAnonymous(global::FastEndpoints.Http[])"/>.
/// </summary>
[Binding]
internal sealed class AnonymousRouteTargetsSteps
{
    private const string Tenant = "6f1c2d4e-0b7a-4c5e-9d3f-2a8b1c0e7f64";

    private EndpointDefinition? _definition;
    private HttpContext? _served;

    /// <summary>A request that declares the tenant it acts on, as RST's project requests declare theirs.</summary>
    public sealed class TenantTargetRequest
    {
        [AuthorizationTarget("tenant")]
        public Guid TenantId { get; set; }
    }

    [Given("an endpoint whose request declares a tenant target")]
    public void AnEndpointWhoseRequestDeclaresATenantTarget()
        => _definition = new EndpointDefinition(typeof(AnonymousRouteTargetsSteps), typeof(TenantTargetRequest), typeof(object));

    [Given("the endpoint admits anonymous calls for every verb")]
    public void TheEndpointAdmitsAnonymousCallsForEveryVerb() => _definition!.AllowAnonymous();

    [Given("the endpoint admits anonymous calls for GET only")]
    public void TheEndpointAdmitsAnonymousCallsForGetOnly() => _definition!.AllowAnonymous(global::FastEndpoints.Http.GET);

    [Given("the endpoint does not admit anonymous calls")]
    public void TheEndpointDoesNotAdmitAnonymousCalls() => _definition!.AnonymousVerbs.ShouldBeNull();

    // DefaultHttpContext's own principal: one identity with no authentication type, what a call without a credential carries past authentication.
    [When("a call that carries no credential is served by {word}")]
    public Task ACallThatCarriesNoCredentialIsServedBy(string verb) => Serve(verb, null);

    [When("a call whose credential has the authentication type {string} is served by {word}")]
    public Task ACallWhoseCredentialHasTheAuthenticationTypeIsServedBy(string authenticationType, string verb)
        => Serve(verb, new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "42")], authenticationType)));

    [Then("the target check lets the call through")]
    public void TheTargetCheckLetsTheCallThrough()
    {
        _served!.Response.StatusCode.ShouldBe(StatusCodes.Status200OK);
        _served.Response.Body.Length.ShouldBe(0);
    }

    [Then("the target check refuses the call with {int} and the code {string}")]
    public async Task TheTargetCheckRefusesTheCallWith(int status, string code)
    {
        _served!.Response.StatusCode.ShouldBe(status);
        _served.Response.Body.Position = 0;
        using var body = await JsonDocument.ParseAsync(_served.Response.Body, cancellationToken: TestContext.Current.CancellationToken);
        body.RootElement.GetProperty("code").GetString().ShouldBe(code);
    }

    private async Task Serve(string verb, ClaimsPrincipal? caller)
    {
        var http = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddLogging().BuildServiceProvider(),
        };
        if (caller is not null)
        {
            http.User = caller;
        }

        http.Request.Method = verb;
        http.Request.Path = "/tenants/" + Tenant;
        http.Response.Body = new MemoryStream();
        http.SetEndpoint(new Endpoint(requestDelegate: null, new EndpointMetadataCollection(Metadata(verb)), displayName: "route"));

        var context = new Mock<IPreProcessorContext>();
        context.Setup(c => c.HttpContext).Returns(http);
        context.Setup(c => c.Request).Returns(new TenantTargetRequest { TenantId = Guid.Parse(Tenant) });

        await new AuthorizationTargetPreProcessor().PreProcessAsync(context.Object, TestContext.Current.CancellationToken);
        _served = http;
    }

    // The metadata of the route FastEndpoints maps for one verb: the definition, and the anonymous mark when the definition's anonymous verbs hold
    // that verb, as its route mapping adds it (RouteHandlerBuilder.AllowAnonymous for each verb in AnonymousVerbs).
    private List<object> Metadata(string verb)
    {
        List<object> metadata = [_definition!];
        if (_definition!.AnonymousVerbs is { } anonymous && Array.Exists(anonymous, held => string.Equals(held, verb, StringComparison.Ordinal)))
        {
            metadata.Add(new AllowAnonymousAttribute());
        }

        return metadata;
    }
}
