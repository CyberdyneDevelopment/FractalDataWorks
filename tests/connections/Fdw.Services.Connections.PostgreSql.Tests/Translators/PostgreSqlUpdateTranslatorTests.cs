using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Moq;
using Npgsql;
using Shouldly;
using Xunit;
using Fdw.Schema;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Data.PostgreSql.Tests.Translators;

[Collection(nameof(PostgreSqlTestCollection))]
public sealed class PostgreSqlUpdateTranslatorTests
{
    private readonly PostgreSqlUpdateTranslator _sut = new();

    private static Mock<IField> CreateField(
        string name,
        bool isIdentity = false,
        bool isComputed = false,
        bool isSystemProvided = false)
    {
        var field = new Mock<IField>();
        field.Setup(f => f.Role).Returns(DatumTypes.NotYetTyped);
        field.Setup(f => f.Name).Returns(name);
        field.Setup(f => f.IsIdentity).Returns(isIdentity);
        field.Setup(f => f.IsComputed).Returns(isComputed);
        field.Setup(f => f.IsSystemProvided).Returns(isSystemProvided);
        return field;
    }

    private static Mock<IStorageContainer> CreateContainer(
        string name = "customers",
        IField[]? fields = null,
        string? primaryKeyFieldName = null)
    {
        var dbPath = new PostgreSqlDatabasePath(null, "public", name);
        var containerSchema = new Mock<IContainerSchema>();
        containerSchema.Setup(s => s.Fields).Returns(fields ?? []);
        containerSchema.Setup(s => s.GetReturnedFields(It.IsAny<System.Collections.Generic.IReadOnlyList<Fdw.Schema.IDatumType>>(), It.IsAny<System.Collections.Generic.IReadOnlyList<Fdw.Schema.IDatumType>>())).Returns(fields ?? []);

        // A container states its primary key in Keys (FDW-6309).
        var metadata = new Dictionary<string, object>();
        var keys = primaryKeyFieldName is null ? new List<IContainerKey>() : TestPrimaryKeys.On(primaryKeyFieldName);

        var container = new Mock<IStorageContainer>();
        container.Setup(c => c.Name).Returns(name);
        container.Setup(c => c.Path).Returns(dbPath);
        container.Setup(c => c.Schema).Returns(containerSchema.Object);
        container.Setup(c => c.Metadata).Returns(metadata);
        container.Setup(c => c.Keys).Returns(keys);

        return container;
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataGateway")]
    public void ConstructorSetsName()
    {
        _sut.Name.ShouldBe("Update");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataGateway")]
    public async Task TranslateUpdateUsesDoubleQuoteQuoting()
    {
        var fields = new[]
        {
            CreateField("id").Object,
            CreateField("name").Object,
            CreateField("email").Object
        };
        var container = CreateContainer(fields: fields, primaryKeyFieldName: "id");

        var filter = new FilterExpression
        {
            Root = new FilterCondition
            {
                PropertyName = "id",
                Operator = new EqualOperator(),
                Value = 42
            }
        };

        var entity = new { name = "Updated", email = "new@test.com" };

        var command = new Mock<IFilterableCommand>();
        command.Setup(c => c.Filter).Returns(filter);
        command.As<IDataCommandWithInput>().Setup(c => c.InputData).Returns(entity);

        var result = await _sut.Translate(command.Object, container.Object, NullLogger<PostgreSqlUpdateTranslator>.Instance, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.CommandText.ShouldContain("UPDATE \"public\".\"customers\" SET");
        resultValue.CommandText.ShouldContain("\"name\" = @set_name");
        resultValue.CommandText.ShouldContain("\"email\" = @set_email");
        // Primary key must not appear in SET clause
        resultValue.CommandText.ShouldNotContain("\"id\" = @set_id");
        resultValue.CommandText.ShouldContain("WHERE \"id\" = @where_p0");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task TranslateUpdateNeverSetsASystemProvidedFieldTheRecordCarries()
    {
        // FDW-9139: 1.8.0 left the system-provided exclusion out of PostgreSQL's rule, so a DEFAULT-filled column the record carried was written.
        var fields = new[]
        {
            CreateField("id").Object,
            CreateField("name").Object,
            CreateField("created_at", isSystemProvided: true).Object
        };
        var container = CreateContainer(fields: fields, primaryKeyFieldName: "id");
        var filter = new FilterExpression { Root = new FilterCondition { PropertyName = "id", Operator = new EqualOperator(), Value = 42 } };
        var command = new Mock<IFilterableCommand>();
        command.Setup(c => c.Filter).Returns(filter);
        command.As<IDataCommandWithInput>().Setup(c => c.InputData).Returns(new { name = "Updated", created_at = "2026-12-05" });

        var result = await _sut.Translate(command.Object, container.Object, NullLogger<PostgreSqlUpdateTranslator>.Instance, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var translated).ShouldBeTrue(result.CurrentMessage);
        var update = translated.ShouldNotBeNull();
        update.CommandText.ShouldContain("\"name\" = @set_name");
        update.CommandText.ShouldNotContain("created_at\" = @set_");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataGateway")]
    public async Task TranslateUpdateExcludesPrimaryKeyFromSetClause()
    {
        var fields = new[]
        {
            CreateField("id").Object,
            CreateField("name").Object
        };
        var container = CreateContainer(fields: fields, primaryKeyFieldName: "id");

        var filter = new FilterExpression
        {
            Root = new FilterCondition { PropertyName = "id", Operator = new EqualOperator(), Value = 1 }
        };

        var entity = new { name = "Test" };
        var command = new Mock<IFilterableCommand>();
        command.Setup(c => c.Filter).Returns(filter);
        command.As<IDataCommandWithInput>().Setup(c => c.InputData).Returns(entity);

        var result = await _sut.Translate(command.Object, container.Object, NullLogger<PostgreSqlUpdateTranslator>.Instance, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.CommandText.ShouldNotContain("SET \"id\"");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataGateway")]
    public async Task TranslateUpdateReturnsFailureForNullContainer()
    {
        var command = new Mock<IFilterableCommand>();
        command.As<IDataCommandWithInput>().Setup(c => c.InputData).Returns(new { name = "Test" });

        var result = await _sut.Translate(command.Object, null!, NullLogger<PostgreSqlUpdateTranslator>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataGateway")]
    public async Task TranslateUpdateReturnsFailureForNonDatabasePath()
    {
        var mockPath = new Mock<IPath>();
        var mockSchema = new Mock<IContainerSchema>();
        mockSchema.Setup(s => s.Fields).Returns([]);
        mockSchema.Setup(s => s.GetReturnedFields(It.IsAny<System.Collections.Generic.IReadOnlyList<Fdw.Schema.IDatumType>>(), It.IsAny<System.Collections.Generic.IReadOnlyList<Fdw.Schema.IDatumType>>())).Returns([]);

        var container = new Mock<IStorageContainer>();
        container.Setup(c => c.Path).Returns(mockPath.Object);
        container.Setup(c => c.Schema).Returns(mockSchema.Object);

        var command = new Mock<IFilterableCommand>();
        command.As<IDataCommandWithInput>().Setup(c => c.InputData).Returns(new { name = "Test" });

        var result = await _sut.Translate(command.Object, container.Object, NullLogger<PostgreSqlUpdateTranslator>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataGateway")]
    public async Task TranslateUpdateReturnsFailureWhenNoInputData()
    {
        var fields = new[] { CreateField("name").Object };
        var container = CreateContainer(fields: fields);

        var command = new Mock<IFilterableCommand>();
        command.Setup(c => c.Filter).Returns((IFilterExpression?)null);

        var result = await _sut.Translate(command.Object, container.Object, NullLogger<PostgreSqlUpdateTranslator>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataGateway")]
    public async Task TranslateBaseOverloadReturnsFailureForNonFilterableCommand()
    {
        var container = CreateContainer();
        var genericCommand = new Mock<IDataCommand>();

        var result = await _sut.Translate(genericCommand.Object, container.Object, NullLogger.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
    }

    private static Mock<IFilterableCommand> CreateUpdateById(object record)
    {
        var command = new Mock<IFilterableCommand>();
        command.Setup(c => c.Filter).Returns(new FilterExpression
        {
            Root = new FilterCondition { PropertyName = "id", Operator = new EqualOperator(), Value = 42 }
        });
        command.As<IDataCommandWithInput>().Setup(c => c.InputData).Returns(record);
        return command;
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataGateway")]
    public async Task TranslateUpdateSetsTheColumnsADictionaryRecordNames()
    {
        // FDW-3309: a pipeline Update load sends each row as IDictionary<string, object?>. The translator
        // looked for CLR properties and found none, so the row failed with "no properties matching".
        var container = CreateContainer(
            fields: [CreateField("id").Object, CreateField("name").Object, CreateField("email").Object],
            primaryKeyFieldName: "id");
        IDictionary<string, object?> record = new Dictionary<string, object?> { ["name"] = "Updated", ["email"] = "new@test.com" };

        var result = await _sut.Translate(CreateUpdateById(record).Object, container.Object, NullLogger<PostgreSqlUpdateTranslator>.Instance, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.CommandText.ShouldContain("\"name\" = @set_name");
        resultValue.CommandText.ShouldContain("\"email\" = @set_email");
        resultValue.CommandText.ShouldNotContain("\"id\" = @set_id");
        resultValue.CommandText.ShouldContain("WHERE \"id\" = @where_p0");
        resultValue.Parameters.Cast<NpgsqlParameter>().Single(p => p.ParameterName == "set_name").Value.ShouldBe("Updated");
        resultValue.Parameters.Cast<NpgsqlParameter>().Single(p => p.ParameterName == "set_email").Value.ShouldBe("new@test.com");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataGateway")]
    public async Task TranslateUpdateSetsOnlyTheColumnsADictionaryRecordCarries()
    {
        var container = CreateContainer(
            fields: [CreateField("id").Object, CreateField("name").Object, CreateField("email").Object],
            primaryKeyFieldName: "id");
        IDictionary<string, object?> record = new Dictionary<string, object?> { ["email"] = "only@test.com", ["not_a_column"] = 1 };

        var result = await _sut.Translate(CreateUpdateById(record).Object, container.Object, NullLogger<PostgreSqlUpdateTranslator>.Instance, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.CommandText.ShouldContain("\"email\" = @set_email");
        resultValue.CommandText.ShouldNotContain("@set_name");
        resultValue.CommandText.ShouldNotContain("not_a_column");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataGateway")]
    public async Task TranslateUpdateBindsANullInADictionaryRecordAsDbNull()
    {
        var container = CreateContainer(fields: [CreateField("id").Object, CreateField("name").Object], primaryKeyFieldName: "id");
        IDictionary<string, object?> record = new Dictionary<string, object?> { ["name"] = null };

        var result = await _sut.Translate(CreateUpdateById(record).Object, container.Object, NullLogger<PostgreSqlUpdateTranslator>.Instance, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.Parameters.Cast<NpgsqlParameter>().Single(p => p.ParameterName == "set_name").Value.ShouldBe(System.DBNull.Value);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataGateway")]
    public async Task TranslateUpdateFailsWhenADictionaryRecordNamesNoUpdatableColumn()
    {
        var container = CreateContainer(fields: [CreateField("id").Object, CreateField("name").Object], primaryKeyFieldName: "id");
        IDictionary<string, object?> record = new Dictionary<string, object?> { ["id"] = 42, ["other"] = "x" };

        var result = await _sut.Translate(CreateUpdateById(record).Object, container.Object, NullLogger<PostgreSqlUpdateTranslator>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
    }

    private static Mock<IFilterableCommand> CreateUpdateWithNoFilter(object record)
    {
        var command = new Mock<IFilterableCommand>();
        command.Setup(c => c.Filter).Returns((IFilterExpression?)null);
        command.As<IDataCommandWithInput>().Setup(c => c.InputData).Returns(record);
        return command;
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task TranslateUpdateRefusesAnEntityRecordWithoutThePrimaryKeyWhenThereIsNoFilter()
    {
        // FDW-3321: with no filter and no key in the record there is no WHERE to build. The statement used
        // to be issued without one and wrote every row of the table.
        var container = CreateContainer(
            name: "customers",
            fields: [CreateField("customer_key").Object, CreateField("name").Object],
            primaryKeyFieldName: "customer_key");

        var result = await _sut.Translate(
            CreateUpdateWithNoFilter(new { name = "x" }).Object, container.Object, NullLogger<PostgreSqlUpdateTranslator>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
        result.Code.ShouldNotBeNull().Name.ShouldBe("MissingPrimaryKeyValue");
        result.Details!.GetValue<string>("Container").ShouldBe("customers");
        result.Details.GetValue<string>("PrimaryKeyField").ShouldBe("customer_key");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task TranslateUpdateRefusesADictionaryRecordWithoutThePrimaryKeyWhenThereIsNoFilter()
    {
        var container = CreateContainer(
            name: "customers",
            fields: [CreateField("customer_key").Object, CreateField("name").Object],
            primaryKeyFieldName: "customer_key");
        IDictionary<string, object?> record = new Dictionary<string, object?> { ["name"] = "x" };

        var result = await _sut.Translate(
            CreateUpdateWithNoFilter(record).Object, container.Object, NullLogger<PostgreSqlUpdateTranslator>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
        result.Code.ShouldNotBeNull().Name.ShouldBe("MissingPrimaryKeyValue");
        result.Details!.GetValue<string>("Container").ShouldBe("customers");
        result.Details.GetValue<string>("PrimaryKeyField").ShouldBe("customer_key");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task TranslateUpdateKeepsRefusingANullPrimaryKeyWhenThereIsNoFilter()
    {
        var container = CreateContainer(
            name: "customers",
            fields: [CreateField("customer_key").Object, CreateField("name").Object],
            primaryKeyFieldName: "customer_key");
        IDictionary<string, object?> record = new Dictionary<string, object?> { ["customer_key"] = null, ["name"] = "x" };

        var result = await _sut.Translate(
            CreateUpdateWithNoFilter(record).Object, container.Object, NullLogger<PostgreSqlUpdateTranslator>.Instance, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeFalse();
        result.Code.ShouldNotBeNull().Name.ShouldBe("NullPrimaryKeyValue");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public async Task TranslateUpdateTakesTheKeyFromADictionaryRecordWhenThereIsNoFilter()
    {
        var container = CreateContainer(
            name: "customers",
            fields: [CreateField("customer_key").Object, CreateField("name").Object],
            primaryKeyFieldName: "customer_key");
        IDictionary<string, object?> record = new Dictionary<string, object?> { ["customer_key"] = 42, ["name"] = "x" };

        var result = await _sut.Translate(
            CreateUpdateWithNoFilter(record).Object, container.Object, NullLogger<PostgreSqlUpdateTranslator>.Instance, TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.CommandText.ShouldContain("WHERE \"customer_key\" = @where_pk");
    }
}
