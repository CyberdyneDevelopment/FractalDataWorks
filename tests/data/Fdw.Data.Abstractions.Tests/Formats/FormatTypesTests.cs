using Fdw.Data.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Data.Abstractions.Tests.Formats;

public sealed class FormatTypesTests
{

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public void DelimitedExtensionPropertyWorks()
    {
        // Act
        var delimited = FormatTypes.Delimited;

        // Assert
        delimited.ShouldNotBeNull();
        delimited.Name.ShouldBe("Delimited");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public void JsonExtensionPropertyWorks()
    {
        // Act
        var json = FormatTypes.Json;

        // Assert
        json.ShouldNotBeNull();
        json.Name.ShouldBe("Json");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public void XmlExtensionPropertyWorks()
    {
        // Act
        var xml = FormatTypes.Xml;

        // Assert
        xml.ShouldNotBeNull();
        xml.Name.ShouldBe("Xml");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public void TabularExtensionPropertyWorks()
    {
        // Act
        var tabular = FormatTypes.Tabular;

        // Assert
        tabular.ShouldNotBeNull();
        tabular.Name.ShouldBe("Tabular");
    }
}
