@FDW-7481
Feature: Evaluations on a running host
  An evaluation is set on a pipeline and on a component through the API, judged when the pipeline runs, and acted on as its rule says: an alert whose
  escalation policy sends its first level, or a run that is stopped. Every scenario makes what it uses and removes it.

  @point-1
  Scenario: An evaluation is set on a pipeline and another on a component
    Given a pipeline of these components
      | name | stage | query             |
      | read | 1     | SELECT 1 AS Value |
    And an escalation policy with one level, due at once, scoped to a schedule of the pipeline
    And an evaluation "runs" on the pipeline that alerts when its consecutive failures are 0
    And an evaluation "rows" on the component "read" that alerts when it passes on fewer than 2 rows
    Then the pipeline answers the evaluation "runs"
    And the component "read" answers the evaluation "rows"

  @point-2
  Scenario: Rules that fire on a run alert and send their notification, and the run succeeds
    Given a pipeline of these components
      | name | stage | query             |
      | read | 1     | SELECT 1 AS Value |
    And an escalation policy with one level, due at once, scoped to a schedule of the pipeline
    And an evaluation "runs" on the pipeline that alerts when its consecutive failures are 0
    And an evaluation "rows" on the component "read" that alerts when it passes on fewer than 2 rows
    And the policy has had time to reach the host that runs the pipeline
    When the pipeline is run
    Then the run ends "Completed"
    And an alert is open for the component "read" under "rows"
    And an alert is open for the pipeline under "runs"
    And the alert under "rows" reaches level 1
    And the alert under "runs" reaches level 1

  @point-3
  Scenario: The first level of the policy is sent, and a rule that stops the run is what cancels it
    Given a pipeline of these components
      | name | stage | query                                       |
      | read | 1     | SELECT 1 AS Value                           |
      | wait | 2     | WAITFOR DELAY '00:00:30'; SELECT 1 AS Value |
    And an escalation policy with one level, due at once, scoped to a schedule of the pipeline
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
    And an escalation policy with one level, due at once, scoped to a schedule of the pipeline
    And an evaluation "code" on the component "read" that alerts on any result code
    When the pipeline is run
    Then the run ends "Failed"
    And an alert is open for the component "read" under "code"
    And the alert under "code" states the result code the component failed with
