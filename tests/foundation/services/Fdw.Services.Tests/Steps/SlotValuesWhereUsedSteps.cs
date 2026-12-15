using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data;
using Fdw.Services.Data.Configuration;
using Moq;
using Reqnroll;
using Shouldly;

namespace Fdw.Services.Tests.Steps;

/// <summary>
/// The steps of SlotValuesWhereUsed.feature (FDW-8433): a domain provider reads a stored row and builds its member; the implementation provider
/// records the configuration it was handed.
/// </summary>
/// <remarks>The scenarios set <c>APP_SLOT_FILE</c> and placeholder variables, which are process-wide, so the feature does not run beside others.</remarks>
[Binding]
internal sealed class SlotValuesWhereUsedSteps : IDisposable
{
    private const string RowName = "Relay";

    private static readonly string[] Variables = [SlotFile.EnvironmentVariableName, "services__etl__address", "SLOTVALUE_ADDRESS", "SLOTVALUE_NOTE"];

    // The variables a scenario may set, each with its value before the scenario: what Dispose puts back.
    private readonly Dictionary<string, string?> _previous =
        Variables.ToDictionary(variable => variable, variable => Environment.GetEnvironmentVariable(variable), StringComparer.Ordinal);
    private readonly string _slotFile = Path.Combine(Path.GetTempPath(), $"slotvalues-{Guid.NewGuid():N}.json");
    private readonly SlotTestConfiguration _stored = new() { Id = Guid.NewGuid(), Name = RowName, Implementation = "Recording" };
    private bool _fills = true;
    private SlotTestConfiguration? _built;
    private IGenericResult<IGenericService>? _result;

    public SlotValuesWhereUsedSteps()
    {
        foreach (var variable in _previous.Keys)
            Environment.SetEnvironmentVariable(variable, null);
    }

    public void Dispose()
    {
        foreach (var (variable, value) in _previous)
            Environment.SetEnvironmentVariable(variable, value);
        File.Delete(_slotFile);
    }

    [Given("a slot file that states {string} as {string}")]
    public void SlotFileStates(string name, string value)
    {
        File.WriteAllText(_slotFile, JsonSerializer.Serialize(new Dictionary<string, string> { [name] = value }));
        Environment.SetEnvironmentVariable(SlotFile.EnvironmentVariableName, _slotFile);
    }

    [Given("no slot file")]
    public void NoSlotFile() => State(SlotFile.EnvironmentVariableName, null);

    [Given("the environment states {string} as {string}")]
    public void EnvironmentStates(string name, string value) => State(name, value);

    // Only a variable the scenario puts back may be set.
    private void State(string name, string? value)
    {
        _previous.Keys.ShouldContain(name);
        Environment.SetEnvironmentVariable(name, value);
    }

    [Given("a stored row whose address is {string}")]
    public void StoredAddress(string address) => _stored.Address = address;

    [Given("a stored row whose note is {string}")]
    public void StoredNote(string note) => _stored.Note = note;

    [Given("a domain that fills no placeholders")]
    public void DomainThatFillsNone() => _fills = false;

    [When("the domain builds the row's member")]
    public async Task Build()
    {
        var rows = new Mock<IDomainConfigurationProvider<SlotTestConfiguration>>();
        rows.Setup(r => r.Get(RowName, It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<SlotTestConfiguration>.Success(_stored));

        var implementation = new Mock<IImplementationServiceProvider<IGenericService, SlotTestConfiguration>>();
        implementation.Setup(i => i.Create(It.IsAny<SlotTestConfiguration>(), It.IsAny<CancellationToken>()))
            .Callback<SlotTestConfiguration, CancellationToken>((configuration, _) => _built = configuration)
            .ReturnsAsync(GenericResult<IGenericService>.Success(new Mock<IGenericService>().Object));

        var domain = new SlotTestServiceProvider(_fills ? new SlotValues() : null);
        domain.Register(rows.Object).IsSuccess.ShouldBeTrue();
        domain.Register("Recording", () => implementation.Object).IsSuccess.ShouldBeTrue();

        _result = await domain.Get(RowName, CancellationToken.None);
    }

    [Then("the member is built with the address {string}")]
    public void BuiltWithAddress(string address) => Built().Address.ShouldBe(address);

    [Then("the member is built with the note {string}")]
    public void BuiltWithNote(string note) => Built().Note.ShouldBe(note);

    [Then("the stored row still states the address {string}")]
    public void StoredStill(string address)
    {
        _stored.Address.ShouldBe(address);
        Built().ShouldNotBeSameAs(_stored);
    }

    [Then("the member is built from the stored configuration itself")]
    public void BuiltFromStored() => Built().ShouldBeSameAs(_stored);

    [Then("building fails and says {string}")]
    public void FailsAndSays(string text)
    {
        var result = Result();
        result.IsFailure.ShouldBeTrue();
        string.Join(" | ", result.Messages.Select(message => message.Message)).ShouldContain(text, Case.Sensitive);
    }

    [Then("building fails with the code {word}")]
    public void FailsWithCode(string code)
    {
        var result = Result();
        result.IsFailure.ShouldBeTrue();
        result.Messages.Select(message => message.Code).ShouldContain(code);
    }

    [Then("nothing is built")]
    public void NothingBuilt() => _built.ShouldBeNull();

    private SlotTestConfiguration Built()
    {
        Result().IsSuccess.ShouldBeTrue(Result().CurrentMessage);
        return _built.ShouldNotBeNull();
    }

    private IGenericResult<IGenericService> Result() => _result ?? throw new InvalidOperationException("The scenario reads the result before it built.");
}
