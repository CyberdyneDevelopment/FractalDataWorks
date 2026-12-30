@FDW-8698 @FDW-9639 @P0 @DataIntegrity
Feature: A change of an execution item writes only the fields it changes
  With ops.ExecutionItem's TenantId typed Metadata and its ResultMessage typed Descriptive, a plain read returns the item with both at their defaults
  (FDW-8698). A state change, or the end of a run, once wrote the whole item back and set the tenant to the empty Id and the message to nothing. The
  tracker's updates state the fields they change, so neither field is ever in one of them.

  Background:
    Given a running job read with its tenant and its result message withheld

  Scenario: A state change writes only the state and its times, never the tenant or the result message
    When the system moves the withheld job to "Completed"
    Then the change of the withheld job succeeds
    And the updates of the withheld job state "State, StartedAt, CompletedAt, DurationMs"
    And no update of the withheld job states "TenantId"
    And no update of the withheld job states "ResultMessage"

  Scenario: The end of a run writes its result and its state in one update, never the tenant
    When the system ends the withheld job as failed with the code "Failed" and the message "the load failed"
    Then the change of the withheld job succeeds
    And the updates of the withheld job state "State, StartedAt, CompletedAt, DurationMs, ResultCode, ResultMessage"
    And no update of the withheld job states "TenantId"
