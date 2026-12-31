using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Transformations;
using Fdw.Data.Transformations.Configuration;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Results.Testing;
using Fdw.Services.Calculations.Abstractions.Sets;
using Fdw.Services.Abstractions;
using Fdw.Services.Etl.Abstractions;
using Fdw.Services.Etl.Transforms;
using Fdw.Services.Settings;
using Microsoft.Extensions.Logging.Abstractions;
using static Fdw.Services.Calculations.Abstractions.Fluency.Calc;

namespace Fdw.Services.Etl.Tests.Transforms;

/// <summary>
/// FDW-1231: a Compute stage whose Built transformation reads and writes tables. The run resolves and checks every binding when
/// it starts; the stage fills each table from the place it names, runs the set, and sends each output where it is routed: the
/// Replace output becomes the stage's rows, a Named output is kept for later stages.
/// </summary>
public sealed class ComputeSetStageTests
{
    private static readonly Guid BuiltId = Guid.Parse("44444444-4444-4444-4444-444444444444");

    private static BuiltTransformationConfiguration FeeSet()
    {
        var built = new BuiltTransformationConfiguration { Id = BuiltId, Name = "FeeSet" };
        built.Inputs.Add(new BuiltTransformationInputConfiguration { Name = "pct", ValueType = "Number", ExecutionOrder = 0 });
        BuiltTransformationSetWriter.Apply(built, new CalculationSetDefinition(
            "FeeSet",
            [new TableInputDefinition("Trades", [new TableColumnDefinition("TradeId", "Text"), new TableColumnDefinition("Notional", "Number")])],
            [],
            [
                new TableOutputDefinition(
                    "Fees",
                    new EachRowSource("Trades"),
                    [new CopyColumn("TradeId", "TradeId"), new FormulaColumn("Amount", Round(Multiply(Field("Notional"), Field("pct")), 2, "AwayFromZero"))]),
                new TableOutputDefinition(
                    "Kept",
                    new EachRowSource("Trades", GreaterOrEqual(Field("Notional"), Constant(1000m))),
                    [new CopyColumn("TradeId", "TradeId"), new CopyColumn("Notional", "Notional")]),
            ]), NullLogger.Instance).IsSuccess.ShouldBeTrue();
        return built;
    }

