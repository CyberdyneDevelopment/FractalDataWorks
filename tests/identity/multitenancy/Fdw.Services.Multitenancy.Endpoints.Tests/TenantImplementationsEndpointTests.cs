using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Services.Multitenancy.Endpoints.Tests;

/// <summary>FDW-9989: the console asks the API which implementations a tenant may be created as.</summary>
public sealed class TenantImplementationsEndpointTests
{
    private sealed class ListImplementations() : ListTenantImplementationsEndpointBase(NullLogger.Instance)
    {
        protected override void ConfigureEndpoint() => AllowAnonymous();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task TheListHoldsNormalAndSystemWithWhatEachMeansAndNeverTheGlobal()
    {
        var endpoint = Factory.Create<ListImplementations>();

        await endpoint.HandleAsync(CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(200);
        endpoint.Response.Implementations.Select(implementation => implementation.Name).OrderBy(name => name, System.StringComparer.Ordinal).ShouldBe(["Normal", "System"]);
        var normal = endpoint.Response.Implementations.Single(implementation => implementation.Name == "Normal");
        normal.IsSelectable.ShouldBeTrue();
        normal.IsPermanent.ShouldBeFalse();
        normal.Description.ShouldNotBeNullOrWhiteSpace();
        var system = endpoint.Response.Implementations.Single(implementation => implementation.Name == "System");
        system.IsSelectable.ShouldBeFalse();
        system.IsPermanent.ShouldBeTrue();
    }
}
