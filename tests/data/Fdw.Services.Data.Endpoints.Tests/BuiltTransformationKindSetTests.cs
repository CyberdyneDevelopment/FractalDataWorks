using System.Collections.Generic;
using System.Threading.Tasks;
using System.Linq;
using System.Threading;
using Fdw.Results;
using Fdw.Data.Transformations.Configuration;
using Fdw.Services.Data.Clients.Models;
using Fdw.Services.Data.Endpoints;
using Fdw.Services.Settings;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Endpoints.Tests;

/// <summary>
/// FDW-1240: the Built kind takes either results or table outputs, builds and stores a set the engine accepts, refuses a set
/// whose output reads a name it cannot see, keeps the stored set when a change leaves it out, and describes it on a read.
/// </summary>
public sealed class BuiltTransformationKindSetTests
{
    private static TransformationKindContext Context()
    {
        var settings = new Mock<IEffectiveSettingsProvider> { DefaultValueProvider = global::Fdw.Tests.UnstatedSettingsProvider.Instance };
        settings.Setup(s => s.Read<int>(SettingDefinitions.MaxCalculationResults, null, null, It.IsAny<CancellationToken>())).ReturnsAsync(Result<StatedSetting<int>>.Succeeded(StatedSetting<int>.Of(500)));
        settings.Setup(s => s.Read<int>(SettingDefinitions.MaxCalculationNodes, null, null, It.IsAny<CancellationToken>())).ReturnsAsync(Result<StatedSetting<int>>.Succeeded(StatedSetting<int>.Of(20000)));
        settings.Setup(s => s.Read<int>(SettingDefinitions.MaxCalculationDepth, null, null, It.IsAny<CancellationToken>())).ReturnsAsync(Result<StatedSetting<int>>.Succeeded(StatedSetting<int>.Of(32)));
        settings.Setup(s => s.Read<int>(SettingDefinitions.MaxSetOutputRows, null, null, It.IsAny<CancellationToken>())).ReturnsAsync(Result<StatedSetting<int>>.Succeeded(StatedSetting<int>.Of(1000)));
        settings.Setup(s => s.Read<int>(SettingDefinitions.MaxSetLookupRows, null, null, It.IsAny<CancellationToken>())).ReturnsAsync(Result<StatedSetting<int>>.Succeeded(StatedSetting<int>.Of(1000)));
        return new TransformationKindContext(settings.Object, NullLogger<TransformationKindContext>.Instance);
    }

    private static BuiltFormulaNodePayload Field(string name) => new() { Op = "Field", Name = name };

    private static List<TransformationInputPayload> Inputs() => [new() { Name = "pct", ValueType = "Number" }];

    private static List<TableInputPayload> Tables() =>
    [
        new() { Name = "Trades", Columns = [new() { Name = "TradeId", ValueType = "Text" }, new() { Name = "Notional", ValueType = "Number" }] },
    ];

    private static List<TableOutputPayload> Outputs(string reads = "Notional") =>
    [
        new()
        {
            Name = "Fees",
            Rows = new RowSourcePayload { Kind = "Each", Table = "Trades" },
            Columns =
            [
                new() { Name = "TradeId", Kind = "Copy", Source = "TradeId" },
                new() { Name = "Amount", Kind = "Formula", Formula = new BuiltFormulaNodePayload { Op = "Multiply", Operands = [Field(reads), Field("pct")] } },
            ],
        },
    ];

    private static CreateTransformationRequest Create(List<TableOutputPayload>? outputs = null) =>
        new() { Name = "FeeSet", Implementation = "Built", Inputs = Inputs(), TableInputs = Tables(), TableOutputs = outputs ?? Outputs() };

    [Fact]
    public async Task ACreateWithTableOutputsBuildsAConfigurationHoldingTheSet()
    {
        var prepared = await new BuiltTransformationKind().Prepare(Create(), Context(), TestContext.Current.CancellationToken);

        prepared.HasSucceeded(out var preparedValue).ShouldBeTrue(prepared.CurrentMessage);
        var built = preparedValue.ShouldBeOfType<BuiltTransformationConfiguration>();
        built.TableInputs.Single().Name.ShouldBe("Trades");
        built.TableOutputs.Single().Name.ShouldBe("Fees");
        built.Outputs.ShouldBeEmpty();
    }

