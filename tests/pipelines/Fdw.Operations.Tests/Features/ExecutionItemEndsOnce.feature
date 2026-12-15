@FDW-6986 @FDW-9639 @P0 @DataIntegrity
Feature: An execution item that has ended is not written again
  A run whose record the recovery of half-done runs closed Interrupted may reach its own end afterwards (FDW-6986). That second end neither reopens the
  item nor overwrites the code and the message of the first, or the item would say one thing in its state and another in its reason.

  Scenario: A second end of an item that ended writes nothing and keeps the first end's state, code and message
    Given an item that ended "Interrupted" with the code "PipelineRunEndedHalfDone" and the message "ended half-done"
    When the system ends the item again as failed with the code "Failed" and the message "the claim lapsed"
    Then the second end is refused
    And the ended item is still "Interrupted" with the code "PipelineRunEndedHalfDone" and the message "ended half-done"
    And nothing was written to the ended item
