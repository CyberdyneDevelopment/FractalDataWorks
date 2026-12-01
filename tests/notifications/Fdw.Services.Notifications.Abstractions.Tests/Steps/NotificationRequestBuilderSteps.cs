using Reqnroll;

namespace Fdw.Services.Notifications.Abstractions.Tests.Steps;

/// <summary>The steps of NotificationRequestBuilder.feature: a builder is given its parts, builds a request, and the request is read back.</summary>
[Binding]
internal sealed class NotificationRequestBuilderSteps
{
    private readonly NotificationScenario _scenario;

    public NotificationRequestBuilderSteps(NotificationScenario scenario) => _scenario = scenario;

    private NotificationRequestBuilder Builder => _scenario.Builder.ShouldNotBeNull();

    private NotificationRequest Built => _scenario.Built.ShouldNotBeNull();

    [Given("a request builder for the channel {string}")]
    public void ARequestBuilderForTheChannel(string channel) => _scenario.Builder = new NotificationRequestBuilder(channel);

    [Given("the recipient {string} is added")]
    public void TheRecipientIsAdded(string recipient) => Builder.To(recipient);

    [Given("the recipients {string} and {string} are added together")]
    public void TheRecipientsAreAddedTogether(string first, string second) => Builder.To(new[] { first, second });

    [Given("the subject is set to {string}")]
    public void TheSubjectIsSetTo(string subject) => Builder.WithSubject(subject);

    [Given("the message is set to {string}")]
    public void TheMessageIsSetTo(string message) => Builder.WithMessage(message);

    [Given("the priority is set to high")]
    public void ThePriorityIsSetToHigh() => Builder.WithPriority(NotificationPriorities.High);

    [Given("the metadata {string} is set to {string}")]
    public void TheMetadataIsSetTo(string key, string value) => Builder.WithMetadata(key, value);

    [Given("the correlation id is set to {string}")]
    public void TheCorrelationIdIsSetTo(string correlationId) => Builder.WithCorrelationId(correlationId);

    [When("the request is built")]
    public void TheRequestIsBuilt() => _scenario.Built = Builder.Build();

    [Then("the built request is for the channel {string}")]
    public void TheBuiltRequestIsForTheChannel(string channel) => Built.ChannelName.ShouldBe(channel);

    [Then("the built request holds the recipients {string}, {string} and {string}")]
    public void TheBuiltRequestHoldsTheRecipients(string first, string second, string third)
    {
        Built.Recipients.ShouldContain(first);
        Built.Recipients.ShouldContain(second);
        Built.Recipients.ShouldContain(third);
    }

    [Then("the built request holds {int} recipients")]
    public void TheBuiltRequestHoldsRecipients(int count) => Built.Recipients.Count.ShouldBe(count);

    [Then("the built request has the subject {string} and the message {string}")]
    public void TheBuiltRequestHasTheSubjectAndTheMessage(string subject, string message)
    {
        Built.Subject.ShouldBe(subject);
        Built.Message.ShouldBe(message);
    }

    [Then("the built request has the priority {string}")]
    public void TheBuiltRequestHasThePriority(string priority) => Built.Priority.Name.ShouldBe(priority);

    [Then("the built request has the metadata {string} as {string} and {string} as {string}")]
    public void TheBuiltRequestHasTheMetadata(string firstKey, string firstValue, string secondKey, string secondValue)
    {
        var metadata = Built.Metadata.ShouldNotBeNull();

        metadata[firstKey].ShouldBe(firstValue);
        metadata[secondKey].ShouldBe(secondValue);
    }

    [Then("the built request has the correlation id {string}")]
    public void TheBuiltRequestHasTheCorrelationId(string correlationId) => Built.CorrelationId.ShouldBe(correlationId);

    [Then("the built request has its metadata present though none was added")]
    public void TheBuiltRequestHasItsMetadataPresent() => Built.Metadata.ShouldNotBeNull();
}
