using Reqnroll;

namespace Fdw.Services.Notifications.Abstractions.Tests.Steps;

/// <summary>The steps of NotificationResult.feature: a result is made for a request and read back.</summary>
[Binding]
internal sealed class NotificationResultSteps
{
    private readonly NotificationScenario _scenario;

    public NotificationResultSteps(NotificationScenario scenario) => _scenario = scenario;

    private NotificationResult Result => _scenario.Result.ShouldNotBeNull();

    private string RequestId => _scenario.RequestId.ShouldNotBeNull();

    [Given("a notification request with the id {string}")]
    public void ANotificationRequestWithTheId(string requestId) => _scenario.RequestId = requestId;

    [When("a success is made for it with the delivery id {string}")]
    public void ASuccessIsMadeForItWithTheDeliveryId(string deliveryId) =>
        _scenario.Result = NotificationResult.Success(RequestId, deliveryId);

    [When("a success is made for it with no delivery id")]
    public void ASuccessIsMadeForItWithNoDeliveryId() => _scenario.Result = NotificationResult.Success(RequestId);

    [When("a delivery is made for it with the delivery id {string}")]
    public void ADeliveryIsMadeForItWithTheDeliveryId(string deliveryId) =>
        _scenario.Result = NotificationResult.Delivered(RequestId, deliveryId);

    [When("a failure is made for it with the error message {string} and the retry count {int}")]
    public void AFailureIsMadeForItWithTheRetryCount(string errorMessage, int retryCount) =>
        _scenario.Result = NotificationResult.Failed(RequestId, errorMessage, retryCount);

    [When("a failure is made for it with the error message {string} and no retry count stated")]
    public void AFailureIsMadeForItWithNoRetryCount(string errorMessage) =>
        _scenario.Result = NotificationResult.Failed(RequestId, errorMessage);

    [When("a rejection is made for it with the reason {string}")]
    public void ARejectionIsMadeForItWithTheReason(string reason) =>
        _scenario.Result = NotificationResult.Rejected(RequestId, reason);

    [When("a pending result is made for it")]
    public void APendingResultIsMadeForIt() => _scenario.Result = NotificationResult.Pending(RequestId);

    [Then("the result is for the request {string}")]
    public void TheResultIsForTheRequest(string requestId) => Result.RequestId.ShouldBe(requestId);

    [Then("the result is a success with the status Sent")]
    public void TheResultIsASuccessWithTheStatusSent()
    {
        Result.IsSuccess.ShouldBeTrue();
        Result.Status.ShouldBe(NotificationStatuses.Sent);
    }

    [Then("the result is a success with the status Delivered")]
    public void TheResultIsASuccessWithTheStatusDelivered()
    {
        Result.IsSuccess.ShouldBeTrue();
        Result.Status.ShouldBe(NotificationStatuses.Delivered);
    }

    [Then("the result is not a success and its status is Failed")]
    public void TheResultIsNotASuccessAndItsStatusIsFailed()
    {
        Result.IsSuccess.ShouldBeFalse();
        Result.Status.ShouldBe(NotificationStatuses.Failed);
    }

    [Then("the result is not a success and its status is Rejected")]
    public void TheResultIsNotASuccessAndItsStatusIsRejected()
    {
        Result.IsSuccess.ShouldBeFalse();
        Result.Status.ShouldBe(NotificationStatuses.Rejected);
    }

    [Then("the result is not a success and its status is Pending")]
    public void TheResultIsNotASuccessAndItsStatusIsPending()
    {
        Result.IsSuccess.ShouldBeFalse();
        Result.Status.ShouldBe(NotificationStatuses.Pending);
    }

    [Then("the result has no error message")]
    public void TheResultHasNoErrorMessage() => Result.ErrorMessage.ShouldBeNull();

    [Then("the result's error message is {string}")]
    public void TheResultsErrorMessageIs(string errorMessage) => Result.ErrorMessage.ShouldBe(errorMessage);

    [Then("the result has no delivery id")]
    public void TheResultHasNoDeliveryId() => Result.DeliveryId.ShouldBeNull();

    [Then("the result's delivery id is {string}")]
    public void TheResultsDeliveryIdIs(string deliveryId) => Result.DeliveryId.ShouldBe(deliveryId);

    [Then("the result's retry count is {int}")]
    public void TheResultsRetryCountIs(int retryCount) => Result.RetryCount.ShouldBe(retryCount);

    [Then("the result was sent within one second of now")]
    public void TheResultWasSentWithinOneSecondOfNow() =>
        Result.SentAt.ShouldBeInRange(
            DateTimeOffset.UtcNow.AddSeconds(-1),
            DateTimeOffset.UtcNow.AddSeconds(1));
}
