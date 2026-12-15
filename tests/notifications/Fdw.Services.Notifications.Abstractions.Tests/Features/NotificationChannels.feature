@FDW-7950 @P2 @CoreFramework
Feature: Notification channels
  A notification channel states its name, its description, whether it sends in batches, takes rich content and takes attachments, and its longest message. The Email and Webhook names are public identifiers that channels are looked up by.
  Converted from NotificationChannelBaseTests (3 of 4 tests; the test that only read back the values it was handed is not converted).

  Scenario: A channel created with only a name and a description sends in batches, takes rich content but no attachments, and has no length limit
    When a channel is created with only the name "DefaultChannel" and the description "Default test channel"
    Then the channel's name is "DefaultChannel"
    And the channel supports batch sending and rich content but not attachments
    And the channel has no maximum message length

  Scenario: The Email channel is described as SMTP email notifications and supports batches, rich content and attachments with no length limit
    When the Email channel is created
    Then the channel's name is "Email"
    And the channel's description is "SMTP email notifications"
    And the channel supports batch sending, rich content and attachments
    And the channel has no maximum message length

  Scenario: The Webhook channel is described as generic HTTP webhook notifications and supports batches and rich content but not attachments, with no length limit
    When the Webhook channel is created
    Then the channel's name is "Webhook"
    And the channel's description is "Generic HTTP webhook notifications"
    And the channel supports batch sending and rich content but not attachments
    And the channel has no maximum message length
