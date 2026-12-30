@FDW-3161 @FDW-3975 @FDW-9493 @FDW-9495 @Etl
Feature: The monitor of evaluations on waiting runs
  A run that arrives is taken or refused by the owner the levels choose and the gate; a level configuration that cannot be read, or a pipeline or
  schedule it does not know, fails with nothing assumed; and the waiting runs it is told of reach the evaluations of the run queue.

  @P0
  Scenario: A holding rule of the owner the levels choose refuses the run, and the queue the monitor was told of is what it counts
    Given the levels: the server "Own", the pipeline "P" "Inherit"
    And the evaluations hold the rule 1 of "Queue full"
    And the monitor is told 3 runs of "P" wait
    When the monitor checks a run of "P"
    Then the monitor stops the run under "Queue full"
    And the evaluations were asked about the server, now

  @P0
  Scenario: A pipeline whose level applies no evaluations is taken without asking the evaluations
    Given the levels: the server "Own", the pipeline "P" "None"
    And the evaluations hold the rule 1 of "Queue full"
    When the monitor checks a run of "P"
    Then the monitor takes the run
    And the evaluations were not asked

  @P0
  Scenario: A level configuration that cannot be read fails with nothing assumed
    Given the levels cannot be read: "the server states no level"
    When the monitor checks a run of "P"
    Then the check fails, saying "no level"

  @P0
  Scenario Outline: A pipeline or schedule the levels do not know fails with nothing assumed
    Given the levels: the server "Own", the pipeline "P" "Inherit"
    When the monitor checks a run of "<pipeline>" fired by the schedule "<schedule>"
    Then the check fails, saying "<words>"

    Examples:
      | pipeline | schedule | words   |
      | Unknown  | Nightly  | Unknown |
      | P        | Gone     | Gone    |

  @P0
  Scenario: The waiting runs the monitor evaluates are reported to the evaluations of the run queue
    Given the levels: the server "Own"
    When the monitor evaluates 2 waiting runs of "P"
    Then the waits were reported for the "Pipeline" and the "Server"
    And the server's report says 2 runs wait
