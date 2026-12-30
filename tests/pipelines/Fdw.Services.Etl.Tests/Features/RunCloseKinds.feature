@FDW-9496 @P0 @Etl
Feature: The kinds a run closes as, and the code a run whose pipeline was not read closes with
  Each way a run ends is an option of PipelineRunOutcomes: the state its record closes in, and whether a PipelineRun evaluation can count it. Only
  Failed and TimedOut are counted. A run whose pipeline was not read closes as PipelineNotFound when the read found no pipeline, and with the read's
  own code when the read failed, so a run a store outage stopped is not recorded as a run of a missing pipeline.

  Scenario Outline: Each close kind closes its run in its state, counted or not
    When the close kind "<kind>" is read
    Then it closes the run as "<state>", which <succeeds> succeed
    And an evaluation <counts> count it

    Examples:
      | kind                  | state     | succeeds | counts |
      | Success               | Completed | does     | cannot |
      | Failed                | Failed    | does not | can    |
      | TimedOut              | TimedOut  | does not | can    |
      | Cancelled             | Cancelled | does not | cannot |
      | EvaluationStopped     | Cancelled | does not | cannot |
      | ExecutionFailed       | Failed    | does not | cannot |
      | Exception             | Failed    | does not | cannot |
      | RunIdentityRefused    | Failed    | does not | cannot |
      | RunIdentityUnreadable | Failed    | does not | cannot |
      | PipelineNotFound      | Failed    | does not | cannot |
      | WatermarkReadFailed   | Failed    | does not | cannot |
      | WatermarkWriteFailed  | Failed    | does not | cannot |
      | RunLimitRefused       | Failed    | does not | cannot |
      | RunClaimRefused       | Failed    | does not | cannot |
      | RunRefused            | Failed    | does not | cannot |

  Scenario: Only Failed and TimedOut are close kinds an evaluation counts
    When the close kinds are read
    Then the kinds an evaluation can count are "Failed, TimedOut"

  Scenario: A run whose pipeline the read did not find closes as PipelineNotFound
    Given the read of the run's pipeline found no pipeline
    When the code the run closes with is taken
    Then the run closes with the code "PipelineNotFound"

  Scenario: A run whose pipeline read failed closes with the read's own code
    Given the read of the run's pipeline failed with a coded message
    When the code the run closes with is taken
    Then the run closes with the code of that message
    And the run does not close with the code "PipelineNotFound"
