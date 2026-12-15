using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.SecretManagers.Abstractions;
using Fdw.Services.Data.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Reqnroll;

namespace Fdw.Services.SecretManagers.Tests.Steps;

/// <summary>
/// The steps of SecretManagerSlotValues.feature (FDW-8433): the secret manager provider reads a stored row and builds the secret manager; the
/// implementation provider records the configuration it was handed.
/// </summary>
/// <remarks>The scenarios set a placeholder variable, which is process-wide, so the feature does not run beside others.</remarks>
[Binding]
internal sealed class SecretManagerSlotValuesSteps : IDisposable
{
    private const string Variable = "databases__devConfigurationDb";

    // The variable a scenario may set, with its value before the scenario: what Dispose puts back.
    private readonly (string Name, string? Value) _before = (Variable, Environment.GetEnvironmentVariable(Variable));
    private SlotSecretManagerConfiguration? _stored;
    private SlotSecretManagerConfiguration? _built;
    private IGenericResult<ISecretManager>? _result;

    public SecretManagerSlotValuesSteps() => Environment.SetEnvironmentVariable(Variable, null);

    public void Dispose() => Environment.SetEnvironmentVariable(_before.Name, _before.Value);

    [Given("the environment states {string} as {string}")]
    public void EnvironmentStates(string name, string value)
    {
        name.ShouldBe(_before.Name);
        Environment.SetEnvironmentVariable(name, value);
    }

    [Given("a stored secret manager {string} whose database is {string}")]
    public void Stored(string name, string stated)
        => _stored = new SlotSecretManagerConfiguration
        {
            Id = Guid.CreateVersion7(),
            Name = name,
            Domain = "SecretManager",
            Implementation = "Recording",
            Database = stated,
        };

    [When("the secret manager {string} is resolved")]
    public async Task Resolve(string name)
    {
        var rows = new Mock<IDomainConfigurationProvider<ISecretManagerImplementationConfiguration>>();
        rows.Setup(r => r.Get(name, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<ISecretManagerImplementationConfiguration>.Success(Row()));

        var implementation = new Mock<IImplementationServiceProvider<ISecretManager, ISecretManagerImplementationConfiguration>>();
        implementation.Setup(i => i.Create(It.IsAny<ISecretManagerImplementationConfiguration>(), It.IsAny<CancellationToken>()))
            .Callback<ISecretManagerImplementationConfiguration, CancellationToken>((configuration, _) => _built = configuration.ShouldBeOfType<SlotSecretManagerConfiguration>())
            .ReturnsAsync(GenericResult<ISecretManager>.Success(new Mock<ISecretManager>().Object));

        var domain = new SecretManagerProvider(NullLogger<SecretManagerProvider>.Instance, new SlotValues());
        domain.Register(rows.Object).IsSuccess.ShouldBeTrue();
        domain.Register("Recording", () => implementation.Object).IsSuccess.ShouldBeTrue();

        _result = await domain.Get(name, CancellationToken.None);
    }

    [Then("the secret manager is built with the database {string}")]
    public void BuiltWith(string value)
    {
        Result().IsSuccess.ShouldBeTrue(Result().CurrentMessage);
        _built.ShouldNotBeNull().Database.ShouldBe(value);
    }

    [Then("the stored secret manager row still states the database {string}")]
    public void StoredStill(string value) => Row().Database.ShouldBe(value);

    [Then("resolving fails and says {string}")]
    public void FailsAndSays(string text)
    {
        var result = Result();
        result.IsFailure.ShouldBeTrue();
        string.Join(" | ", result.Messages.Select(message => message.Message)).ShouldContain(text, Case.Sensitive);
    }

    [Then("no secret manager is built")]
    public void NothingBuilt() => _built.ShouldBeNull();

    private SlotSecretManagerConfiguration Row() => _stored ?? throw new InvalidOperationException("The scenario states no row.");

    private IGenericResult<ISecretManager> Result() => _result ?? throw new InvalidOperationException("The scenario reads the result before it resolved.");
}
