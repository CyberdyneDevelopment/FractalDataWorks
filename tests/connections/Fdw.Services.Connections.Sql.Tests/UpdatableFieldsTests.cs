using System.Collections.Generic;
using System.Linq;
using Fdw.Data.Abstractions;

namespace Fdw.Services.Connections.Sql.Tests;

/// <summary>
/// FDW-9139: the one rule of which fields an UPDATE may set, shared by the MsSql, PostgreSql and Sqlite translators. It leaves out the primary key's
/// columns and the identity, computed and system-provided columns, whatever the connection.
/// </summary>
public sealed class UpdatableFieldsTests
{
    private static IField Field(string name, bool identity = false, bool computed = false, bool systemProvided = false)
    {
        var field = new Mock<IField>();
        field.Setup(f => f.Name).Returns(name);
        field.Setup(f => f.IsIdentity).Returns(identity);
        field.Setup(f => f.IsComputed).Returns(computed);
        field.Setup(f => f.IsSystemProvided).Returns(systemProvided);
        return field.Object;
    }

    private static IReadOnlyList<IContainerKey> PrimaryKeyOn(string column)
    {
        var local = new Mock<IDataField>();
        local.Setup(f => f.Name).Returns(column);
        var keyField = new Mock<IContainerKeyField>();
        keyField.Setup(k => k.LocalField).Returns(local.Object);
        keyField.Setup(k => k.Ordinal).Returns(0);
        var key = new Mock<IContainerKey>();
        key.Setup(k => k.KeyName).Returns("PK");
        key.Setup(k => k.KeyType).Returns(new PrimaryKeyType());
        key.Setup(k => k.KeyFields).Returns([keyField.Object]);
        return [key.Object];
    }

    private static IStorageContainer Container(IReadOnlyList<IContainerKey> keys, params IField[] fields)
    {
        var schema = new Mock<IContainerSchema>();
        schema.Setup(s => s.Fields).Returns(fields);
        var container = new Mock<IStorageContainer>();
        container.Setup(c => c.Schema).Returns(schema.Object);
        container.Setup(c => c.Keys).Returns(keys);
        return container.Object;
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void TheKeyIdentityComputedAndSystemProvidedFieldsAreLeftOut()
    {
        var container = Container(
            PrimaryKeyOn("Code"),
            Field("Code"), Field("Number", identity: true), Field("Total", computed: true), Field("CreatedAt", systemProvided: true), Field("Name"), Field("Status"));

        UpdatableFields.Of(container).Select(field => field.Name).ShouldBe(["Name", "Status"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void AKeyIsMatchedWithoutRegardToCase()
    {
        var container = Container(PrimaryKeyOn("code"), Field("CODE"), Field("Name"));

        UpdatableFields.Of(container).Select(field => field.Name).ShouldBe(["Name"]);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public void AContainerWithNoPrimaryKeyKeepsEveryOtherUpdatableField()
    {
        var container = Container([], Field("Name"), Field("CreatedAt", systemProvided: true));

        UpdatableFields.Of(container).Select(field => field.Name).ShouldBe(["Name"]);
    }
}
