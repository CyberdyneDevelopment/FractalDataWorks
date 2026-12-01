@FDW-7950 @P2 @CoreFramework
Feature: Notification request builder
  A notification request builder collects the parts of a request and builds the request from them.
  Converted from NotificationRequestBuilderTests (3 of 11 tests). The other 8 only asserted that a chained call returns the same builder; every one of those calls is made in the first scenario, and the built request shows what each call set.

  Scenario: A builder given every part builds a request that holds all of them
    Given a request builder for the channel "Email"
    And the recipient "user@example.com" is added
    And the recipients "user1@example.com" and "user2@example.com" are added together
    And the subject is set to "Subject"
    And the message is set to "Message"
    And the priority is set to high
    And the metadata "key1" is set to "value1"
    And the metadata "key2" is set to "value2"
    And the correlation id is set to "correlation-123"
    When the request is built
    Then the built request is for the channel "Email"
    And the built request holds the recipients "user@example.com", "user1@example.com" and "user2@example.com"
    And the built request has the subject "Subject" and the message "Message"
    And the built request has the priority "High"
    And the built request has the metadata "key1" as "value1" and "key2" as "value2"
    And the built request has the correlation id "correlation-123"

  Scenario: A builder given one recipient and then two more builds a request that holds all three
    Given a request builder for the channel "Email"
    And the recipient "user1@example.com" is added
    And the recipients "user2@example.com" and "user3@example.com" are added together
    And the subject is set to "Subject"
    And the message is set to "Message"
    When the request is built
    Then the built request holds 3 recipients
    And the built request holds the recipients "user1@example.com", "user2@example.com" and "user3@example.com"

  Scenario: A request built with no metadata added still has its metadata present
    Given a request builder for the channel "Email"
    And the recipient "user@example.com" is added
    And the subject is set to "Subject"
    And the message is set to "Message"
    When the request is built
    Then the built request has its metadata present though none was added
