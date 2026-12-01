@FDW-7950 @P2 @CoreFramework
Feature: Notification result
  A notification result says which request it answers, whether the notification went out, its status, any error message and delivery id, how often it was retried and when it was sent.
  Converted from NotificationResultTests (7 tests, all converted).

  Scenario: A success with a delivery id is a sent result that carries the delivery id
    Given a notification request with the id "test-request-123"
    When a success is made for it with the delivery id "delivery-456"
    Then the result is for the request "test-request-123"
    And the result is a success with the status Sent
    And the result has no error message
    And the result's delivery id is "delivery-456"
    And the result's retry count is 0
    And the result was sent within one second of now

  Scenario: A success with no delivery id is a sent result that has no delivery id
    Given a notification request with the id "test-request-123"
    When a success is made for it with no delivery id
    Then the result is for the request "test-request-123"
    And the result is a success with the status Sent
    And the result has no error message
    And the result has no delivery id
    And the result's retry count is 0

  Scenario: A delivery is a delivered result that carries the delivery id
    Given a notification request with the id "test-request-123"
    When a delivery is made for it with the delivery id "delivery-456"
    Then the result is for the request "test-request-123"
    And the result is a success with the status Delivered
    And the result has no error message
    And the result's delivery id is "delivery-456"
    And the result's retry count is 0
    And the result was sent within one second of now

  Scenario: A failure carries its error message and its retry count and is not a success
    Given a notification request with the id "test-request-123"
    When a failure is made for it with the error message "Connection failed" and the retry count 3
    Then the result is for the request "test-request-123"
    And the result is not a success and its status is Failed
    And the result's error message is "Connection failed"
    And the result has no delivery id
    And the result's retry count is 3
    And the result was sent within one second of now

  Scenario: A failure with no retry count stated has a retry count of 0
    Given a notification request with the id "test-request-123"
    When a failure is made for it with the error message "Connection failed" and no retry count stated
    Then the result is for the request "test-request-123"
    And the result is not a success and its status is Failed
    And the result's error message is "Connection failed"
    And the result has no delivery id
    And the result's retry count is 0

  Scenario: A rejection carries its reason as the error message and is not a success
    Given a notification request with the id "test-request-123"
    When a rejection is made for it with the reason "Invalid recipient"
    Then the result is for the request "test-request-123"
    And the result is not a success and its status is Rejected
    And the result's error message is "Invalid recipient"
    And the result has no delivery id
    And the result's retry count is 0
    And the result was sent within one second of now

  Scenario: A pending result is not a success and has no error message and no delivery id
    Given a notification request with the id "test-request-123"
    When a pending result is made for it
    Then the result is for the request "test-request-123"
    And the result is not a success and its status is Pending
    And the result has no error message
    And the result has no delivery id
    And the result's retry count is 0
    And the result was sent within one second of now
