@FDW-10512 @RealSqlServer @P0
Feature: A running run stops with the run that started it
  Runs on a scratch database of the SQL Server FDW_TEST_MSSQL_CONNECTION gives. Without it each scenario is skipped.
  Each run goes through the request processor. Its work goes on until the scenario stops it.

  Scenario Outline: The run that started it is stopped
    Given run "first" is running
    And run "second", started by run "first", is running
    And run "third", started by run "second", is running
    When run "first" <stop>
    Then run "second" is told to stop
    When the work of run "second" stops
    Then run "third" is told to stop
    And run "first" is open in its record and in the run history
    And run "second" is open in its record and in the run history
    And run "third" is open in its record and in the run history
    When the work of run "third" stops
    Then run "first" ends as "<state>"
    And run "second" ends as "Cancelled"
    And run "third" ends as "Cancelled"
    And run "third" ended before run "second"
    And run "second" ended before run "first"
    And the reason of run "second" is that run "first" ended as "<state>"
    And the reason of run "third" is that run "second" ended as "Cancelled"
    And no run has a stored request

    Examples:
      | stop         | state     |
      | is cancelled | Cancelled |
      | times out    | TimedOut  |

  Scenario: Two runs it started are told at the same time
    Given run "first" is running
    And run "second", started by run "first", is running
    And run "third", started by run "first", is running
    When run "first" is cancelled
    Then run "second" is told to stop
    And run "third" is told to stop
    When the work of run "second" stops
    And the work of run "third" stops
    Then run "first" ends as "Cancelled"
    And run "second" ends as "Cancelled"
    And run "third" ends as "Cancelled"
    And no run has a stored request

  Scenario: The waiting run starts while it is being ended
    Given run "first" is running
    And run "second", started by run "first", is waiting
    When run "first" is cancelled, and run "second" starts while it is being ended
    Then run "second" is told to stop
    And run "first" is open in its record and in the run history
    And run "second" is open in its record and in the run history
    When the work of run "second" stops
    Then run "first" ends as "Cancelled"
    And run "second" ends as "Cancelled"
    And no run has a stored request

  Scenario: The run finishes its work after it is told to stop
    Given run "first" is running
    And run "second", started by run "first", is running
    When run "first" is cancelled
    Then run "second" is told to stop
    When the work of run "second" finishes
    Then run "first" ends as "Cancelled"
    And the record of run "second" is "Completed" and its run history "Succeeded"
    And no run has a stored request

  Scenario Outline: The run that started it ends by itself
    Given run "first" is running
    And run "second", started by run "first", is running
    When the work of run "first" <end>
    Then the record of run "first" is "<state>"
    And run "second" is not told to stop
    And run "second" is open in its record and in the run history
    When the work of run "second" finishes
    Then the record of run "second" is "Completed" and its run history "Succeeded"

    Examples:
      | end      | state     |
      | finishes | Completed |
      | fails    | Failed    |

  Scenario: An answer started the run
    Given run "first" is running
    And run "second", started by an answer to run "first", is running
    When run "first" is cancelled
    Then run "first" ends as "Cancelled"
    And run "second" is not told to stop
    And run "second" is open in its record and in the run history
    When the work of run "second" finishes
    Then the record of run "second" is "Completed" and its run history "Succeeded"

  Scenario: The host of both runs stops
    Given run "first" is running
    And run "second", started by run "first", is running
    When the host stops
    And the work of run "first" stops
    And the work of run "second" stops
    Then the record of run "first" is "Interrupted"
    And the record of run "second" is "Interrupted"
    When the next host starts
    Then the next host starts one new run
    And run "first" has ended in its record and in the run history
    And run "second" has ended in its record and in the run history

  Scenario: The run that started it is cancelled while the host stops
    Given run "first" is running
    And run "second", started by run "first", is running
    When the host stops
    And the work of run "second" stops
    Then the record of run "second" is "Interrupted"
    When run "first" is cancelled
    Then run "first" ends as "Cancelled"
    When the next host starts
    Then the next host starts no run
    And run "second" has ended in its record and in the run history
    And no run has a stored request

  Scenario: The host stops an answer's run with the run that asked
    Given run "first" is running
    And run "second", started by an answer to run "first", is running
    When the host stops
    And the work of run "first" stops
    And the work of run "second" stops
    And the next host starts
    Then the next host starts two new runs

  Scenario Outline: The run it started does not react to the stop
    Given a stopped run waits 2 seconds for the runs it started
    And run "first" is running
    And run "second", started by run "first", is running
    And run "third", started by run "second", is running
    When run "first" <stop>
    Then run "first" ends as "<state>"
    And run "second" is told to stop
    And run "third" is told to stop
    And run "second" is open in its record and in the run history
    When the work of run "third" stops
    And the work of run "second" stops
    Then run "third" ends as "Cancelled"
    And run "second" ends as "Cancelled"
    And no run has a stored request

    Examples:
      | stop         | state     |
      | is cancelled | Cancelled |
      | times out    | TimedOut  |

  Scenario: The time to wait is not set
    Given the time a stopped run waits for the runs it started is not set
    And run "first" is running
    And run "second", started by run "first", is running
    When run "first" times out
    Then run "first" ends as "TimedOut"
    And run "second" is told to stop
    And run "second" is open in its record and in the run history
    When the work of run "second" stops
    Then run "second" ends as "Cancelled"

  Scenario: The host is lost while the run it started does not react to the stop
    Given a stopped run waits 2 seconds for the runs it started
    And run "first" is running
    And run "second", started by run "first", is running
    When run "first" times out
    Then run "first" ends as "TimedOut"
    And run "second" is open in its record and in the run history
    When the host is lost and the next host starts
    Then the next host starts no run
    And run "second" has ended in its record and in the run history
    And no run has a stored request
    When the work of run "second" stops
    Then the record of run "second" is "Interrupted"

  @FDW-10521
  Scenario Outline: The host is lost before a stopped run has ended
    Given run "first" is running
    When run "first" <stop>, and does not react
    Then the record of run "first" has its stop "<code>"
    And run "first" is open in its record and in the run history
    When the host is lost and the next host starts
    Then the next host starts no run
    And run "first" is ended as "<state>" with the reason "<reason>"
    And no run has a stored request
    When the work of run "first" stops
    Then run "first" ends as "<state>"

    Examples:
      | stop                        | code              | state     | reason                                |
      | times out                   | TimedOut          | TimedOut  | The run exceeded the 3600 second      |
      | is stopped by an evaluation | EvaluationStopped | Cancelled | Too many rows were rejected           |
      | is cancelled                | Cancelled         | Cancelled | Execution was cancelled               |

  @FDW-10521
  Scenario: The host is lost before a run cancelled through the API has ended
    Given run "first" is running
    When run "first" is cancelled through the API, and does not react
    And the host is lost and the next host starts
    Then the next host starts no run
    And run "first" has ended in its record and in the run history
    And no run has a stored request
    When the work of run "first" stops
    Then run "first" ends as "Cancelled"

  @FDW-10521
  Scenario: The host is lost before a stopped run and the run it started have ended
    Given run "first" is running
    And run "second", started by run "first", is running
    When run "first" times out, and does not react
    Then the record of run "first" has its stop "TimedOut"
    When the host is lost and the next host starts
    Then the next host starts no run
    And run "first" is ended as "TimedOut" with the reason "The run exceeded the 3600 second"
    And run "second" has ended in its record and in the run history
    And no run has a stored request

  @FDW-10521
  Scenario: The host is lost before a stopped run carried out at once has ended
    Given run "first", carried out at once, is running
    When run "first" times out, and does not react
    Then the record of run "first" has its stop "TimedOut"
    When the host is lost and the next host starts
    Then the next host starts no run
    When the next host ends run "first", carried out at once
    Then run "first" is ended as "TimedOut" with the reason "The run exceeded the 3600 second"

  @FDW-10521
  Scenario: The host is lost while a run nobody stopped is running
    Given run "first" is running
    When the host is lost and the next host starts
    Then the next host starts one new run
    And run "first" has ended in its record and in the run history
