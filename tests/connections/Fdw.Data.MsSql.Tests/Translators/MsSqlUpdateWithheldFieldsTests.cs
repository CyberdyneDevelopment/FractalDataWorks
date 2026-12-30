using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Data.MsSql;
using Fdw.Data.MsSql.Tests.TestSupport;
using Fdw.Schema;
using Moq;
using Shouldly;
using Xunit;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Data.MsSql.Tests.Translators;

/// <summary>
/// FDW-8698: ops.ExecutionItem with TenantId typed Metadata and ResultMessage typed Descriptive. A plain read returns the item with both at their defaults,
/// so the UPDATE of a record read that way never sets either: it sets only the fields it states, and one that states none is refused before any SQL.
/// </summary>
[Collection(nameof(DataMsSqlTestCollection))]
public sealed class MsSqlUpdateWithheldFieldsTests
{
    private readonly MsSqlUpdateTranslator _sut = new();

    private sealed class ExecutionItemRead
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public string State { get; set; } = "Completed";
        public Guid TenantId { get; set; }
        public string? ResultMessage { get; set; }
    }

    private static IField Field(string name, IDatumType role)
    {
        var field = new Mock<IField>();
        field.Setup(f => f.FieldType).Returns(TestFieldTypes.Text);
        field.Setup(f => f.Name).Returns(name);
        field.Setup(f => f.Role).Returns(role);
        return field.Object;
    }

    private static IStorageContainer ExecutionItem()
    {
        IField[] fields =
        [
            Field("Id", DatumTypes.ByName("Identifier")),
            Field("State", DatumTypes.NotYetTyped),
            Field("TenantId", DatumTypes.ByName("Metadata")),
            Field("ResultMessage", DatumTypes.ByName("Descriptive")),
        ];
        var schema = new Mock<IContainerSchema>();
        schema.Setup(s => s.Fields).Returns(fields);
        schema.Setup(s => s.GetReturnedFields(It.IsAny<System.Collections.Generic.IReadOnlyList<Fdw.Schema.IDatumType>>(), It.IsAny<System.Collections.Generic.IReadOnlyList<Fdw.Schema.IDatumType>>())).Returns(fields);
        var container = new Mock<IStorageContainer>();
        container.Setup(c => c.Name).Returns("ExecutionItem");
        container.Setup(c => c.Path).Returns(new DatabasePath("", "ops", "ExecutionItem"));
        container.Setup(c => c.Schema).Returns(schema.Object);
        container.Setup(c => c.Metadata).Returns(new Dictionary<string, object>());
        container.Setup(c => c.Keys).Returns(TestPrimaryKeys.On("Id"));
        return container.Object;
    }

    private static FilterExpression ById(Guid id) => new()
    {
        Root = new FilterCondition { PropertyName = "Id", Operator = new EqualOperator(), Value = id },
    };

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AStateChangeOfARecordReadWithTenantIdTypedMetadataSetsOnlyTheStateAndLeavesTheTenantAndTheMessage()
    {
        var item = new ExecutionItemRead();
        var command = new UpdateCommand<ExecutionItemRead>(item) { Filter = ById(item.Id), Sets = ["State"] };

        var result = await _sut.Translate(command, ExecutionItem(), NullLogger<MsSqlUpdateTranslator>.Instance, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        resultValue!.CommandText.ShouldContain("[State] = @set_State");
        resultValue.CommandText.ShouldNotContain("[TenantId]");
        resultValue.CommandText.ShouldNotContain("[ResultMessage]");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task TheSameUpdateStatingNoFieldsIsRefusedWithItsCodeAndNoSqlIsBuilt()
    {
        var item = new ExecutionItemRead();
        var command = new UpdateCommand<ExecutionItemRead>(item) { Filter = ById(item.Id) };

        var result = await _sut.Translate(command, ExecutionItem(), NullLogger<MsSqlUpdateTranslator>.Instance, TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Messages[^1].Code.ShouldBe("UPDATESCOPE-20101");
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("TenantId");
    }
}
