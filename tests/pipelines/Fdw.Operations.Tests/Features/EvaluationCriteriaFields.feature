@FDW-3936 @FDW-9493 @FDW-9589 @P0 @Etl
Feature: The fields an evaluation rule reads and the policy types its rules fire
  A rule's criteria reads each field it names once, however its groups nest them, so the runner says once which fields were not measured. The rules fire
  the policies of the eight policy types. (FDW-9589: kept from the 1.8.0 evaluator's feature; the runner's judging is RulesOfAnEvaluation.feature in the ETL tests.)

  Scenario: The fields a criteria reads are listed once each, through groups
    Then the fields read by "consecutiveFailures" or by "rowsRejected" and "CONSECUTIVEFAILURES" together are "consecutiveFailures, rowsRejected"

  Scenario: The policy types are the eight
    Then the policy types are "Alert, Continue, DisableConnection, DisablePipeline, HoldNewRuns, Notify, PauseSchedule, StopRun"
