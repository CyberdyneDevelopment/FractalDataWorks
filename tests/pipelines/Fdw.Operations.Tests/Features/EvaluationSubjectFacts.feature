@FDW-9499 @Evaluations
Feature: Each subject reports the facts its option declares
  A subject is an option of EvaluationSubjects and a record that carries its facts typed. What the option declares is what an evaluator can read and what the
  console offers, so the record reports exactly those facts, by the same names, and says which option it is.

  @P1
  Scenario: Every subject record reports exactly the facts its option declares and is that option
    Then every subject's record reports the facts its option declares
    And every subject's record says it is that subject

  @P1
  Scenario Outline: A subject's facts are those of its record
    Then the subject "<subject>" is reported as a "<record>" with the facts "<facts>"

    Examples:
      | subject         | record              | facts                                                                                                                       |
      | PipelineRun     | PipelineRun         | outcome, queuedAt, startedAt, completedAt, runTime, recordsExtracted, recordsTransformed, recordsLoaded, recordsFailed, scheduleName |
      | ComponentRun    | ComponentRun        | rowsIn, rowsOut, rejected, runTime, resultCode                                                                              |
      | RunQueue        | RunQueue            | waitingRuns                                                                                                                 |
      | ScheduleFire    | ScheduleFireAttempt | scheduledAt, triggeredAt, started, consecutiveFailures                                                                      |
      | DataSetRead     | DataSetRead         | rowCount                                                                                                                    |
      | ConnectionCheck | ConnectionCheck     | succeeded, latency                                                                                                          |
      | PipelineWatch   | PipelineWatch       | lastRunAt, runningRuns, longestRunning, queuedRuns, longestQueued                                                           |
      | ScheduleWatch   | ScheduleWatch       | nextFireAt, lastFireAt, firesMissed                                                                                         |
