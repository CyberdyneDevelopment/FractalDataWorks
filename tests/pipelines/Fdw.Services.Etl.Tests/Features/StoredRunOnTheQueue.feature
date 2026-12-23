@FDW-10331 @P0
Feature: A stored run is queued and run once

  Scenario: A stored run queued twice is on the queue once
    Given a queue with room for 2 runs
    When a stored run is queued twice
    Then both calls are accepted and the queue holds the run once
    And its request was not stored again

  Scenario: A stored run a full queue refuses stays stored
    Given a queue with room for 1 runs
    And another run fills the queue
    When a stored run is queued
    Then the queue refuses the run and its request stays stored
    And the run is no longer in hand

  Scenario Outline: One starter of a stored run may run it
    Given a stored run whose record is "<state>"
    When a starter asks to run it
    Then the starter <answer>

    Examples:
      | state     | answer                                |
      | Scheduled | may run it                            |
      | Running   | leaves it and keeps the claim         |
      | Completed | leaves it and gives back the claim    |

  Scenario: A copy that is not live leaves a run accepted while it was live
    Given a stored run whose record is "Scheduled"
    And the starter's copy is standby
    When a starter asks to run it
    Then the starter leaves it and gives back the claim
    And the record was not changed

  Scenario: The stored request keeps how the run starts
    When a stored request of the mode "AtOnce" that starts on the live copy is written and read
    Then the request read has the mode "AtOnce" and starts on the live copy
