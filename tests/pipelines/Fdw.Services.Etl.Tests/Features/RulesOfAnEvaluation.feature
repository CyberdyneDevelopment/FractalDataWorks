@FDW-3936 @FDW-9493 @FDW-9589 @P0 @Etl
Feature: The runner judges the rules of a pipeline's evaluations and fires each matching rule's policy
  The rules of an evaluation are judged in order over what its type measured, and every rule that matches fires its policy, which the rule refers to by Id.
  A rule that reads a value the evaluation did not measure is not judged, a pipeline with no evaluation switched on is not judged, a policy that cannot
  act or cannot be read says so, and a policy that holds at admission acts where a run is admitted, not where its rule fires. The runner, the PipelineRun
  type and its factory are the real ones (FDW-9589: they replace the 1.8.0 evaluator these scenarios were written for).

  Background:
    Given the judged pipeline "monthly-sales"
    And the tenant's policies:
      | name    | type            |
      | Ops     | Alert           |
      | Disable | DisablePipeline |
      | Hold    | HoldNewRuns     |

  Scenario: Every rule that matches fires its policy, in the order the rules are stated
    Given the pipeline's evaluation "FailureRule" with these rules:
      | field               | comparison         | value | type  | policy  |
      | consecutiveFailures | GreaterThanOrEqual | 3     | Int64 | Ops     |
      | consecutiveFailures | GreaterThanOrEqual | 5     | Int64 | Disable |
    When the pipeline is judged after 5 failed runs in a row
    Then 1 of the pipeline's evaluations is judged
    And the rules fired for the pipeline are:
      | rule | policy  | type            | answer |
      | 1    | Ops     | Alert           | taken  |
      | 2    | Disable | DisablePipeline | taken  |
    And the policy "Ops" acted for the rule 1 of "FailureRule" on the Pipeline "monthly-sales"
    And the policy "Disable" acted for the rule 2 of "FailureRule" on the Pipeline "monthly-sales"

  Scenario: A rule that does not match fires nothing
    Given the pipeline's evaluation "FailureRule" with these rules:
      | field               | comparison         | value | type  | policy  |
      | consecutiveFailures | GreaterThanOrEqual | 3     | Int64 | Ops     |
      | consecutiveFailures | GreaterThanOrEqual | 5     | Int64 | Disable |
    When the pipeline is judged after 2 failed runs in a row
    Then 1 of the pipeline's evaluations is judged
    And no rule fired for the pipeline
    And no policy acted for the pipeline

  Scenario: A pipeline with only a switched-off evaluation is not judged
    Given the pipeline's switched-off evaluation "FailureRule" with these rules:
      | field               | comparison         | value | type  | policy  |
      | consecutiveFailures | GreaterThanOrEqual | 1     | Int64 | Disable |
    When the pipeline is judged after 9 failed runs in a row
    Then 0 of the pipeline's evaluations are judged
    And no rule fired for the pipeline
    And no policy acted for the pipeline

  Scenario: A rule that reads a value the evaluation did not measure is not measured, and never read as empty
    Given the pipeline's evaluation "FailureRule" with these rules:
      | field               | comparison | value      | type   | policy |
      | lastFailureCategory | Equal      | Validation | String | Ops    |
    When the pipeline is judged after 1 failed run in a row that recorded no category
    Then no rule fired for the pipeline
    And the rule 1 of "FailureRule" is not measured, missing "lastFailureCategory"

  Scenario: A policy that cannot act is in the report, and the rules after it still fire
    Given the policy "Ops" cannot act
    And the pipeline's evaluation "FailureRule" with these rules:
      | field               | comparison         | value | type  | policy  |
      | consecutiveFailures | GreaterThanOrEqual | 1     | Int64 | Ops     |
      | consecutiveFailures | GreaterThanOrEqual | 1     | Int64 | Disable |
    When the pipeline is judged after 1 failed run in a row
    Then the rules fired for the pipeline are:
      | rule | policy  | type            | answer  |
      | 1    | Ops     | Alert           | refused |
      | 2    | Disable | DisablePipeline | taken   |

  Scenario: A rule whose policy cannot be read fails loudly, in the report
    Given the pipeline's evaluation "FailureRule" with these rules:
      | field               | comparison         | value | type  | policy |
      | consecutiveFailures | GreaterThanOrEqual | 1     | Int64 | Gone   |
    When the pipeline is judged after 1 failed run in a row
    Then the rule 1 of "FailureRule" fired and its policy could not be read

  Scenario: An evaluation that fires on entry fires when its criteria start to hold, and not again until they stopped
    Given the pipeline's evaluation "FailureRule", which fires on entry, with these rules:
      | field               | comparison         | value | type  | policy  |
      | consecutiveFailures | GreaterThanOrEqual | 3     | Int64 | Disable |
    When the pipeline is judged after these failed runs in a row, in turn: "3, 4, 0, 3"
    Then the rules fired for the pipeline in turn are "1, 0, 0, 1"

  Scenario: A supplied set is judged in place of the attached ones
    Given the pipeline's evaluation "FailureRule" with these rules:
      | field               | comparison         | value | type  | policy |
      | consecutiveFailures | GreaterThanOrEqual | 1     | Int64 | Ops    |
    And the evaluation "Supplied", not attached to the pipeline, with these rules:
      | field               | comparison         | value | type  | policy  |
      | consecutiveFailures | GreaterThanOrEqual | 1     | Int64 | Disable |
    When the pipeline is judged by "Supplied" alone after 1 failed run in a row
    Then the rules fired for the pipeline are:
      | rule | policy  | type            | answer |
      | 1    | Disable | DisablePipeline | taken  |
    And the policy "Ops" acted 0 times for the pipeline

  Scenario: A rule whose policy holds at admission is reported as fired, and its policy does not act where the rule fires
    Given the pipeline's evaluation "QueueFull" with these rules:
      | field               | comparison         | value | type  | policy |
      | consecutiveFailures | GreaterThanOrEqual | 1     | Int64 | Hold   |
    When the pipeline is judged after 1 failed run in a row
    Then the rules fired for the pipeline are:
      | rule | policy | type        | answer |
      | 1    | Hold   | HoldNewRuns | taken  |
    And no policy acted for the pipeline

  Scenario: The rules that hold at admission are found without firing anything
    Given the pipeline's evaluation "FailureRule" with these rules:
      | field               | comparison         | value | type  | policy |
      | consecutiveFailures | GreaterThanOrEqual | 1     | Int64 | Ops    |
      | consecutiveFailures | GreaterThanOrEqual | 2     | Int64 | Hold   |
    When the rules of the pipeline that hold at admission are asked for after 2 failed runs in a row
    Then the rules of "FailureRule" that hold are "2"
    When the rules of the pipeline that hold at admission are asked for after 1 failed run in a row
    Then no rule of the pipeline holds
    And no policy acted for the pipeline