    private static Mock<ITransformationConfigurationProvider> Provider(BuiltTransformationConfiguration built)
    {
        var provider = new Mock<ITransformationConfigurationProvider>();
        // A run states WithoutFilledMembers now (FDW-10803); answer those overloads with the setups below.
        provider
            .Setup(p => p.Get(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .Returns((string name, int level, ConfigurationReadOptions options, CancellationToken ct) => provider.Object.Get(name, ct));
        provider
            .Setup(p => p.Get(It.IsAny<Guid>(), It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .Returns((Guid id, int level, ConfigurationReadOptions options, CancellationToken ct) => provider.Object.Get(id, ct));
        provider
            .Setup(p => p.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) => id == built.Id
                ? Result<ITransformationImplementationConfiguration>.Succeeded(built)
                : Result<ITransformationImplementationConfiguration>.NoValue());
        return provider;
    }

    private static Mock<IEffectiveSettingsProvider> Settings()
    {
        var settings = new Mock<IEffectiveSettingsProvider> { DefaultValueProvider = global::Fdw.Tests.UnstatedSettingsProvider.Instance };
        settings.Setup(s => s.Read<int>(SettingDefinitions.MaxCalculationResults, It.IsAny<Guid?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result<StatedSetting<int>>.Succeeded(StatedSetting<int>.Of(200)));
        settings.Setup(s => s.Read<int>(SettingDefinitions.MaxCalculationNodes, It.IsAny<Guid?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result<StatedSetting<int>>.Succeeded(StatedSetting<int>.Of(5000)));
        settings.Setup(s => s.Read<int>(SettingDefinitions.MaxCalculationDepth, It.IsAny<Guid?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result<StatedSetting<int>>.Succeeded(StatedSetting<int>.Of(32)));
        settings.Setup(s => s.Read<int>(SettingDefinitions.MaxSetOutputRows, It.IsAny<Guid?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result<StatedSetting<int>>.Succeeded(StatedSetting<int>.Of(1000)));
        settings.Setup(s => s.Read<int>(SettingDefinitions.MaxSetLookupRows, It.IsAny<Guid?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result<StatedSetting<int>>.Succeeded(StatedSetting<int>.Of(1000)));
        return settings;
    }

    private static PipelineTransformConfiguration Stage() => new()
    {
        Id = Guid.NewGuid(),
        Name = "Settle",
        IsEnabled = true,
        OperationType = "Compute",
        ComputeTransformationId = BuiltId,
        ComputeOnRowFailure = "Fail",
        ComputeTables = [new PipelineTransformComputeTableConfiguration { TableName = "Trades", FromKind = "Stage" }],
        ComputeOutputs =
        [
            new PipelineTransformComputeOutputConfiguration { OutputName = "Fees", Route = "Named", RouteName = "FeeLines" },
            new PipelineTransformComputeOutputConfiguration { OutputName = "Kept", Route = "Replace" },
        ],
        ComputeScalars = [new PipelineTransformComputeScalarConfiguration { InputName = "pct", ValueText = "0.01", ValueType = "Number" }],
    };

    private static List<IDictionary<string, object?>> Trades() =>
    [
        new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase) { ["TradeId"] = "T1", ["Notional"] = 999.00m },
        new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase) { ["TradeId"] = "T2", ["Notional"] = 1025.00m },
    ];

    private static async Task<BuiltCompilation> Resolve(PipelineTransformConfiguration stage)
    {
        var resolved = await BuiltCalculationResolver.Resolve([stage], Provider(FeeSet()).Object, Settings().Object, NullLogger<ComputeSetStageTests>.Instance, TestContext.Current.CancellationToken);
        resolved.HasSucceeded(out var resolvedValue).ShouldBeTrue(resolved.CurrentMessage);
        return resolvedValue!;
    }

    private static TransformContext Context(BuiltCompilation compiled) => new(
        Guid.NewGuid(),
        NullLogger.Instance,
        new Dictionary<string, object?>(),
        new Dictionary<Guid, IReadOnlyList<IFieldMappingTransformation>>(),
        builtCalculations: compiled.Calculations,
        builtSets: compiled.Sets);

    [Fact]
    public async Task TheReplaceOutputBecomesTheStagesRowsAndANamedOutputIsKeptForLaterStages()
    {
        var stage = Stage();
        var compiled = await Resolve(stage);
        var context = Context(compiled);

        var result = await new ComputeTransformType().TransformBatch(Trades(), stage, context, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        var rows = resultValue!.ToList();
        rows.Count.ShouldBe(1);
        rows[0]["TradeId"].ShouldBe("T2");
        var kept = context.SharedState["compute.output.FeeLines"].ShouldBeOfType<List<IReadOnlyDictionary<string, object?>>>();
        kept.Select(row => row["Amount"]).ShouldBe(new object[] { 9.99m, 10.25m });
    }

    [Fact]
    public async Task WithNoReplaceRouteTheRowsThatArrivedCarryOnUnchanged()
    {
        var stage = Stage();
        stage.ComputeOutputs = [.. stage.ComputeOutputs.Where(route => route.OutputName == "Fees"), new PipelineTransformComputeOutputConfiguration { OutputName = "Kept", Route = "Named", RouteName = "Big" }];
        var compiled = await Resolve(stage);

        var result = await new ComputeTransformType().TransformBatch(Trades(), stage, Context(compiled), TestContext.Current.CancellationToken);

        result.ShouldHaveSucceeded().Count().ShouldBe(2);
    }

    [Fact]
    public async Task ARunThatHandlesOneRecordAtATimeRefusesATablesStage()
    {
        var stage = Stage();
        var compiled = await Resolve(stage);

        var result = await new ComputeTransformType().Transform(Trades()[0], stage, Context(compiled), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
    }

    [Fact]
    public async Task ATableTheStageDoesNotBindRefusesTheRunBeforeAnyRecordMoves()
    {
        var stage = Stage();
        stage.ComputeTables = [];

        var resolved = await BuiltCalculationResolver.Resolve([stage], Provider(FeeSet()).Object, Settings().Object, NullLogger<ComputeSetStageTests>.Instance, TestContext.Current.CancellationToken);

        resolved.IsFailure.ShouldBeTrue();
        resolved.CurrentMessage.ShouldNotBeNull().ShouldContain("Trades");
    }

    [Fact]
    public async Task AnOutputRoutedNowhereTwoReplaceRoutesAndAMissingValueAreEachRefused()
    {
        var unrouted = Stage();
        unrouted.ComputeOutputs = [unrouted.ComputeOutputs[0]];
        var twoReplace = Stage();
        twoReplace.ComputeOutputs = [new PipelineTransformComputeOutputConfiguration { OutputName = "Fees", Route = "Replace" }, twoReplace.ComputeOutputs[1]];
        var noValue = Stage();
        noValue.ComputeScalars = [];

        foreach (var stage in new[] { unrouted, twoReplace, noValue })
        {
            var resolved = await BuiltCalculationResolver.Resolve([stage], Provider(FeeSet()).Object, Settings().Object, NullLogger<ComputeSetStageTests>.Instance, TestContext.Current.CancellationToken);
            resolved.IsFailure.ShouldBeTrue();
        }
    }

    [Fact]
    public async Task AFieldInputOnATablesStageIsRefused()
    {
        var stage = Stage();
        stage.ComputeInputs = [new PipelineTransformComputeInputConfiguration { InputName = "pct", SourceField = "x" }];

        var resolved = await BuiltCalculationResolver.Resolve([stage], Provider(FeeSet()).Object, Settings().Object, NullLogger<ComputeSetStageTests>.Instance, TestContext.Current.CancellationToken);

        resolved.IsFailure.ShouldBeTrue();
    }
}
