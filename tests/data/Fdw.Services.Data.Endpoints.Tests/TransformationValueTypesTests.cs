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
/// FDW-2333: a Built transformation may yield a date-time, and a list and a read of transformations say the kind of value each result
/// is, so a client can offer a calculation for the field it fits.
/// </summary>
public sealed class TransformationValueTypesTests
{
    private static TransformationKindContext Context()
    {
        var settings = new Mock<IEffectiveSettingsProvider> { DefaultValueProvider = global::Fdw.Tests.UnstatedSettingsProvider.Instance };
        settings.Setup(s => s.Read<int>(SettingDefinitions.MaxCalculationResults, null, null, It.IsAny<CancellationToken>())).ReturnsAsync(Result<StatedSetting<int>>.Succeeded(StatedSetting<int>.Of(500)));
        settings.Setup(s => s.Read<int>(SettingDefinitions.MaxCalculationNodes, null, null, It.IsAny<CancellationToken>())).ReturnsAsync(Result<StatedSetting<int>>.Succeeded(StatedSetting<int>.Of(20000)));
        settings.Setup(s => s.Read<int>(SettingDefinitions.MaxCalculationDepth, null, null, It.IsAny<CancellationToken>())).ReturnsAsync(Result<StatedSetting<int>>.Succeeded(StatedSetting<int>.Of(32)));
        return new TransformationKindContext(settings.Object, NullLogger<TransformationKindContext>.Instance);
    }

    private static BuiltFormulaNodePayload Node(string op, string? name = null, string? mode = null, decimal? value = null, params BuiltFormulaNodePayload[] operands)
        => new() { Op = op, Name = name, Mode = mode, Value = value, Operands = operands };

    private static async Task<BuiltTransformationConfiguration> Built(string name, params BuiltResultPayload[] results)
    {
        var prepared = await new BuiltTransformationKind().Prepare(
            new CreateTransformationRequest { Name = name, Implementation = "Built", Inputs = [new() { Name = "seconds", ValueType = "Number" }], Results = results },
            Context(), TestContext.Current.CancellationToken);
        prepared.HasSucceeded(out var preparedValue).ShouldBeTrue(prepared.CurrentMessage);
        return preparedValue.ShouldBeOfType<BuiltTransformationConfiguration>();
    }

    private static BuiltResultPayload Yesterday() => new()
    {
        Name = "when",
        IsKept = true,
        Formula = Node("AddTime", "UTC", "Days", null, Node("Now", "UTC", "StartOfDay"), Node("Constant", value: -1m)),
    };

    [Fact]
    public async Task ABuiltTransformationWithADateTimeResultSavesAndItsOutputSaysDateTime()
    {
        var summary = (await TransformationEndpointSupport.ToSummary(await Built("Yesterday", Yesterday()), Context(), TestContext.Current.CancellationToken)).ShouldHaveSucceeded();

        var output = summary.Outputs.ShouldHaveSingleItem();
        output.ValueType.ShouldBe("DateTime");
        output.DataType.ShouldBe("DateTimeOffset");
    }

    [Fact]
    public async Task ANumberResultSaysNumberWhetherItIsKeptOrNot()
    {
        var number = await Built(
            "Twice",
            new BuiltResultPayload { Name = "base", IsKept = false, Formula = Node("Field", "seconds") },
            new BuiltResultPayload { Name = "twice", IsKept = true, Formula = Node("Multiply", operands: [Node("Ref", "base"), Node("Constant", value: 2m)]) });

        var summary = (await TransformationEndpointSupport.ToSummary(number, Context(), TestContext.Current.CancellationToken)).ShouldHaveSucceeded();

        summary.Outputs.Select(output => (output.Name, output.ValueType, output.DataType))
            .ShouldBe(new[] { ("base", (string?)"Number", (string?)"Decimal"), ("twice", "Number", "Decimal") });
    }

    [Fact]
    public async Task ADefinitionTheEngineRefusesLeavesItsResultsWithoutAValueType()
    {
        var stored = await Built("Broken", Yesterday());
        stored.Nodes.First().Operator = "NoSuchOperator";

        var summary = await TransformationEndpointSupport.ToSummary(stored, Context(), TestContext.Current.CancellationToken);

        // The success carries why (FDW-10708).
        summary.Messages.ShouldNotBeEmpty();
        var output = summary.ShouldHaveSucceeded().Outputs.ShouldHaveSingleItem();
        output.ValueType.ShouldBeNull();
        output.DataType.ShouldBeNull();
    }

    [Fact]
    public async Task AReadOfOneTransformationSaysTheValueTypesToo()
    {
        var detail = await TransformationEndpointSupport.ToDetail(await Built("Yesterday", Yesterday()), Context(), TestContext.Current.CancellationToken);

        detail.HasSucceeded(out var detailValue).ShouldBeTrue();
        detailValue!.Outputs.ShouldHaveSingleItem().ValueType.ShouldBe("DateTime");
    }
}
