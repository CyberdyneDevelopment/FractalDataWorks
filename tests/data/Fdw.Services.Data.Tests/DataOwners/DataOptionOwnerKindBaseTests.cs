using Fdw.Data.Options;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Tests.DataOwners;

/// <summary>FDW-8784: an owner kind written for 1.8.0 against <c>DataOptionOwnerKindBase(string name)</c> still compiles, and is what every kind was in 1.8.0.</summary>
public sealed class DataOptionOwnerKindBaseTests
{
    [Fact]
    public void AKindMadeWithTheNameAloneOwnsRulesAndNoDataSet()
    {
        var kind = new NameOnlyKind();

        kind.OwnsRules.ShouldBeTrue("in 1.8.0 every owner kind was a kind of owner of a data configuration rule");
        kind.OwnsDataSets.ShouldBeFalse("in 1.8.0 a data set had no owner kind");
    }

    private sealed class NameOnlyKind : DataOptionOwnerKindBase
    {
        public NameOnlyKind()
            : base("NameOnly")
        {
        }
    }
}
