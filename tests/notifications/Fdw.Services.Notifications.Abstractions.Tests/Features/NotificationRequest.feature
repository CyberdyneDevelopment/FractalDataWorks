@FDW-7950 @P2 @CoreFramework
Feature: Notification request
  A notification request holds what is to be sent, to whom and how urgently, and gives itself an identity and a creation time.
  Converted from NotificationRequestTests (3 of 4 tests; the test that only read back a builder it was handed is not converted).

  Scenario: A notification request carries everything it was created with and gets its own identity and creation time
    Given a request for the channel "Email" to the recipient "user@example.com" with the subject "Test Subject" and the message "Test Message"
    And the priority is high
    And the metadata "key" is "value"
    And the correlation id is "correlation-123"
    When the notification request is created
    Then the request carries the channel "Email", the recipient "user@example.com", the subject "Test Subject" and the message "Test Message"
    And the request carries the priority "High", the metadata it was given and the correlation id "correlation-123"
    And the request has its own command id and a request id that is that command id as text
    And the request has the command type "Notification" and the category "Notifications"
    And the request was created within one second of now

  Scenario: A notification request created without metadata or a correlation id has neither
    Given a request for the channel "Email" to the recipient "user@example.com" with the subject "Test" and the message "Message"
    And the priority is normal
    When the notification request is created
    Then the request's priority is "Normal"
    And the request has no metadata
    And the request has no correlation id

  Scenario: A notification request read as a command reports its creation time as a date and time
    Given a request for the channel "Email" to the recipient "user@example.com" with the subject "Subject" and the message "Message"
    And the priority is normal
    When the notification request is created
    And the request is read as a command
    Then the command's creation time is the request's creation time as a date and time
