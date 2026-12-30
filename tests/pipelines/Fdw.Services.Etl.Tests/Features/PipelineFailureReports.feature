@FDW-3864 @FDW-9493 @FDW-9496 @Etl
Feature: What the ETL host reports to the evaluations after a run of a pipeline
  The run, as its record holds it, is judged by the PipelineRun evaluations attached to the pipeline. Each measures the failures in a row it counts, from
  the pipeline's last change, with the newest category, the newest failure's connection and the counted failures. Nothing is reported for a pipeline that
  is disabled, or for a run with no tenant. An evaluation that states no outcome, or an outcome a run is not counted by, is refused when it is built. A
  rule's policy acts when the rule fires, so a policy that failed fails the report.

  @P0
  Scenario: The count, the newest category and the counted failures are reported for the pipeline and the run
    Given the reported pipeline "Orders" is enabled
    And the evaluation "Runs" that counts "Failed" runs is attached to it
    And its runs since its last change, newest first:
      | outcome   | category   | connection |
      | Failed    | Missing    |            |
      | Failed    | Validation |            |
      | Succeeded |            |            |
      | Failed    | Validation |            |
    When its run is reported for the tenant
    Then the report succeeds
    And the pipeline and the run were judged once, now
    And the judging was told 2 failures in a row, the newest category "Missing" and 2 counted failures
    And the policy acted for "Runs"

  @P0
  Scenario: The run judged is its own record, and a figure its records do not hold is absent
    Given the reported pipeline "Orders" is enabled
    And the evaluation "Runs" that counts "Failed" runs is attached to it
    And its runs since its last change, newest first:
      | outcome | category   | connection |
      | Failed  | Validation |            |
    When its run is reported for the tenant
    Then the run judged ended "Failed", and states no rows transformed and no schedule

  @P0
  Scenario: A failure that carries no category reports no category, not a stand-in word
    Given the reported pipeline "Orders" is enabled
    And the evaluation "Runs" that counts "Failed" runs is attached to it
    And its runs since its last change, newest first:
      | outcome | category | connection |
      | Failed  |          |            |
    When its run is reported for the tenant
    Then the judging was told 1 failures in a row and no category

  @P0
  Scenario: The connection of the newest counted failure is reported as text
    Given the reported pipeline "Orders" is enabled
    And the evaluation "Runs" that counts "Failed" runs is attached to it
    And its runs since its last change, newest first:
      | outcome | category   | connection                           |
      | Failed  | Validation | cccccccc-0000-0000-0000-000000000001 |
      | Failed  | Validation | dddddddd-0000-0000-0000-000000000001 |
    When its run is reported for the tenant
    Then the judging was told the connection "cccccccc-0000-0000-0000-000000000001"

  @P0
  Scenario: A newest failure that recorded no connection reports none, and never an older one's
    Given the reported pipeline "Orders" is enabled
    And the evaluation "Runs" that counts "Failed" runs is attached to it
    And its runs since its last change, newest first:
      | outcome | category   | connection                           |
      | Failed  | Validation |                                      |
      | Failed  | Validation | dddddddd-0000-0000-0000-000000000001 |
    When its run is reported for the tenant
    Then the judging was told no connection

  @P0
  Scenario: A pipeline that is already disabled is not reported
    Given the reported pipeline "Orders" is disabled
    And the evaluation "Runs" that counts "Failed" runs is attached to it
    And its runs since its last change, newest first:
      | outcome | category   | connection |
      | Failed  | Validation |            |
    When its run is reported for the tenant
    Then the report succeeds
    And the report judged nothing

  @P0
  Scenario: A run with no tenant is not reported, and nothing is assumed
    Given the reported pipeline "Orders" is enabled
    And the evaluation "Runs" that counts "Failed" runs is attached to it
    And its runs since its last change, newest first:
      | outcome | category   | connection |
      | Failed  | Validation |            |
    When its run is reported with no tenant
    Then the report fails
    And the report judged nothing

  @P0
  Scenario: A rule whose policy failed fails the report
    Given the reported pipeline "Orders" is enabled
    And the evaluation "Runs" that counts "Failed" runs is attached to it
    And its runs since its last change, newest first:
      | outcome | category   | connection |
      | Failed  | Validation |            |
    And the policy the rules fire fails when it acts
    When its run is reported for the tenant
    Then the report fails
    And the policy acted for "Runs"

  @P0
  Scenario: Evaluations that could not be judged fail the report
    Given the reported pipeline "Orders" is enabled
    And the evaluation "Runs" that counts "Failed" runs is attached to it
    And its runs since its last change, newest first:
      | outcome | category   | connection |
      | Failed  | Validation |            |
    And the evaluations attached to it cannot be read
    When its run is reported for the tenant
    Then the report fails, stating "could not be read"
    And the report judged nothing

  @P0
  Scenario: An evaluation that counts timeouts counts a run that timed out, and one that does not passes it over
    Given the reported pipeline "Orders" is enabled
    And the evaluation "Counts" that counts "Failed, TimedOut" runs is attached to it
    And the evaluation "Skips" that counts "Failed" runs is attached to it
    And its runs since its last change, newest first:
      | outcome  | category   | connection |
      | TimedOut |            |            |
      | Failed   | Validation |            |
    When its run is reported for the tenant
    Then the report succeeds
    And the judgings were told 2 then 1 failures in a row

  @P0
  Scenario: An outcome that is neither Failed nor TimedOut refuses the evaluation, and nothing is judged
    Given the reported pipeline "Orders" is enabled
    And the evaluation "Runs" that counts "Cancelled" runs is attached to it
    And its runs since its last change, newest first:
      | outcome | category   | connection |
      | Failed  | Validation |            |
    When its run is reported for the tenant
    Then the report fails, stating "states the outcome 'Cancelled'"
    And the report judged nothing

  @P0
  Scenario: An evaluation that states no outcome it counts is refused, and nothing is judged
    Given the reported pipeline "Orders" is enabled
    And the evaluation "Runs" that states no outcome it counts is attached to it
    And its runs since its last change, newest first:
      | outcome | category   | connection |
      | Failed  | Validation |            |
    When its run is reported for the tenant
    Then the report fails, stating "states no outcome it counts"
    And the report judged nothing

  @P0
  Scenario: A pipeline with no evaluation attached is not judged
    Given the reported pipeline "Orders" is enabled
    And its runs since its last change, newest first:
      | outcome | category   | connection |
      | Failed  | Validation |            |
    When its run is reported for the tenant
    Then the report succeeds
    And the report judged nothing
