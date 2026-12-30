using Fdw.Services.LanguageModels.Abstractions;

namespace Fdw.Services.LanguageModels.Tests;

/// <summary>
/// What a consumer needs to count and keep a hosted tool's result: the call id that ties a call's activities together, where the call stands, and the image
/// it made with its media type and bytes. The three-value form a producer already uses keeps working, with the status its own contract implies.
/// </summary>
public sealed class HostedToolActivityTests
{
    private static readonly string[] Efforts = ["Medium"];
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47];

    [Fact]
    public void AnActivityCarriesItsCallIdStatusAndTheImageItMade()
    {
        var image = new ImagePart("image/png", Png);

        var activity = new HostedToolActivity(HostedToolKinds.ByName("ImageGeneration"), "ig_1", HostedToolStatuses.ByName("Completed"), "drew a cat", null, image);

        activity.CallId.ShouldBe("ig_1");
        activity.Status.ShouldBeSameAs(HostedToolStatuses.ByName("Completed"));
        activity.Result.ShouldBeNull();
        var kept = activity.Image.ShouldNotBeNull();
        kept.MediaType.ShouldBe("image/png");
        kept.Data.ShouldBe(Png);
    }

    [Fact]
    public void AFailedCallHasEndedWithoutSuccessAndCarriesTheProvidersWordsAndNoImage()
    {
        var activity = new HostedToolActivity(
            HostedToolKinds.ByName("ImageGeneration"), "ig_2", HostedToolStatuses.ByName("Failed"), "could not draw", "The request was rejected by the safety system.", null);

        activity.Status.HasEnded.ShouldBeTrue();
        activity.Status.Succeeded.ShouldBeFalse();
        activity.Result.ShouldBe("The request was rejected by the safety system.");
        activity.Image.ShouldBeNull();
    }

    [Fact]
    public void APreviewIsAnImageOnACallStillInProgressAndOnlyTheEndedCallsImageSucceeded()
    {
        var preview = new HostedToolActivity(
            HostedToolKinds.ByName("ImageGeneration"), "ig_3", HostedToolStatuses.ByName("InProgress"), "drawing", null, new ImagePart("image/png", Png));
        var finished = new HostedToolActivity(
            HostedToolKinds.ByName("ImageGeneration"), "ig_3", HostedToolStatuses.ByName("Completed"), "drew a cat", null, new ImagePart("image/png", Png));

        preview.Image.ShouldNotBeNull();
        preview.Status.HasEnded.ShouldBeFalse();
        finished.Status.Succeeded.ShouldBeTrue();
        finished.CallId.ShouldBe(preview.CallId);
    }

    [Fact]
    public void TheThreeValueFormIsInProgressWithoutAResultAndCompletedWithOne()
    {
        var running = new HostedToolActivity(HostedToolKinds.ByName("WebSearch"), "searching", null);
        var found = new HostedToolActivity(HostedToolKinds.ByName("WebSearch"), "searched", "sunny");

        running.Status.ShouldBeSameAs(HostedToolStatuses.ByName("InProgress"));
        found.Status.ShouldBeSameAs(HostedToolStatuses.ByName("Completed"));
        running.CallId.ShouldBeNull();
        found.CallId.ShouldBeNull();
        found.Image.ShouldBeNull();
    }

    [Fact]
    public void OnlyCompletedHasEndedWithSuccessAndOnlyInProgressHasNotEnded()
    {
        HostedToolStatuses.ByName("InProgress").HasEnded.ShouldBeFalse();
        HostedToolStatuses.ByName("InProgress").Succeeded.ShouldBeFalse();
        HostedToolStatuses.ByName("Completed").HasEnded.ShouldBeTrue();
        HostedToolStatuses.ByName("Completed").Succeeded.ShouldBeTrue();
        HostedToolStatuses.ByName("Failed").HasEnded.ShouldBeTrue();
        HostedToolStatuses.ByName("Failed").Succeeded.ShouldBeFalse();
    }

    [Fact]
    public async Task TheStreamCarriesEachActivityOfACallUnderItsCallIdWithTheImageOnTheLast()
    {
        var configuration = StubLanguageModelConfiguration.Carrying(["Chat", "ImageGeneration"], Efforts);
        var model = StubLanguageModel.Streaming(configuration,
        [
            new HostedToolActivityEvent(new HostedToolActivity(HostedToolKinds.ByName("ImageGeneration"), "ig_1", HostedToolStatuses.ByName("InProgress"), "drawing", null, null)),
            new HostedToolActivityEvent(new HostedToolActivity(
                HostedToolKinds.ByName("ImageGeneration"), "ig_1", HostedToolStatuses.ByName("Completed"), "drew a cat", null, new ImagePart("image/png", Png))),
            new CompletedEvent(FinishReasons.ByName("Completed"), new LanguageModelUsage(1, 1), []),
        ]);
        var request = TestRequests.Asking("Medium", [new TextPart("Draw a cat")], [LanguageModelToolDefinition.RunByProvider(HostedToolKinds.ByName("ImageGeneration"))]);

        var events = await StreamCollector.Collect(model.Stream(request, TestContext.Current.CancellationToken));

        var activities = events.OfType<HostedToolActivityEvent>().Select(e => e.Activity).ToList();
        activities.Select(a => a.CallId).ShouldBe(["ig_1", "ig_1"]);
        activities.Select(a => a.Status.Name).ShouldBe(["InProgress", "Completed"]);
        activities[^1].Image.ShouldNotBeNull().MediaType.ShouldBe("image/png");
    }
}
