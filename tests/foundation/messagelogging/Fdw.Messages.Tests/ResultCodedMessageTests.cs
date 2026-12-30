namespace Fdw.Messages.Tests;

/// <summary>
/// Tests that GenericMessage and ClientMessage carry a result code when they are given one and report none when they are not (FDW-5474).
/// </summary>
public class ResultCodedMessageTests
{
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void GenericMessageImplementsIResultCodedMessage()
    {
        typeof(IResultCodedMessage).IsAssignableFrom(typeof(GenericMessage)).ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void AGenericMessageBuiltWithoutAResultCodeReportsNone()
    {
        new GenericMessage().ResultCode.ShouldBeNull();
        new GenericMessage("text").ResultCode.ShouldBeNull();
        new GenericMessage(MessageSeverity.Error, "text", "FDW-70012", "Source").ResultCode.ShouldBeNull();
        GenericMessage.Create(MessageSeverity.Error, "text", "FDW-70012", null).ResultCode.ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void AGenericMessageBuiltWithAResultCodeReportsIt()
    {
        var message = new GenericMessage(MessageSeverity.Error, "text", "FDW-71101", "Source", 70012);

        message.ResultCode.ShouldBe(70012);
        message.Code.ShouldBe("FDW-71101");
        message.Source.ShouldBe("Source");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void CreateWithAResultCodeKeepsItAndEveryOtherField()
    {
        var message = GenericMessage.Create(MessageSeverity.Warning, "text", "FDW-31001", null, 30000);

        message.ResultCode.ShouldBe(30000);
        message.Severity.ShouldBe(MessageSeverity.Warning);
        message.Message.ShouldBe("text");
        message.Code.ShouldBe("FDW-31001");
        message.Source.ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void CreateWithANullResultCodeReportsNone()
    {
        GenericMessage.Create(MessageSeverity.Error, "text", "FDW-1", null, null).ResultCode.ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void AClientMessageBuiltWithAResultCodeReportsItAndKeepsItsClientText()
    {
        var message = new ClientMessage(MessageSeverity.Error, "log text", "FDW-21001", null, "client text", 20001);

        message.ResultCode.ShouldBe(20001);
        message.ClientText.ShouldBe("client text");
        message.Message.ShouldBe("log text");
        message.ShouldBeAssignableTo<IResultCodedMessage>().ResultCode.ShouldBe(20001);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void AClientMessageBuiltWithoutAResultCodeReportsNone()
    {
        var message = new ClientMessage(MessageSeverity.Error, "log text", "FDW-21001", null, "client text");

        message.ResultCode.ShouldBeNull();
        message.ClientText.ShouldBe("client text");
    }
}
