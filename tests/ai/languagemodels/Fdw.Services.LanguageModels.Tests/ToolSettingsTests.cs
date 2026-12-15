using Fdw.Services.LanguageModels.Abstractions;

namespace Fdw.Services.LanguageModels.Tests;

/// <summary>
/// The settings of a tool the provider runs (an image's size, quality, format, background) are held by its definition and reach the model with the request,
/// so the provider's adapter can write them into the call.
/// </summary>
public sealed class ToolSettingsTests
{
    private static readonly string[] Efforts = ["Medium"];

    private static Dictionary<string, string> ImageSettings() => new(StringComparer.Ordinal)
    {
        ["size"] = "1024x1536",
        ["quality"] = "high",
        ["format"] = "png",
        ["background"] = "transparent",
    };

    [Fact]
    public void AProviderToolHoldsTheSettingsItWasOfferedWith()
    {
        var tool = LanguageModelToolDefinition.RunByProvider(HostedToolKinds.ByName("ImageGeneration"), ImageSettings());

        tool.Settings.Count.ShouldBe(4);
        tool.Settings["size"].ShouldBe("1024x1536");
        tool.Settings["quality"].ShouldBe("high");
        tool.Settings["format"].ShouldBe("png");
        tool.Settings["background"].ShouldBe("transparent");
    }

    [Fact]
    public void TheSettingsAreCopiedSoALaterChangeToTheDictionaryPassedDoesNotReachTheDefinition()
    {
        var settings = ImageSettings();
        var tool = LanguageModelToolDefinition.RunByProvider(HostedToolKinds.ByName("ImageGeneration"), settings);

        settings["size"] = "256x256";
        settings["moderation"] = "low";

        tool.Settings["size"].ShouldBe("1024x1536");
        tool.Settings.ContainsKey("moderation").ShouldBeFalse();
    }

    [Fact]
    public void AHostToolAndAProviderToolOfferedWithoutSettingsHoldNone()
    {
        LanguageModelToolDefinition.RunByHost("lookup_city", "Finds a city", "{\"type\":\"object\"}").Settings.ShouldBeEmpty();
        LanguageModelToolDefinition.RunByProvider(HostedToolKinds.ByName("WebSearch")).Settings.ShouldBeEmpty();
    }

    [Fact]
    public async Task TheSettingsReachTheModelWithTheRequest()
    {
        var configuration = StubLanguageModelConfiguration.Carrying(["Chat", "ImageGeneration"], Efforts);
        var model = StubLanguageModel.Replying(configuration, TestRequests.Plain);
        var request = TestRequests.Asking(
            "Medium", [new TextPart("Draw a cat")], [LanguageModelToolDefinition.RunByProvider(HostedToolKinds.ByName("ImageGeneration"), ImageSettings())]);

        var result = await model.Reply(request, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
        var sent = model.LastRequest.ShouldNotBeNull().Tools.ShouldHaveSingleItem();
        sent.HostedKind.ShouldNotBeNull().Name.ShouldBe("ImageGeneration");
        sent.Settings["size"].ShouldBe("1024x1536");
        sent.Settings["background"].ShouldBe("transparent");
    }
}
