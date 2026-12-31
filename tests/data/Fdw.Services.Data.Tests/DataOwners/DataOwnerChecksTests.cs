using Fdw.Data.Options;
using Fdw.Services.Data.DataOwners;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Tests.DataOwners;

/// <summary>FDW-8785: the kind of an owner is judged against the kinds the use accepts, by the one piece the rules and the data sets share.</summary>
public sealed class DataOwnerChecksTests
{
    [Theory]
    [InlineData("User")]
    [InlineData("Workspace")]
    [InlineData("Organization")]
    public void ADataSetAcceptsEveryKindThatOwnsDataSets(string kind)
        => DataOwnerChecks.KindRefusal(NullLogger<DataOwnerChecksTests>.Instance, DataOptionOwnerKinds.ForDataSets(), kind).ShouldBeNull();

    [Fact]
    public void ARuleRefusesAUserWithTheOwnerKindCode()
    {
        var refused = DataOwnerChecks.KindRefusal(NullLogger<DataOwnerChecksTests>.Instance, DataOptionOwnerKinds.ForRules(), "User").ShouldNotBeNull();

        refused.Code.ShouldBe("DATA-31687");
    }

    [Fact]
    public void AKindNoUseKnowsIsRefusedForADataSetToo()
        => DataOwnerChecks.KindRefusal(NullLogger<DataOwnerChecksTests>.Instance, DataOptionOwnerKinds.ForDataSets(), "Group").ShouldNotBeNull().Code.ShouldBe("DATA-31687");
}
