@FDW-6131 @Etl @nonparallelizable
Feature: A queued run of a pipeline
  The queued runner queues a run whose execution its caller opened just as the caller prepared it, with no second record. Each reason the queue
  refuses a run is its own code, and reads back as the queue's own refusal. A run that no other run started is opened as a root (FDW-6131).

  Background:
    Given the queued runner's host keeps its runs in the operational store "OpsDb"

  @FDW-7033 @P0 @Configuration
  Scenario: A start on a host that states no operational store is refused with its code, and nothing is opened or queued
    Given the queued runner's host states no operational store
    When the queued runner starts the pipeline, which no caller opened
    Then the queued start is refused with the code "PIPELINERUN-60805"
    And the queued runner queued nothing
    And the queued runner wrote nothing
    And the queued runner opened no execution

  @FDW-9891 @P0 @Configuration
  Scenario: A start on a host that carries out no runs is refused with its code, and nothing is opened or queued
    Given the queued runner's host carries out no runs
    When the queued runner starts the pipeline, which no caller opened
    Then the queued start is refused with the code "PIPELINERUN-60806"
    And the queued runner queued nothing
    And the queued runner wrote nothing
    And the queued runner opened no execution

  @P0 @DataIntegrity
  Scenario: An execution the caller opened is queued without a second record
    When the queued runner starts the pipeline, which its caller opened with the parameter "Region" set to "ERCOT"
    Then the queued start answers the execution the caller opened
    And the queued runner opened no execution
    And the queued runner recorded no event
    And the queued runner wrote nothing
    And the queued runner queued one request, for the opened execution of the pipeline in its tenant, with the schedule "Nightly", a timeout of 600 seconds and the parameter "Region" set to "ERCOT"

  @P0 @Etl
  Scenario Outline: An opened run the queue refuses is refused with the code of its reason, and reads back as the queue's own refusal
    Given the queue refuses with "<queue code>" because "<reason>"
    When the queued runner starts the pipeline, which its caller opened
    Then the queued start is refused, its first failure with the code "<code>"
    And the refusal reads back as the queue's own, with the code "<queue code>" and the reason "<reason>"
    And the queued runner completed no execution

    Examples:
      | queue code         | reason                           | code               |
      | QueueFull          | the queue holds 1                | PIPELINERUN-150830 |
      | ServerBusy         | too many runs wait               | PIPELINERUN-150831 |
      | RefusalNotRecorded | the refusal could not be written | PIPELINERUN-90830  |

  @P1 @Etl
  Scenario: A failure the queue did not give does not read back as a queue refusal
    When a failure "something else" that the queue did not give is read back
    Then it does not read back as a queue refusal

  @P0 @DataIntegrity
  Scenario: A run that no other run started is opened as a root, with no parent and no borrowed correlation
    When the queued runner starts the pipeline, which no caller opened
    Then the queued start succeeds
    And the queued runner opened one execution, of the pipeline in its tenant, with no due time, no parent and no correlation, from the source "Api"
    And the queued runner queued one request, for the opened execution

  @P0 @DataIntegrity
  Scenario: A run whose start states when it was due is opened with that due time
    When the queued runner starts the pipeline due at "2026-12-09T06:00:00+00:00", which no caller opened
    Then the queued start succeeds
    And the queued runner opened one execution, of the pipeline in its tenant, due at "2026-12-09T06:00:00+00:00", with no parent and no correlation, from the source "Api"

  @P0 @Etl
  Scenario Outline: A run due later than it is started is queued held until its due time
    When the queued runner starts the pipeline due at "2099-01-01T06:00:00+00:00", <opened>
    Then the queued start succeeds
    And the queued runner queued one request, held until "2099-01-01T06:00:00+00:00"

    Examples:
      | opened                    |
      | which its caller opened   |
      | which no caller opened    |

  @P0 @Etl
  Scenario Outline: A run whose due time has passed, or that states none, is queued to start as any run starts
    When the queued runner starts the pipeline due at "2026-12-09T06:00:00+00:00", <opened>
    And the queued runner starts the pipeline, <opened>
    Then the queued runner queued two requests, neither of them held

    Examples:
      | opened                    |
      | which its caller opened   |
      | which no caller opened    |

  @P0 @Security
  Scenario Outline: The queued request carries the start's person
    When the queued runner starts the pipeline for the person "66666666-0000-0000-0000-000000000006", <opened>
    Then the queued start succeeds
    And the queued runner queued one request, for the person "66666666-0000-0000-0000-000000000006"

    Examples:
      | opened                    |
      | which its caller opened   |
      | which no caller opened    |

  @P1 @Etl
  Scenario: The queued runner carries out the queued run mode
    Then the queued runner's run mode is "Queued"
