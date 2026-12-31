using Fdw.Orchestration.Pipelines.Abstractions.TypeCollections.ValidationRuleTypeOptions;
using Fdw.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using TypedValidationResult = Fdw.Orchestration.Pipelines.Abstractions.TypeCollections.ValidationRuleTypeOptions.ValidationRuleResult;

namespace Fdw.Orchestration.Pipelines.Abstractions.Tests;

public class ValidationRuleTypeBaseTests
{
    private sealed class TestValidationRuleType : ValidationRuleTypeBase
    {
        public TestValidationRuleType(
            string name,
            bool requiresFields,
            bool supportsMultipleFields,
            bool requiresParameters = false,
            IReadOnlyList<string>? requiredParameterNames = null)
            : base(name, requiresFields, supportsMultipleFields, requiresParameters, requiredParameterNames)
        {
        }

        public override Task<Result<TypedValidationResult>> Validate(
            IReadOnlyDictionary<string, object?> record,
            IReadOnlyList<string> fields,
            IReadOnlyDictionary<string, object?> parameters,
            ILogger logger,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(
                Result<TypedValidationResult>.Succeeded(TypedValidationResult.Success()));
        }
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public void RequiresParametersDefaultsToFalse()
    {
        var sut = new TestValidationRuleType("NotNull",
            requiresFields: true,
            supportsMultipleFields: false);

        sut.RequiresParameters.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public void RequiresParametersCanBeSetToTrue()
    {
        var sut = new TestValidationRuleType("Range",
            requiresFields: true,
            supportsMultipleFields: false,
            requiresParameters: true);

        sut.RequiresParameters.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public void RequiredParameterNamesDefaultsToEmpty()
    {
        var sut = new TestValidationRuleType("NotNull",
            requiresFields: true,
            supportsMultipleFields: false);

        sut.RequiredParameterNames.ShouldNotBeNull();
        sut.RequiredParameterNames.Count.ShouldBe(0);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public void RequiredParameterNamesCanBeSpecified()
    {
        var paramNames = new List<string> { "Min", "Max" };
        var sut = new TestValidationRuleType("Range",
            requiresFields: true,
            supportsMultipleFields: false,
            requiresParameters: true,
            requiredParameterNames: paramNames);

        sut.RequiredParameterNames.Count.ShouldBe(2);
        sut.RequiredParameterNames[0].ShouldBe("Min");
        sut.RequiredParameterNames[1].ShouldBe("Max");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public async Task ValidateCanBeInvoked()
    {
        var sut = new TestValidationRuleType("NotNull",
            requiresFields: true,
            supportsMultipleFields: false);

        var record = new Dictionary<string, object?>(StringComparer.Ordinal) { ["Name"] = "test" };
        var fields = new List<string> { "Name" };
        var parameters = new Dictionary<string, object?>(StringComparer.Ordinal);

        var result = await sut.Validate(record, fields, parameters, NullLogger.Instance, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.IsValid.ShouldBeTrue();
    }
}
