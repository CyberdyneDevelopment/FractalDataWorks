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
/// FDW-1221: one <c>/transformations</c> resource serves every kind of transformation. The request's implementation picks the kind,
/// and a kind refuses the members that belong to another.
/// </summary>
public sealed class TransformationKindsTests
{
    private static TransformationKindContext Context()
    {
        var settings = new Mock<IEffectiveSettingsProvider> { DefaultValueProvider = global::Fdw.Tests.UnstatedSettingsProvider.Instance };
        settings.Setup(s => s.Read<int>(SettingDefinitions.MaxCalculationResults, null, null, It.IsAny<CancellationToken>())).ReturnsAsync(Result<StatedSetting<int>>.Succeeded(StatedSetting<int>.Of(500)));
        settings.Setup(s => s.Read<int>(SettingDefinitions.MaxCalculationNodes, null, null, It.IsAny<CancellationToken>())).ReturnsAsync(Result<StatedSetting<int>>.Succeeded(StatedSetting<int>.Of(20000)));
        settings.Setup(s => s.Read<int>(SettingDefinitions.MaxCalculationDepth, null, null, It.IsAny<CancellationToken>())).ReturnsAsync(Result<StatedSetting<int>>.Succeeded(StatedSetting<int>.Of(32)));
        return new TransformationKindContext(settings.Object, NullLogger<TransformationKindContext>.Instance);
    }

    private static List<TransformationInputPayload> Inputs() => [new() { Name = "price", ValueType = "Number" }];

    private static List<BuiltResultPayload> Results() =>
        [new() { Name = "total", IsKept = true, Formula = new BuiltFormulaNodePayload { Op = "Field", Name = "price" } }];

    [Fact]
    public void ARequestThatNamesNoKindOrAnUnknownOneIsRefused()
    {
        TransformationEndpointSupport.FindKind(null, NullLogger<TransformationKindsTests>.Instance).IsFailure.ShouldBeTrue();
        TransformationEndpointSupport.FindKind("  ", NullLogger<TransformationKindsTests>.Instance).IsFailure.ShouldBeTrue();
        TransformationEndpointSupport.FindKind("Map", NullLogger<TransformationKindsTests>.Instance).IsFailure.ShouldBeTrue();
        TransformationEndpointSupport.FindKind("Built", NullLogger<TransformationKindsTests>.Instance).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task ABuiltCreateBuildsABuiltConfigurationAndAFieldMemberIsRefused()
    {
        var kind = new BuiltTransformationKind();

        var built = await kind.Prepare(new CreateTransformationRequest { Name = "Total", Implementation = "Built", Inputs = Inputs(), Results = Results() }, Context(), TestContext.Current.CancellationToken);
        var refused = await kind.Prepare(new CreateTransformationRequest { Name = "Total", Implementation = "Built", TransformationType = "Trim", Inputs = Inputs(), Results = Results() }, Context(), TestContext.Current.CancellationToken);

        built.HasSucceeded(out var builtValue).ShouldBeTrue();
        builtValue.ShouldBeOfType<BuiltTransformationConfiguration>().Inputs.Single().Name.ShouldBe("price");
        refused.IsFailure.ShouldBeTrue();
        refused.CurrentMessage.ShouldNotBeNull().ShouldContain("transformationType");
    }

    [Fact]
    public async Task ABuiltCreateWithoutInputsOrResultsIsRefusedNamingWhatIsMissing()
    {
        var kind = new BuiltTransformationKind();

        var noInputs = await kind.Prepare(new CreateTransformationRequest { Name = "Total", Implementation = "Built", Results = Results() }, Context(), TestContext.Current.CancellationToken);
        var noResults = await kind.Prepare(new CreateTransformationRequest { Name = "Total", Implementation = "Built", Inputs = Inputs() }, Context(), TestContext.Current.CancellationToken);

        noInputs.CurrentMessage.ShouldNotBeNull().ShouldContain("inputs");
        noResults.CurrentMessage.ShouldNotBeNull().ShouldContain("results");
    }

    [Fact]
    public async Task AFieldCreateRefusesTheMembersOfTheBuiltKind()
    {
        var kind = new FieldTransformationKind();

        var refused = await kind.Prepare(new CreateTransformationRequest { Name = "Trimmed", Implementation = "Field", TransformationType = "Trim", Inputs = Inputs() }, Context(), TestContext.Current.CancellationToken);

        refused.IsFailure.ShouldBeTrue();
        refused.CurrentMessage.ShouldNotBeNull().ShouldContain("inputs");
    }

    [Fact]
    public async Task AFieldCreateWithoutAnOperationIsRefused()
    {
        var kind = new FieldTransformationKind();

        var refused = await kind.Prepare(new CreateTransformationRequest { Name = "Trimmed", Implementation = "Field" }, Context(), TestContext.Current.CancellationToken);

        refused.IsFailure.ShouldBeTrue();
        refused.CurrentMessage.ShouldNotBeNull().ShouldContain("transformationType");
    }
}
