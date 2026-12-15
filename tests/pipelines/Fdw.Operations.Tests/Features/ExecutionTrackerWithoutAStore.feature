@FDW-9639 @Configuration
Feature: A tracker with no operational store is built, and says so when it is used
  Every host registers the Operations domain, including hosts that never track an execution and so name no operational store. Proving the store at
  registration once took every reference host down at boot, so construction is not use: the tracker is built, and each call that needs the store
  answers that none was named. The gateway, the caller and the tenant reach of these trackers refuse to be asked anything, so a call that reached them
  would fail the scenario: these are "strict trackers".

  @P1
  Scenario: A tracker is built without an operational store
    When a strict tracker is built with no operational store
    Then the strict tracker is built

  @P1
  Scenario Outline: A read of a tracker with no store fails, naming the host's missing row, and asks no store
    Given a strict tracker with no operational store
    When the strict tracker is asked for <read>
    Then the strict tracker's call fails, naming "PipelineRuns row"

    Examples:
      | read        |
      | GetItem     |
      | GetEvents   |
      | GetChildren |
      | GetItems    |

  @P1
  Scenario: Closing an item fails rather than writing to a store nobody named
    Given a strict tracker with no operational store
    When the strict tracker is asked to close an item "Interrupted"
    Then the strict tracker's call fails

  @P0 @DataIntegrity
  Scenario Outline: An execution is never closed in a state that does not end it
    Given a strict tracker of the operational store "OperationalStore"
    When the strict tracker is asked to close an item "<state>"
    Then the strict tracker's call fails, naming "not a terminal state"

    Examples:
      | state   |
      | Running |
      | Paused  |
