@FDW-10386 @P0
Feature: A run another run starts is stored whole before it is queued

  Scenario: The run is stored under its parent, then queued
    When a run starts a pipeline and waits for it
    Then the run was stored under its parent, for this copy only, and queued as stored
    And the starter is answered the run

  Scenario: The host cannot store the run
    Given the run cannot be stored
    When a run starts a pipeline and waits for it
    Then the start is refused and nothing was queued

  Scenario Outline: A run that is not queued is taken back
    Given the queue <refusal>
    When a run starts a pipeline and waits for it
    Then the run was taken back with the code "<code>" and the start is refused

    Examples:
      | refusal     | code               |
      | is full     | QueueFull          |
      | cannot take | PipelineRunRefused |

  Scenario: A run that cannot be taken back is still awaited
    Given the queue is full
    And the run cannot be taken back
    When a run starts a pipeline and waits for it
    Then the starter is answered the run
    And its completion is still kept
