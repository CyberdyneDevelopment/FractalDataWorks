using Reqnroll;

namespace Fdw.Services.Notifications.Abstractions.Tests.Steps;

/// <summary>The steps of NotificationChannels.feature: a channel is created and its properties are read.</summary>
[Binding]
internal sealed class NotificationChannelSteps
{
    private readonly NotificationScenario _scenario;

    public NotificationChannelSteps(NotificationScenario scenario) => _scenario = scenario;

    private NotificationChannelBase Channel => _scenario.Channel.ShouldNotBeNull();

    [When("a channel is created with only the name {string} and the description {string}")]
    public void AChannelIsCreatedWithOnlyANameAndADescription(string name, string description) =>
        _scenario.Channel = new TestChannel(name, description);

    [When("the Email channel is created")]
    public void TheEmailChannelIsCreated() => _scenario.Channel = new EmailChannel();

    [When("the Webhook channel is created")]
    public void TheWebhookChannelIsCreated() => _scenario.Channel = new WebhookChannel();

    [Then("the channel's name is {string}")]
    public void TheChannelsNameIs(string name) => Channel.Name.ShouldBe(name);

    [Then("the channel's description is {string}")]
    public void TheChannelsDescriptionIs(string description) => Channel.Description.ShouldBe(description);

    [Then("the channel supports batch sending and rich content but not attachments")]
    public void TheChannelSupportsBatchSendingAndRichContentButNotAttachments()
    {
        Channel.SupportsBatchSend.ShouldBeTrue();
        Channel.SupportsRichContent.ShouldBeTrue();
        Channel.SupportsAttachments.ShouldBeFalse();
    }

    [Then("the channel supports batch sending, rich content and attachments")]
    public void TheChannelSupportsBatchSendingRichContentAndAttachments()
    {
        Channel.SupportsBatchSend.ShouldBeTrue();
        Channel.SupportsRichContent.ShouldBeTrue();
        Channel.SupportsAttachments.ShouldBeTrue();
    }

    [Then("the channel has no maximum message length")]
    public void TheChannelHasNoMaximumMessageLength() => Channel.MaxMessageLength.ShouldBeNull();
}
