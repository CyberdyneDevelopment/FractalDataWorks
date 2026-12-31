@FDW-10331 @RealSqlServer @P0
Feature: A scheduled fire starts one run, whichever moment its host stops at
  Runs on a scratch database of the SQL Server FDW_TEST_MSSQL_CONNECTION gives. Without it each scenario is skipped.

  Scenario: The host stops before the run is committed
    Given a host that stops as it commits a run
    When that host accepts the fire
    Then nothing of the fire is stored
    When the fire is repeated on another host
    Then one whole run of the fire is stored

  Scenario Outline: A fire accepted for a caller that does not act in its tenant is refused
    When a host accepts the fire for <caller>
    Then the fire is refused because the caller does not act in its tenant
    And nothing of the fire is stored

    Examples:
      | caller                     |
      | a caller of another tenant |
      | no caller                  |

  Scenario: The store ends the accept of a fire as a deadlock victim
    Given a host whose first accept meets another writer that holds what it needs and waits for what it holds
    When that host's accept is the deadlock victim
    Then one whole run of the fire is stored

  Scenario: The host stops after the run is stored and before it is started
    Given the fire's run is stored and its host has stopped
    When another host starts the stored runs
    And that host starts the stored runs again
    Then that host queued the run once

  Scenario: The fire is repeated after its run was stored
    Given the fire's run is stored and its host has stopped
    When the fire is repeated on another host
    Then the repeat answers the stored run
    And one whole run of the fire is stored

  Scenario: Two hosts accept one fire at the same moment
    When two hosts accept each of 20 fires at the same moment
    Then each fire has one whole run and both hosts answer it

  Scenario: Two hosts start one stored run at the same moment
    Given the fire's run is stored and its host has stopped
    When two hosts start the run at the same moment
    Then one of them runs it

  Scenario: A run that could not be started is taken back
    Given the fire's run is stored and its host has stopped
    When another host takes the run back
    Then the fire has no key and no stored request, and its run ended as "Failed"
    When the fire is repeated on another host
    Then the repeat stores a new run

  Scenario: A run that has started is not taken back
    Given the fire's run is stored and its host has stopped
    And another host has started the run
    When another host takes the run back
    Then the run is not taken back

  Scenario: A key an earlier version claimed and never bound
    Given an earlier version claimed the fire's key and stored no run
    When the fire is repeated on another host
    Then the repeat is refused because the fire is in progress

  Scenario Outline: The live copy takes over a run of the other copy after the set time
    Given the copy on slot "a" stored the fire's run and stopped
    When the copy on slot "b", live for <seconds> seconds of the 300 set, starts the stored runs
    Then the copy on slot "b" queued <runs> runs and the run states slot "<slot>"

    Examples:
      | seconds | runs | slot |
      | 299     | 0    | a    |
      | 300     | 1    | b    |

  @FDW-10386
  Scenario: The host stops before a run another run started is committed
    Given the fire's run is stored and its host has stopped
    And a host that stops as it commits a run
    When that host stores a run the fire's run started
    Then the fire's run is the only run stored

  @FDW-10386
  Scenario: A run whose parent run is open is left to that parent
    Given the fire's run started another run and its host has stopped
    When another host starts the stored runs
    Then that host queued the run once

  @FDW-10386
  Scenario: A run whose parent run has ended is started once
    Given the fire's run started another run and its host has stopped
    When another host takes the run back
    And another host starts the stored runs
    And that host starts the stored runs again
    Then that host queued the run the fire's run started once
