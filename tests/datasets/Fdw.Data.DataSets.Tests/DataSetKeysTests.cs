using System.Linq;
using Fdw.Data.DataSets.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Data.DataSets.Tests;

public sealed class DataSetKeysTests
{
    [Fact]
    public void KeysThatFollowTheMarksAreAccepted() =>
        Validate(Simple(Key("Id", 0), Key("Code", 1))).IsSuccess.ShouldBeTrue();

    [Theory]
    [InlineData("Name")]
    [InlineData("Missing")]
    public void AKeyForAFieldThatIsNotDeclaredAndMarkedIsRefused(string keyName)
    {
        var refused = Validate(Simple(Key("Id", 0), Key("Code", 1), Key(keyName, 2)));

        refused.IsFailure.ShouldBeTrue();
        refused.Code!.Code.ShouldBe("DATASETKEY-20001");
        refused.CurrentMessage.ShouldNotBeNull().ShouldContain(keyName);
    }

    [Fact]
    public void TwoKeysForOneFieldAreRefused() =>
        Validate(Simple(Key("Id", 0), Key("Code", 1), Key("Id", 2))).Code!.Code.ShouldBe("DATASETKEY-20002");

    [Fact]
    public void AMarkedFieldWithoutAKeyIsRefused()
    {
        var refused = Validate(Simple(Key("Id", 0)));

        refused.Code!.Code.ShouldBe("DATASETKEY-20003");
        refused.CurrentMessage.ShouldNotBeNull().ShouldContain("Code");
    }

    [Fact]
    public void AGraphDataSetMayMarkAKeyWithoutAStoredKey() =>
        Validate(new GraphDataSetConfiguration
        {
            Name = "Orders",
            GraphFields = [new GraphDataSetFieldConfiguration { Name = "Id", Ordinal = 0, IsKey = true }],
        }).IsSuccess.ShouldBeTrue();

    [Fact]
    public void TheStoredKeyOrderIsTheFieldOrder()
    {
        var dataSet = Simple(Key("Code", 0), Key("Id", 1));

        DataSetKeys.OrderByFields(dataSet);

        dataSet.KeyFields.Select(key => (key.KeyName, key.Ordinal)).ShouldBe([("Id", 0), ("Code", 1)]);
    }

    private static Fdw.Results.Result Validate(IDataSetImplementationConfiguration dataSet) =>
        DataSetKeys.Validate(dataSet, NullLogger<DataSetKeysTests>.Instance);

    // FDW-11214: a request can state "keyFields": null.
    [Fact]
    public void ANullListOfKeysIsNoKeys()
    {
        var unmarked = Simple();
        unmarked.Fields = [new DataSetFieldConfiguration { Name = "Name", Ordinal = 0 }];
        unmarked.KeyFields = null!;
        var marked = Simple();
        marked.KeyFields = null!;

        Validate(unmarked).IsSuccess.ShouldBeTrue();
        Validate(marked).Code!.Code.ShouldBe("DATASETKEY-20003");
        DataSetKeys.OrderByFields(marked);
        marked.KeyFields.ShouldBeEmpty();
    }

    private static DataSetKeyFieldConfiguration Key(string name, int ordinal) => new() { KeyName = name, KeyType = "Surrogate", Ordinal = ordinal };

    private static SimpleDataSetConfiguration Simple(params DataSetKeyFieldConfiguration[] keys) => new()
    {
        Name = "Orders",
        Implementation = "Simple",
        KeyFields = [.. keys],
        Fields =
        [
            new DataSetFieldConfiguration { Name = "Id", Ordinal = 0, IsKey = true },
            new DataSetFieldConfiguration { Name = "Name", Ordinal = 1 },
            new DataSetFieldConfiguration { Name = "Code", Ordinal = 2, IsKey = true },
        ],
    };
}
