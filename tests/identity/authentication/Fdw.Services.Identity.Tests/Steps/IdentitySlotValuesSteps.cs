using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Identity.Abstractions;
using Fdw.Services.Identity.JwtAssertion;
using Moq;
using Shouldly;
using Fdw.Services.Data.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Reqnroll;

namespace Fdw.Services.Identity.Tests.Steps;

/// <summary>
/// The steps of IdentitySlotValues.feature (FDW-8433): the identity provider reads a stored row and builds the identity; the
/// implementation provider records the configuration it was handed.
/// </summary>
/// <remarks>The scenarios set a placeholder variable, which is process-wide, so the feature does not run beside others.</remarks>
[Binding]
internal sealed class IdentitySlotValuesSteps : IDisposable
{
    private const string Variable = "services__etl__assertion_file";

    // The variable a scenario may set, with its value before the scenario: what Dispose puts back.
    private readonly (string Name, string? Value) _before = (Variable, Environment.GetEnvironmentVariable(Variable));
    private JwtAssertionConfiguration? _stored;
    private JwtAssertionConfiguration? _built;
    private IGenericResult<IIdentityService>? _result;

    public IdentitySlotValuesSteps() => Environment.SetEnvironmentVariable(Variable, null);

    public void Dispose() => Environment.SetEnvironmentVariable(_before.Name, _before.Value);

    [Given("the environment states {string} as {string}")]
    public void EnvironmentStates(string name, string value)
    {
        name.ShouldBe(_before.Name);
        Environment.SetEnvironmentVariable(name, value);
    }

    [Given("a stored identity {string} whose assertion location is {string}")]
    public void Stored(string name, string stated)
        => _stored = new JwtAssertionConfiguration
        {
            Id = Guid.CreateVersion7(),
            Name = name,
            Domain = "Identity",
            Implementation = "Recording",
            AssertionLocation = stated,
        };

    [When("the identity {string} is resolved")]
    public async Task Resolve(string name)
    {
        var rows = new Mock<IDomainConfigurationProvider<IIdentityServiceImplementationConfiguration>>();
        rows.Setup(r => r.Get(name, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IIdentityServiceImplementationConfiguration>.Success(Row()));

        var implementation = new Mock<IImplementationServiceProvider<IIdentityService, IIdentityServiceImplementationConfiguration>>();
        implementation.Setup(i => i.Create(It.IsAny<IIdentityServiceImplementationConfiguration>(), It.IsAny<CancellationToken>()))
            .Callback<IIdentityServiceImplementationConfiguration, CancellationToken>((configuration, _) => _built = configuration.ShouldBeOfType<JwtAssertionConfiguration>())
            .ReturnsAsync(GenericResult<IIdentityService>.Success(new Mock<IIdentityService>().Object));

        var domain = new IdentityServiceProvider(NullLogger<IdentityServiceProvider>.Instance, new SlotValues());
        domain.Register(rows.Object).IsSuccess.ShouldBeTrue();
        domain.Register("Recording", () => implementation.Object).IsSuccess.ShouldBeTrue();

        _result = await domain.Get(name, CancellationToken.None);
    }

    [Then("the identity is built with the assertion location {string}")]
    public void BuiltWith(string value)
    {
        Result().IsSuccess.ShouldBeTrue(Result().CurrentMessage);
        _built.ShouldNotBeNull().AssertionLocation.ShouldBe(value);
    }

    [Then("the stored identity row still states the assertion location {string}")]
    public void StoredStill(string value) => Row().AssertionLocation.ShouldBe(value);

    [Then("resolving fails and says {string}")]
    public void FailsAndSays(string text)
    {
        var result = Result();
        result.IsFailure.ShouldBeTrue();
        string.Join(" | ", result.Messages.Select(message => message.Message)).ShouldContain(text, Case.Sensitive);
    }

    [Then("no identity is built")]
    public void NothingBuilt() => _built.ShouldBeNull();

    private JwtAssertionConfiguration Row() => _stored ?? throw new InvalidOperationException("The scenario states no row.");

    private IGenericResult<IIdentityService> Result() => _result ?? throw new InvalidOperationException("The scenario reads the result before it resolved.");
}