    [Fact]
    public async Task ResultsAndTableOutputsTogetherAreRefused()
    {
        var request = Create();
        request.Results = [new() { Name = "total", IsKept = true, Formula = Field("pct") }];

        var refused = await new BuiltTransformationKind().Prepare(request, Context(), TestContext.Current.CancellationToken);

        refused.IsFailure.ShouldBeTrue();
        refused.CurrentMessage.ShouldNotBeNull().ShouldContain("FeeSet");
    }

    [Fact]
    public async Task TableInputsOrDerivedValuesWithoutTableOutputsAreRefusedNamingTheMember()
    {
        var kind = new BuiltTransformationKind();

        var tables = await kind.Prepare(new CreateTransformationRequest { Name = "T", Implementation = "Built", Inputs = Inputs(), Results = [new() { Name = "x", Formula = Field("pct") }], TableInputs = Tables() }, Context(), TestContext.Current.CancellationToken);
        var derived = await kind.Prepare(new CreateTransformationRequest { Name = "T", Implementation = "Built", Inputs = Inputs(), Results = [new() { Name = "x", Formula = Field("pct") }], Derived = [new() { Name = "d", Kind = "Sum", Table = "Trades", Column = "Notional" }] }, Context(), TestContext.Current.CancellationToken);

        tables.CurrentMessage.ShouldNotBeNull().ShouldContain("tableInputs");
        derived.CurrentMessage.ShouldNotBeNull().ShouldContain("derived");
    }

    [Fact]
    public async Task AnOutputThatReadsANameItCannotSeeIsRefusedBeforeAnythingIsStored()
    {
        var refused = await new BuiltTransformationKind().Prepare(Create(Outputs(reads: "Missing")), Context(), TestContext.Current.CancellationToken);

        refused.IsFailure.ShouldBeTrue();
        refused.CurrentMessage.ShouldNotBeNull().ShouldContain("Missing");
    }

    [Fact]
    public async Task AChangeThatLeavesOutTheSetKeepsTheStoredOne()
    {
        var kind = new BuiltTransformationKind();
        var stored = (await kind.Prepare(Create(), Context(), TestContext.Current.CancellationToken)).ShouldHaveSucceeded()!;

        var changed = await kind.PrepareUpdate(new UpdateTransformationRequest { Description = "Fees at one percent" }, stored, Context(), TestContext.Current.CancellationToken);

        changed.HasSucceeded(out var changedValue).ShouldBeTrue(changed.CurrentMessage);
        var built = changedValue.ShouldBeOfType<BuiltTransformationConfiguration>();
        built.Description.ShouldBe("Fees at one percent");
        built.TableOutputs.Single().Name.ShouldBe("Fees");
        built.TableInputs.Single().Name.ShouldBe("Trades");
    }

    [Fact]
    public async Task AReadDescribesTheStoredSetAsTheWirePayloads()
    {
        var kind = new BuiltTransformationKind();
        var stored = (await kind.Prepare(Create(), Context(), TestContext.Current.CancellationToken)).ShouldHaveSucceeded()!;
        var payload = new TransformationPayload();

        var detailed = await kind.Detail(stored, payload, Context(), TestContext.Current.CancellationToken);

        detailed.IsSuccess.ShouldBeTrue(detailed.CurrentMessage);
        payload.TableInputs.Single().Columns.Select(column => column.Name).ShouldBe(["TradeId", "Notional"]);
        payload.TableOutputs.Single().Rows!.Kind.ShouldBe("Each");
        payload.TableOutputs.Single().Columns.Select(column => column.Kind).ShouldBe(["Copy", "Formula"]);
        payload.Results.ShouldBeEmpty();
    }
}
