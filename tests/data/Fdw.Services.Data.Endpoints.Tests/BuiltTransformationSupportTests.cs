using System.Collections.Generic;
using System.Threading.Tasks;
using System.Linq;
using System.Threading;
using Fdw.Results;
using Fdw.Services.Data.Clients.Models;
using Fdw.Services.Data.Endpoints;
using Fdw.Services.Settings;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Endpoints.Tests;

/// <summary>
/// FDW-1219: a Built transformation definition is refused, before anything is stored, when an input is wrong, a formula
/// cannot be built or checked, or a formula reads a field no input declares; a good definition becomes the rows to store.
/// </summary>
public sealed class BuiltTransformationSupportTests
{
    private static IEffectiveSettingsProvider Settings(int results = 500, int nodes = 20000, int depth = 32)
    {
        var settings = new Mock<IEffectiveSettingsProvider> { DefaultValueProvider = global::Fdw.Tests.UnstatedSettingsProvider.Instance };
        settings.Setup(s => s.Read<int>(SettingDefinitions.MaxCalculationResults, null, null, It.IsAny<CancellationToken>())).ReturnsAsync(Result<StatedSetting<int>>.Succeeded(StatedSetting<int>.Of(results)));
        settings.Setup(s => s.Read<int>(SettingDefinitions.MaxCalculationNodes, null, null, It.IsAny<CancellationToken>())).ReturnsAsync(Result<StatedSetting<int>>.Succeeded(StatedSetting<int>.Of(nodes)));
        settings.Setup(s => s.Read<int>(SettingDefinitions.MaxCalculationDepth, null, null, It.IsAny<CancellationToken>())).ReturnsAsync(Result<StatedSetting<int>>.Succeeded(StatedSetting<int>.Of(depth)));
        return settings.Object;
    }

    private static List<TransformationInputPayload> Inputs() =>
    [
        new() { Name = "price", ValueType = "Number" },
        new() { Name = "quantity", ValueType = "Number" },
    ];

    private static BuiltFormulaNodePayload Field(string name) => new() { Op = "Field", Name = name };

    private static BuiltFormulaNodePayload Total(string first, string second) =>
        new() { Op = "Multiply", Operands = [Field(first), Field(second)] };

    private static List<BuiltResultPayload> Results(BuiltFormulaNodePayload? formula) =>
        [new() { Name = "total", IsKept = true, Formula = formula }];

    [Fact]
    public async Task AGoodDefinitionBecomesTheInputsOutputsAndFormulaRowsToStore()
    {
        var prepared = await BuiltTransformationSupport.Prepare(
            Settings(), "Settlement", "price times quantity", Inputs(), Results(Total("price", "quantity")), NullLogger<TransformationKindContext>.Instance, TestContext.Current.CancellationToken);

        prepared.HasSucceeded(out var preparedValue).ShouldBeTrue();
        preparedValue!.Name.ShouldBe("Settlement");
        preparedValue.Description.ShouldBe("price times quantity");
        preparedValue.Inputs.Select(input => input.Name).ShouldBe(["price", "quantity"]);
        preparedValue.Outputs.Single().Name.ShouldBe("total");
        preparedValue.Outputs.Single().IsKept.ShouldBeTrue();
        preparedValue.Nodes.Count.ShouldBe(3);
    }

    [Fact]
    public async Task AFormulaThatReadsAFieldNoInputDeclaresIsRefused()
    {
        var prepared = await BuiltTransformationSupport.Prepare(
            Settings(), "Settlement", null, Inputs(), Results(Total("price", "tax")), NullLogger<TransformationKindContext>.Instance, TestContext.Current.CancellationToken);

        prepared.IsFailure.ShouldBeTrue();
        prepared.CurrentMessage.ShouldNotBeNull().ShouldContain("tax");
    }

    [Fact]
    public async Task AnInputDeclaredTwiceIsRefused()
    {
        var inputs = Inputs();
        inputs.Add(new TransformationInputPayload { Name = "price", ValueType = "Number" });

        var prepared = await BuiltTransformationSupport.Prepare(
            Settings(), "Settlement", null, inputs, Results(Total("price", "quantity")), NullLogger<TransformationKindContext>.Instance, TestContext.Current.CancellationToken);

        prepared.IsFailure.ShouldBeTrue();
        prepared.CurrentMessage.ShouldNotBeNull().ShouldContain("price");
    }

    [Fact]
    public async Task AnInputWithAnUnknownValueTypeIsRefused()
    {
        var inputs = Inputs();
        inputs[1].ValueType = "Text";

        var prepared = await BuiltTransformationSupport.Prepare(
            Settings(), "Settlement", null, inputs, Results(Total("price", "quantity")), NullLogger<TransformationKindContext>.Instance, TestContext.Current.CancellationToken);

        prepared.IsFailure.ShouldBeTrue();
        prepared.CurrentMessage.ShouldNotBeNull().ShouldContain("Text");
    }

    [Fact]
    public async Task AResultWithoutAFormulaIsRefused()
    {
        var prepared = await BuiltTransformationSupport.Prepare(
            Settings(), "Settlement", null, Inputs(), Results(null), NullLogger<TransformationKindContext>.Instance, TestContext.Current.CancellationToken);

        prepared.IsFailure.ShouldBeTrue();
        prepared.CurrentMessage.ShouldNotBeNull().ShouldContain("total");
    }

    [Fact]
    public async Task AFormulaNestedDeeperThanTheLimitIsRefused()
    {
        var nested = new BuiltFormulaNodePayload { Op = "Add", Operands = [Total("price", "quantity"), Field("price")] };

        var prepared = await BuiltTransformationSupport.Prepare(
            Settings(depth: 2), "Settlement", null, Inputs(), Results(nested), NullLogger<TransformationKindContext>.Instance, TestContext.Current.CancellationToken);

        prepared.IsFailure.ShouldBeTrue();
        prepared.CurrentMessage.ShouldNotBeNull().ShouldContain("deeper");
    }

    [Fact]
    public async Task ALimitSettingThatIsNotPositiveIsRefusedNamingTheSetting()
    {
        var prepared = await BuiltTransformationSupport.Prepare(
            Settings(nodes: 0), "Settlement", null, Inputs(), Results(Total("price", "quantity")), NullLogger<TransformationKindContext>.Instance, TestContext.Current.CancellationToken);

        prepared.IsFailure.ShouldBeTrue();
        prepared.CurrentMessage.ShouldNotBeNull().ShouldContain(SettingDefinitions.MaxCalculationNodes);
    }
}
