@FDW-4945 @FDW-9639 @DataIntegrity
Feature: An item's next event number is read, never guessed
  When the last event number of an item cannot be read, no event is written with a guessed number: the event or the state change fails with its own
  code (FDW-4945). "The running workflow item" is a running Workflow the system changes.

  @P0
  Scenario: An event whose number cannot be read fails with its own code and writes nothing
    Given the running workflow item, whose events cannot be read: "the event read failed"
    When the system records the event "Note" on the running workflow item
    Then the event is refused with the code "OPERATIONS-71005" and the message "the event read failed"
    And nothing was written for the running workflow item

  @P0
  Scenario: A state change whose event number cannot be read fails before it changes the item
    Given the running workflow item, whose events cannot be read: "the event read failed"
    When the system moves the running workflow item to "Completed"
    Then the state change is refused with the code "OPERATIONS-71005"
    And nothing was written for the running workflow item

  @P1
  Scenario: The first event of an item that has none is numbered 1
    Given the running workflow item, which has no events
    When the system records the event "Note" on the running workflow item
    Then the event is recorded with the number 1
