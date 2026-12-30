@FDW-9502 @FDW-9643 @P0 @Slots @Etl
Feature: The ExecutionMonitor run sweep judges the watched pipelines on the live copy only
  A run that never ends raises no event, so a sweep on the ETL host reports every pipeline an ExecutionMonitor evaluation watches as a
  PipelineWatch, on a timer. Only the live copy of an A/B slot app sweeps, and it asks its role before every pass, because a swap changes a
  running copy's role. The entries both copies share keep an occurrence from firing twice: the run that overran is the occurrence.

  Scenario: A standby copy's sweep judges nothing
    Given a pipeline watched by an ExecutionMonitor that fires when a run overruns 300 seconds
    And a run of the pipeline started 600 seconds ago and has not ended
    When a copy whose role says standby runs its sweep
    Then the sweep read no watched pipeline
    And the ExecutionMonitor's policy acted 0 times

  Scenario: A live copy's sweep judges the watched pipeline and fires on the run that overran
    Given a pipeline watched by an ExecutionMonitor that fires when a run overruns 300 seconds
    And a run of the pipeline started 600 seconds ago and has not ended
    When a copy whose role says live runs its sweep
    Then the pipeline was measured 1 time
    And the ExecutionMonitor's policy acted 1 time

  Scenario: Two copies swap roles while a run overruns, and the occurrence fires once, from the first live sweep
    Given a pipeline watched by an ExecutionMonitor that fires when a run overruns 300 seconds
    And a run of the pipeline started 600 seconds ago and has not ended
    When a copy whose role says live runs its sweep
    And the roles swap, and the other copy, now live, runs its sweep
    Then the pipeline was measured 2 times
    And the ExecutionMonitor's policy acted 1 time
