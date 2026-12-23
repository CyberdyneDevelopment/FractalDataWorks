using System.Linq;
using Shouldly;
using Xunit;

namespace Fdw.Data.SourceGenerators.Tests;

public class PocoMapperGeneratorChildListTests
{
    private static string Source(string elementAttribute, string listAttribute) => $@"
using System.Collections.Generic;
using Fdw.Data;

namespace Test;

public sealed class ManagedConfigurationAttribute : System.Attribute {{ }}

{elementAttribute}
public class Row
{{
    public int Id {{ get; set; }}
}}

[GenerateMapper]
public class Owner
{{
    public int Id {{ get; set; }}

    {listAttribute}
    public IList<Row> Rows {{ get; set; }} = new List<Row>();
}}
";

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "SourceGen")]
    [InlineData("[GenerateMapper]")]
    [InlineData("[ManagedConfiguration]")]
    public void AListOfConfigurationClassesWithoutTheInterfaceIsAnError(string elementAttribute)
    {
        var (_, diagnostics) = CompilationHelper.RunGenerator(Source(elementAttribute, string.Empty));

        var reported = diagnostics.Where(d => d.Id == "FDW051").ShouldHaveSingleItem();
        reported.GetMessage().ShouldContain("Owner.Rows");
        reported.GetMessage().ShouldContain("Row");
    }

    [Theory]
    [Trait("Priority", "P1")]
    [Trait("Category", "SourceGen")]
    [InlineData("[ManagedConfiguration]", "[NotStored]")]
    [InlineData("", "")]
    public void AListThatIsNotStoredOnPurposeOrNotConfigurationIsAccepted(string elementAttribute, string listAttribute)
    {
        var (_, diagnostics) = CompilationHelper.RunGenerator(Source(elementAttribute, listAttribute));

        diagnostics.Where(d => d.Id == "FDW051").ShouldBeEmpty();
    }
}
