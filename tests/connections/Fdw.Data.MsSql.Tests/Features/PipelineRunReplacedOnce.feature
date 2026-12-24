@FDW-10398 @RealSqlServer @P0
Feature: A run its host's stop cut off is replaced by one new run, whichever moment the next stop comes
  Runs on a scratch database of the SQL Server FDW_TEST_MSSQL_CONNECTION gives. Without it each scenario is skipped.
  Replacing the run takes nine steps in one transaction: eight writes and the commit.

  Scenario Outline: The host stops while it replaces the run
    Given a run that was running, and one it had started, when their host stopped, in a <store> store
    When the next host stops at step <step> of replacing the run
    Then the old run and its request are stored as they were, and no new run is
    When another host takes up the runs
    Then one new run is stored whole and the old runs have ended

    Examples:
      | store    | step |
      | stored   | 1    |
      | stored   | 2    |
      | stored   | 3    |
      | stored   | 4    |
      | stored   | 5    |
      | stored   | 6    |
      | stored   | 7    |
      | stored   | 8    |
      | stored   | 9    |
      | declared | 1    |
      | declared | 2    |
      | declared | 3    |
      | declared | 4    |
      | declared | 5    |
      | declared | 6    |
      | declared | 7    |
      | declared | 8    |
      | declared | 9    |

  Scenario Outline: The host stops after it replaced the run and before it starts the new one
    Given a run that was running, and one it had started, when their host stopped, in a <store> store
    When the next host replaces the run in 9 steps and stops
    Then one new run is stored whole and the old runs have ended
    When another host takes up the runs
    Then that host has the new run to start, and nothing else
    And one new run is stored whole and the old runs have ended

    Examples:
      | store    |
      | stored   |
      | declared |

  Scenario Outline: Two hosts replace one run at the same moment
    Given a run that was running, and one it had started, when their host stopped, in a <store> store
    When two hosts replace the run at the same moment
    Then one of them has the new run to start
    And one new run is stored whole and the old runs have ended

    Examples:
      | store    |
      | stored   |
      | declared |
