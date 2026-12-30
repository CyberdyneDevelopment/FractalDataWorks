using Fdw.Collections;

namespace Fdw.Collections.Tests;

/// <summary>
/// Tests for TypeOptionBase equality, hashing, ToString, and category behavior.
/// </summary>
public class TypeOptionBaseTests
{
    private class TestOption : TypeOptionBase<int, TestOption>
    {
        public TestOption(int id, string name) : base(id, name) { }
        public TestOption(int id, string name, string? category) : base(id, name, category) { }
        public TestOption(int id, string name, string configKey, string displayName, string description, string? category)
            : base(id, name, configKey, displayName, description, category) { }
    }

    private class OtherOption : TypeOptionBase<int, OtherOption>
    {
        public OtherOption(int id, string name) : base(id, name) { }
    }

    private class StringKeyOption : TypeOptionBase<string, StringKeyOption>
    {
        public StringKeyOption(string id, string name) : base(id, name) { }
    }

    #region Constructor Tests

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void Constructor_WithIdAndName_SetsProperties()
    {
        var option = new TestOption(1, "Test");

        option.Id.ShouldBe(1);
        option.Name.ShouldBe("Test");
        // What the option does not state is empty; no text stands in for it (FDW-3499)
        option.Category.ShouldBe(string.Empty);
        option.ConfigurationKey.ShouldBe(string.Empty);
        option.DisplayName.ShouldBe(string.Empty);
        option.Description.ShouldBe(string.Empty);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void Constructor_WithNullCategory_ReturnsEmptyCategory()
    {
        var option = new TestOption(1, "Test", (string?)null);

        option.Category.ShouldBe(string.Empty);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void Constructor_WithEmptyCategory_ReturnsEmptyCategory()
    {
        var option = new TestOption(1, "Test", string.Empty);

        option.Category.ShouldBe(string.Empty);
    }

    #endregion

    #region Equality Tests

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void Equals_SameId_ReturnsTrue()
    {
        var a = new TestOption(1, "A");
        var b = new TestOption(1, "B");

        a.Equals(b).ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void Equals_DifferentId_ReturnsFalse()
    {
        var a = new TestOption(1, "A");
        var b = new TestOption(2, "B");

        a.Equals(b).ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void Equals_Null_ReturnsFalse()
    {
        var a = new TestOption(1, "A");

        a.Equals(null).ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void Equals_NonTypeOption_ReturnsFalse()
    {
        var a = new TestOption(1, "A");

        a.Equals("not a type option").ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void Equals_DifferentKeyType_ReturnsFalse()
    {
        var intOption = new TestOption(1, "A");
        var stringOption = new StringKeyOption("1", "B");

        intOption.Equals(stringOption).ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void Equals_CrossTypeWithSameId_ReturnsTrue()
    {
        // Different TypeOptionBase<int,T> types but same int Id
        var a = new TestOption(1, "A");
        var b = new OtherOption(1, "B");

        a.Equals(b).ShouldBeTrue();
    }

    #endregion

    #region GetHashCode Tests

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void GetHashCode_SameId_SameHash()
    {
        var a = new TestOption(42, "A");
        var b = new TestOption(42, "B");

        a.GetHashCode().ShouldBe(b.GetHashCode());
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void GetHashCode_DifferentId_DifferentHash()
    {
        var a = new TestOption(1, "A");
        var b = new TestOption(2, "B");

        a.GetHashCode().ShouldNotBe(b.GetHashCode());
    }

    #endregion

    #region ToString Tests

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void ToString_ReturnsName()
    {
        var option = new TestOption(1, "MyOption");

        option.ToString().ShouldBe("MyOption");
    }

    #endregion
}
