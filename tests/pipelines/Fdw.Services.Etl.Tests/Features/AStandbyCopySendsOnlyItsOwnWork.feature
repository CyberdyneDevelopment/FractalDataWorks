@FDW-8432 @P0 @Slots
Feature: A standby copy sends only what its own work produced
  Four senders keep running on a standby copy, because what they send is what a request to that copy produced (Release-
  Supervisor's ruling on FDW-8432): the components publisher, the wait reporter, the event relay flusher and the event log
  sink. None of them reads a store for its work: each sends from what this process holds. A cloned store holds the other
  copy's runs, so each is shown to send nothing, and to read none of those runs, while this copy runs nothing of its own.

  Background:
    Given the stores hold a run of "nightly-load" that another copy is running
    And this copy runs no run of its own

  Scenario: The components publisher broadcasts nothing
    When the components publisher ticks
    Then no components were broadcast
    And the run of the other copy was not read

  Scenario: The wait reporter reports nothing
    When the wait reporter reports this copy's queue
    Then no wait was reported
    And the run of the other copy was not read
