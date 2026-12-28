using System.Collections.Generic;
using System.Net.Http;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Data.OData.Tests.Translators;

/// <summary>A delete or an update is sent only when its filter is one equality on the key (FDW-10333).</summary>
[Trait("Category", "DataIntegrity")]
public sealed class ODataWriteFilterTests
{
    private static FilterCondition Id(FilterOperatorBase comparison, int value)
        => new() { PropertyName = "Id", Operator = comparison, Value = value };

    private static FilterGroup Both(LogicalOperator logical, IFilterNode left, IFilterNode right)
        => new FilterGroup { Operator = logical, Nodes = [left, right] };

    public static TheoryData<string> Filters() => ["not equal", "greater than", "and", "or", "another field"];

    private static IFilterNode Filter(string name) => name switch
    {
        "not equal" => Id(new NotEqualOperator(), 5),
        "greater than" => Id(new GreaterThanOperator(), 5),
        "and" => Both(LogicalOperator.And, Id(new EqualOperator(), 5), new FilterCondition { PropertyName = "Status", Operator = new EqualOperator(), Value = "closed" }),
        "or" => Both(LogicalOperator.Or, Id(new EqualOperator(), 5), Id(new EqualOperator(), 6)),
        _ => new FilterCondition { PropertyName = "Status", Operator = new EqualOperator(), Value = "closed" },
    };

    private static Task<IGenericResult<HttpRequestMessage>> Translate(ODataCommandTranslatorBase translator, IFilterNode filter)
    {
        var container = new Mock<IStorageContainer>();
        container.Setup(c => c.Name).Returns("teams");
        container.Setup(c => c.Keys).Returns([]);
        container.Setup(c => c.Metadata).Returns(new Dictionary<string, object>());
        var command = new Mock<IDataCommand>();
        command.Setup(c => c.Metadata).Returns(new Dictionary<string, object>
        {
            ["Filter"] = new FilterExpression { Root = filter },
            ["Data"] = new { Id = 9 },
        });
        return translator.Translate(command.Object, container.Object, NullLogger.Instance, TestContext.Current.CancellationToken);
    }

    [Theory]
    [MemberData(nameof(Filters))]
    [Trait("Priority", "P0")]
    public async Task ADeleteWithAnotherFilterIsRefused(string name)
    {
        var result = await Translate(new ODataDeleteTranslator(), Filter(name));

        result.IsSuccess.ShouldBeFalse();
        result.Code.ShouldNotBeNull().Name.ShouldBe("WriteFilterNotOneKeyEquality");
    }

    [Theory]
    [MemberData(nameof(Filters))]
    [Trait("Priority", "P0")]
    public async Task AnUpdateWithAnotherFilterIsRefused(string name)
    {
        var result = await Translate(new ODataUpdateTranslator(), Filter(name));

        result.IsSuccess.ShouldBeFalse();
        result.Code.ShouldNotBeNull().Name.ShouldBe("WriteFilterNotOneKeyEquality");
    }
}
