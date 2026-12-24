@FDW-10509 @RealSqlServer @P0
Feature: A waiting run ends with the run that started it
  Runs on a scratch database of the SQL Server FDW_TEST_MSSQL_CONNECTION gives. Without it each scenario is skipped.
  Ending the waiting run takes five steps in one transaction: four writes and the commit.

  Scenario Outline: The run that started it is stopped
    Given a running <mode> run, and a waiting run it started, in a <store> store
    When <stop>
    Then the running run's record is "<state>"
    And the waiting run does not start
    And the waiting run is Cancelled in its record and in the run history
    And the waiting run's reason is that the running run ended as "<state>"
    And the waiting run has no stored request

    Examples:
      | mode    | store    | stop                              | state       |
      | queued  | stored   | the running run is cancelled      | Cancelled   |
      | queued  | stored   | the running run times out         | TimedOut    |
      | queued  | stored   | the host of the running run stops | Interrupted |
      | at-once | stored   | the host of the running run stops | Interrupted |
      | queued  | declared | the running run is cancelled      | Cancelled   |
      | queued  | declared | the running run times out         | TimedOut    |
      | queued  | declared | the host of the running run stops | Interrupted |
      | at-once | declared | the host of the running run stops | Interrupted |

  Scenario Outline: The host stops while it ends the waiting run
    Given a running queued run, and a waiting run it started, in a stored store
    When the running run is cancelled and its host stops at step <step> of ending the waiting run
    Then the waiting run and its request are stored as they were
    When the next host starts
    Then the waiting run is Cancelled in its record and in the run history
    And the waiting run has no stored request

    Examples:
      | step |
      | 1    |
      | 2    |
      | 3    |
      | 4    |
      | 5    |

  Scenario: An earlier version ended the waiting run in its record only
    Given a waiting run an earlier version ended in its record only
    When the next host starts
    Then the waiting run is Cancelled in its record and in the run history
    And the waiting run has no stored request
