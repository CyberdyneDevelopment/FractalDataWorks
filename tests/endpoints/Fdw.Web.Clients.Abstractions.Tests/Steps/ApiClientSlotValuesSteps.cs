using System;
using System.Net.Http;
using System.Threading;
using Fdw.Results;
using Fdw.Schema.Clients;
using Fdw.Services.Abstractions;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Http;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Options;
using Moq;
using Reqnroll;
using Shouldly;

namespace Fdw.Web.Clients.Abstractions.Tests.Steps;

/// <summary>
/// The steps of ApiClientSlotValues.feature (FDW-8433): a host registers the schema client, and the HTTP client factory resolves its address from the
/// connection of that name.
/// </summary>
/// <remarks>The scenarios set a placeholder variable, which is process-wide, so the feature does not run beside others.</remarks>
[Binding]
internal sealed class ApiClientSlotValuesSteps : IDisposable
{
    private const string Variable = "ports__web";

    // The variable a scenario may set, with its value before the scenario: what Dispose puts back.
    private readonly (string Name, string? Value) _before = (Variable, Environment.GetEnvironmentVariable(Variable));
    private HttpConnectionConfiguration? _stored;
    private bool _fills = true;
    private Uri? _address;

    public ApiClientSlotValuesSteps() => Environment.SetEnvironmentVariable(Variable, null);

    public void Dispose() => Environment.SetEnvironmentVariable(_before.Name, _before.Value);

    [Given("the environment states {string} as {string}")]
    public void EnvironmentStates(string name, string value)
    {
        name.ShouldBe(_before.Name);
        Environment.SetEnvironmentVariable(name, value);
    }

    [Given("a host that fills no placeholders")]
    public void HostThatFillsNone() => _fills = false;

    [Given("the connection {string} declares the address {string}")]
    public void Declares(string name, string address)
        => _stored = new HttpConnectionConfiguration { Name = name, Domain = "Connection", Implementation = "Http", BaseUrl = address };

    [When("the client {string} is created")]
    public void Create(string name)
    {
        // The registration asks the connection provider for the platform's own row (FDW-9322), so the double is the reader too, as every provider of the framework is.
        var connections = new Mock<IConnectionConfigurationProvider>();
        connections.As<IPlatformOwnedReader<IConnectionImplementationConfiguration>>()
            .Setup(c => c.GetPlatformOwned(name, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IConnectionImplementationConfiguration>.Success(Stored()));

        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddSingleton(connections.Object);
        if (_fills)
            builder.Services.AddSingleton<ISlotValues>(new SlotValues());
        new SchemaClientType().Configure(builder);

        using var provider = builder.Services.BuildServiceProvider();
        using var client = new HttpClient();
        foreach (var action in provider.GetRequiredService<IOptionsMonitor<HttpClientFactoryOptions>>().Get(name).HttpClientActions)
            action(client);
        _address = client.BaseAddress;
    }

    [Then("the client's base address is {string}")]
    public void AddressIs(string address) => _address.ShouldBe(new Uri(address));

    [Then("the client has no base address")]
    public void NoAddress() => _address.ShouldBeNull();

    [Then("the stored connection still declares {string}")]
    public void StoredStill(string address) => Stored().BaseUrl.ShouldBe(address);

    private HttpConnectionConfiguration Stored() => _stored ?? throw new InvalidOperationException("The scenario states no connection.");
}
