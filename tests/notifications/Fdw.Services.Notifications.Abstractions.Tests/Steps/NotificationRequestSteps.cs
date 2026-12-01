using Reqnroll;

namespace Fdw.Services.Notifications.Abstractions.Tests.Steps;

/// <summary>The steps of NotificationRequest.feature: a request is made from what it is given, then read back.</summary>
[Binding]
internal sealed class NotificationRequestSteps
{
    private readonly NotificationScenario _scenario;

    public NotificationRequestSteps(NotificationScenario scenario) => _scenario = scenario;

    private NotificationRequest Request => _scenario.Request.ShouldNotBeNull();

    [Given("a request for the channel {string} to the recipient {string} with the subject {string} and the message {string}")]
    public void ARequestFor(string channel, string recipient, string subject, string message)
    {
        _scenario.ChannelName = channel;
        _scenario.Recipients.Add(recipient);
        _scenario.Subject = subject;
        _scenario.Message = message;
    }

    [Given("the priority is high")]
    public void ThePriorityIsHigh() => _scenario.Priority = NotificationPriorities.High;

    [Given("the priority is normal")]
    public void ThePriorityIsNormal() => _scenario.Priority = NotificationPriorities.Normal;

    [Given("the metadata {string} is {string}")]
    public void TheMetadataIs(string key, string value) =>
        _scenario.Metadata = new Dictionary<string, object?> { [key] = value };

    [Given("the correlation id is {string}")]
    public void TheCorrelationIdIs(string correlationId) => _scenario.CorrelationId = correlationId;

    [When("the notification request is created")]
    public void TheNotificationRequestIsCreated() =>
        _scenario.Request = new NotificationRequest(
            _scenario.ChannelName.ShouldNotBeNull(),
            _scenario.Recipients,
            _scenario.Subject.ShouldNotBeNull(),
            _scenario.Message.ShouldNotBeNull(),
            _scenario.Priority.ShouldNotBeNull(),
            _scenario.Metadata,
            _scenario.CorrelationId);

    [When("the request is read as a command")]
    public void TheRequestIsReadAsACommand() => _scenario.Command = Request;

    [Then("the request carries the channel {string}, the recipient {string}, the subject {string} and the message {string}")]
    public void TheRequestCarries(string channel, string recipient, string subject, string message)
    {
        Request.ChannelName.ShouldBe(channel);
        Request.Recipients.ShouldBe(new[] { recipient }, ignoreOrder: false);
        Request.Subject.ShouldBe(subject);
        Request.Message.ShouldBe(message);
    }

    [Then("the request carries the priority {string}, the metadata it was given and the correlation id {string}")]
    public void TheRequestCarriesThePriorityTheMetadataAndTheCorrelationId(string priority, string correlationId)
    {
        Request.Priority.Name.ShouldBe(priority);
        Request.Metadata.ShouldBe(_scenario.Metadata);
        Request.CorrelationId.ShouldBe(correlationId);
    }

    [Then("the request has its own command id and a request id that is that command id as text")]
    public void TheRequestHasItsOwnCommandId()
    {
        Request.CommandId.ShouldNotBe(Guid.Empty);
        Request.RequestId.ShouldBe(Request.CommandId.ToString());
    }

    [Then("the request has the command type {string} and the category {string}")]
    public void TheRequestHasTheCommandTypeAndTheCategory(string commandType, string category)
    {
        Request.CommandType.ShouldBe(commandType);
        Request.Category.ShouldBe(category);
    }

    [Then("the request was created within one second of now")]
    public void TheRequestWasCreatedWithinOneSecondOfNow() =>
        Request.CreatedAt.ShouldBeInRange(
            DateTimeOffset.UtcNow.AddSeconds(-1),
            DateTimeOffset.UtcNow.AddSeconds(1));

    [Then("the request's priority is {string}")]
    public void TheRequestsPriorityIs(string priority) => Request.Priority.Name.ShouldBe(priority);

    [Then("the request has no metadata")]
    public void TheRequestHasNoMetadata() => Request.Metadata.ShouldBeNull();

    [Then("the request has no correlation id")]
    public void TheRequestHasNoCorrelationId() => Request.CorrelationId.ShouldBeNull();

    [Then("the command's creation time is the request's creation time as a date and time")]
    public void TheCommandsCreationTimeIsTheRequestsCreationTime() =>
        _scenario.Command.ShouldNotBeNull().CreatedAt.ShouldBe(Request.CreatedAt.DateTime);
}
