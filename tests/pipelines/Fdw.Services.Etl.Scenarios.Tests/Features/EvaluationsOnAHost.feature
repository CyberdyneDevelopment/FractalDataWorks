@FDW-7481 @FDW-9493 @FDW-9548 @FDW-9501 @FDW-9502
Feature: Evaluations on a running host
  An evaluation is set on a pipeline and on a component through the API, judged when the pipeline runs, and acted on by the policy its rule refers to:
  an Alert policy that sends its first level, or a StopRun policy that stops the run. Every scenario makes what it uses and removes it.

  @point-1
  Scenario: An evaluation is set on a pipeline and another on a component
    Given a pipeline of these components
      | name | stage | query             |
      | read | 1     | SELECT 1 AS Value |
    And an Alert policy with one level, due at once
    And an evaluation "runs" on the pipeline that alerts when its consecutive failures are 0
    And an evaluation "rows" on the component "read" that alerts when it passes on fewer than 2 rows
    Then the pipeline answers the evaluation "runs"
    And the component "read" answers the evaluation "rows"

  @point-2
  Scenario: Rules that fire on a run alert and send their notification, and the run succeeds
    Given a pipeline of these components
      | name | stage | query             |
      | read | 1     | SELECT 1 AS Value |
    And an Alert policy with one level, due at once
    And an evaluation "runs" on the pipeline that alerts when its consecutive failures are 0
    And an evaluation "rows" on the component "read" that alerts when it passes on fewer than 2 rows
    And the policy has had time to reach the host that runs the pipeline
    When the pipeline is run
    Then the run ends "Completed"
    And an alert is open for the component "read" under "rows"
    And an alert is open for the pipeline under "runs"
    And the alert under "rows" reaches level 1
    And the alert under "runs" reaches level 1
    And the pipeline answers the evaluation "runs" with the last judgment "Fired"
    And a person of another tenant reads no last judgment of the pipeline

  @point-3
  Scenario: The first level of the policy is sent, and a rule that stops the run is what cancels it
    Given a pipeline of these components
      | name | stage | query                                       |
      | read | 1     | SELECT 1 AS Value                           |
      | wait | 2     | WAITFOR DELAY '00:00:30'; SELECT 1 AS Value |
    And an Alert policy with one level, due at once
    And an evaluation "rows" on the component "read" that alerts when it passes on fewer than 2 rows
    And an evaluation "stop" on the component "read" that stops the run when it passes on fewer than 2 rows
    And the policy has had time to reach the host that runs the pipeline
    When the pipeline is run
    Then the run ends "Cancelled"
    And the run's message states the evaluation "stop"
    And an alert is open for the component "read" under "rows"
    And the alert under "rows" reaches level 1

  @point-4
  Scenario: A pipeline and a component with no evaluation run as before
    Given a pipeline of these components
      | name | stage | query             |
      | read | 1     | SELECT 1 AS Value |
    When the pipeline is run
    Then the run ends "Completed"
    And no alert is raised for the pipeline or for its component "read"

  @point-5
  Scenario: A component judges the result code of the connection it called
    Given a pipeline of these components
      | name | stage | query                                       |
      | read | 1     | SELECT CAST('not a number' AS INT) AS Value |
    And an Alert policy with one level, due at once
    And an evaluation "code" on the component "read" that alerts on any result code
    When the pipeline is run
    Then the run ends "Failed"
    And an alert is open for the component "read" under "code"
    And the alert under "code" states the result code the component failed with

  @point-6
  Scenario: An HCL-LCL with a stated high limit fires on the rows a component passes
    Given a pipeline of these components
      | name | stage | query             |
      | read | 1     | SELECT 1 AS Value |
    And an Alert policy with one level, due at once
    And an HCL-LCL evaluation "bounds" on the component "read" that alerts when its rows out are above 0
    And the policy has had time to reach the host that runs the pipeline
    When the pipeline is run
    Then the run ends "Completed"
    And the component "read" answers the evaluation "bounds" with the last judgment "Fired"

  @point-8
  Scenario: An ExecutionMonitor with a Stated run limit fires on a run that is still running on the host
    Given a pipeline of these components
      | name | stage | query                                       |
      | read | 1     | WAITFOR DELAY '00:02:30'; SELECT 1 AS Value |
    And an Alert policy with one level, due at once
    And an ExecutionMonitor evaluation "in time" on the pipeline that alerts when a run overruns 5 seconds
    And the policy has had time to reach the host that runs the pipeline
    When the pipeline is started
    Then an alert is open for the pipeline under "in time"
    And the started run ends "Completed"

  @point-7
  Scenario: A Computed HCL-LCL keeps its samples on the host and judges once enough are kept
    Given a pipeline of these components
      | name | stage | query             |
      | read | 1     | SELECT 1 AS Value |
    And an Alert policy with one level, due at once
    And a Computed HCL-LCL evaluation "learned" on the component "read" that needs 2 samples of its rows out
    And the policy has had time to reach the host that runs the pipeline
    When the pipeline is run
    Then the run ends "Completed"
    And the component "read" answers the evaluation "learned" with the last judgment "NotJudged"
    When the pipeline is run 2 more times
    Then the component "read" answers the evaluation "learned" with the last judgment "NotFired"
