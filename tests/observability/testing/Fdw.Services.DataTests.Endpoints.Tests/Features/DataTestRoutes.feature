@FDW-9927
Feature: The data test routes answer over REST
  A caller saves a data test suite, submits a run of it and reads the run. Each route requires a permission of its own, and a refusal
  answers with the status of its message's category.

  Scenario Outline: Each route requires its own permission
    Then the <route> route requires "<permission>"

    Examples:
      | route      | permission        |
      | save suite | datatests:write   |
      | submit run | datatests:execute |
      | read run   | datatests:read    |
      | cancel run | datatests:execute |

  Scenario: Saving answers with the undefined steps
    Given saving a suite finds one step no keyword reads
    When the suite is saved over the route
    Then the status is 200
    And the answer holds that step's scenario, line and reason

  Scenario: A submitted run is accepted with its id
    When a run is submitted over the route
    Then the status is 202
    And the answer holds the run's id

  Scenario: A full host refuses a submit
    Given the host already runs as many data test runs as it allows
    When a run is submitted over the route
    Then the status is 429

  Scenario: A run that is not found
    Given no run of that id is recorded
    When the run is read over the route
    Then the status is 404

  Scenario: A run is read with its steps
    Given a recorded run whose second step failed
    When the run is read over the route
    Then the status is 200
    And the answer's steps read "Passed, Failed, Skipped"
    And the answer holds the times of the scenario and of each step that ran
