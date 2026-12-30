using Fdw.Messages;

namespace Fdw.Abstractions.Tests;

/// <summary>
/// Tests for the IResultCodedMessage interface contract.
/// </summary>
public class IResultCodedMessageTests
{
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void IResultCodedMessageIsAnInterfaceDerivedFromIGenericMessage()
    {
        var type = typeof(IResultCodedMessage);

        type.IsInterface.ShouldBeTrue();
        type.GetInterfaces().ShouldContain(typeof(IGenericMessage));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void IResultCodedMessageHasANullableResultCodeProperty()
    {
        var property = typeof(IResultCodedMessage).GetProperty("ResultCode");

        property.ShouldNotBeNull();
        property!.PropertyType.ShouldBe(typeof(int?));
        property.CanWrite.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void IResultCodedMessageDeclaresNoMemberNamedId()
    {
        typeof(IResultCodedMessage).GetProperty("Id").ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void IGenericMessageGainedNoResultCodeMember()
    {
        typeof(IGenericMessage).GetProperty("ResultCode").ShouldBeNull();
    }
}
