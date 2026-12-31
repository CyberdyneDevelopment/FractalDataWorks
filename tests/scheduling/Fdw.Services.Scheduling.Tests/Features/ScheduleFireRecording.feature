@FDW-9505 @FDW-9493 @P0 @Scheduling
Feature: A schedule's fire is recorded as an execution item of its tenant, closed with why it failed
  The recorder opens a ScheduleFire item for a fire and closes it with how the fire ended. An execution item always belongs to a tenant, so the
  fire of a schedule that states no tenant opens none: that is a normal fire, logged at Debug and never as an error, and its history row is still
  written. A fire that failed closes its item with the failure's code and the text written for a caller. When the failure relays a downstream's refusal (an HTTP client's
  UpstreamResourceNotFound that carries the ETL host's own code), the item keeps the downstream's code, which is the one that says why.

  Scenario: The fire of a schedule that states no tenant opens no item and logs no error
    Given a fire of a schedule that states no tenant
    When the fire is opened and then closed as "Completed"
    Then the fire was opened with no item
    And the tracker was asked for no item
    And the history row of the fire was written
    And the recorder logged the line 11277
    And the recorder logged no line at the level Error

  Scenario: A fire that failed closes its item with the failure's code and text
    Given a fire of a schedule of the tenant "92420000-0000-0000-0000-00000000000a"
    When the fire is opened and then closed as "Failed" for the code "ETLSERVER-30002" and the text "Pipeline 'Nightly' was not found"
    Then the item of the fire was closed "Failed" with the code "ETLSERVER-30002" and the text "Pipeline 'Nightly' was not found (ETLSERVER-30002)"
    And the history row of the fire was written
    And the recorder logged no line at the level Error

  Scenario: A fire whose failure relays a downstream's refusal closes its item with the downstream's code
    Given a fire of a schedule of the tenant "92420000-0000-0000-0000-00000000000a"
    When the fire is opened and then closed as "Failed" for the code "CLIENT-30000" relaying the code "ETLSERVER-30002" and the text "POST etl/trigger/pipeline answered 404: Pipeline 'Nightly' was not found"
    Then the item of the fire was closed "Failed" with the code "ETLSERVER-30002" and the text "The requested resource was not found (CLIENT-30000)"
    And the history row of the fire was written

  @FDW-9524
  Scenario: A fire that ended in a state that is no process state is refused, and its item is closed failed with the refusal
    Given a fire of a schedule of the tenant "92420000-0000-0000-0000-00000000000a"
    When the fire is opened and then closed in a state that is not one of the process states
    Then the close was refused
    And the item of the fire was closed "Failed" with the code and text of the line that refused its outcome
    And the history row of the fire was written
    And the recorder logged the line 94305
