using System;
using System.Linq;
using Fdw.Abstractions;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Schema;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Connections.Tests;

/// <summary>
/// FDW-10370: a filter that compares a column that keeps a time zone offset with a date that has none, or the other way round, is refused before a
/// command is translated, on every connection. A store given such a pair fills in a time zone of its own.
/// </summary>
public sealed class StoredFilterOffsetsTests
{
    private static readonly DateTimeOffset Moment = new(2026, 3, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTime Written = new(2026, 3, 1, 12, 0, 0, DateTimeKind.Unspecified);

    private static Field Column(string name, Type type, IDataType? portable = null) => new()
    {
        Name = name,
        FieldType = new SimpleFieldType { TypeName = type.Name, ClrType = type },
        ExplicitType = portable,
        Role = DatumTypes.Attribute,
    };

    private static Mock<IDataContainer> Container(string name, params IField[] fields)
    {
        var schema = new Mock<IContainerSchema>();
        schema.Setup(s => s.Fields).Returns(fields);
        var container = new Mock<IDataContainer>();
        container.Setup(c => c.Name).Returns(name);
        container.As<IStorageContainer>().Setup(c => c.Name).Returns(name);
        container.As<IStorageContainer>().Setup(c => c.Schema).Returns(schema.Object);
        return container;
    }

    private static IDataContainer Orders() => Container(
        "Orders",
        Column("Zoned", typeof(DateTimeOffset)),
        Column("Unzoned", typeof(DateTime?)),
        Column("Day", typeof(DateOnly)),
        Column("Unknown", typeof(object)),
        Column("Declared", typeof(object), DataTypes.DateTimeOffset)).Object;

    private static FilterCondition Condition(string field, object? value) => new() { PropertyName = field, Operator = new GreaterThanOperator(), Value = value };

    private static QueryCommand<object> Query(IFilterNode root) => new() { Filter = new FilterExpression { Root = root } };

    private static (Result<string> Result, bool Translated) Translate(IGenericCommand command, IDataContainer container)
    {
        var translated = false;
        var result = TranslatorOperations.Translate(new object(), command, container, NullLogger<StoredFilterOffsetsTests>.Instance, () =>
        {
            translated = true;
            return Result<string>.Succeeded("native");
        });
        return (result, translated);
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    [InlineData("Unzoned", true, true)]
    [InlineData("Unzoned", false, false)]
    [InlineData("Zoned", true, false)]
    [InlineData("Zoned", false, true)]
    [InlineData("Day", true, true)]
    [InlineData("Declared", false, true)]
    [InlineData("Unknown", false, false)]
    [InlineData("NotAField", true, false)]
    public void AConditionThatMixesADateWithAnOffsetAndOneWithoutIsRefusedBeforeItIsTranslated(string field, bool valueHasOffset, bool refused)
    {
        var (result, translated) = Translate(Query(Condition(field, valueHasOffset ? (object)Moment : Written)), Orders());

        result.IsFailure.ShouldBe(refused);
        translated.ShouldBe(!refused);
        if (refused)
            result.CurrentMessage.ShouldNotBeNull().ShouldContain(field);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void AConditionInsideAGroupAndTheFilterOfADeleteAreCheckedToo()
    {
        var group = new FilterGroup { Operator = LogicalOperator.Or, Nodes = [Condition("Zoned", Moment), Condition("Unzoned", Moment)] };

        Translate(Query(group), Orders()).Result.IsFailure.ShouldBeTrue();
        Translate(new DeleteCommand { Filter = new FilterExpression { Root = group } }, Orders()).Result.IsFailure.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void AConditionOnRelatedRowsIsCheckedAgainstTheContainerThatHoldsThem()
    {
        var orders = Container("Orders", Column("At", typeof(DateTimeOffset)));
        var lines = Container("Lines", Column("At", typeof(DateTime)));
        var path = new Mock<IDataNodePath>();
        var store = new Mock<IDataStore>();
        path.Setup(p => p.Containers).Returns([orders.Object, lines.Object]);
        path.Setup(p => p.Store).Returns(store.Object);
        store.Setup(s => s.Paths).Returns([path.Object]);
        orders.Setup(c => c.Parent).Returns(path.Object);

        IFilterNode Related(object value) => new RelatedRowsFilter { TargetContainerName = "Lines", KeyConditions = [("Id", "OrderId")], TargetFilter = Condition("At", value) };

        Translate(Query(Related(Moment)), orders.Object).Result.IsFailure.ShouldBeTrue();
        Translate(Query(Related(Written)), orders.Object).Result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void TheSourceFilterOfALoadIsCheckedAgainstItsOwnContainer()
    {
        StoredFilterOffsets.Check(new FilterExpression { Root = Condition("Zoned", Written) }, Orders(), NullLogger.Instance).IsFailure.ShouldBeTrue();
        StoredFilterOffsets.Check(new FilterExpression { Root = Condition("Zoned", Moment) }, Orders(), NullLogger.Instance).IsSuccess.ShouldBeTrue();
        StoredFilterOffsets.Check(null, Orders(), NullLogger.Instance).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public void AVectorizedCommandIsTranslated() =>
        Translate(new NearestCommand<object> { VectorField = "Vector", Vector = [1f], Metric = VectorMetrics.ByName("Cosine"), Take = 1 }, Orders()).Translated.ShouldBeTrue();

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public void ACommandWithoutAFilterIsTranslated() => Translate(new QueryCommand<object>(), Orders()).Translated.ShouldBeTrue();
}
