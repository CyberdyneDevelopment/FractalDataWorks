@FDW-9940
Feature: The right to change a run follows the type of run
  Cancelling, pausing and resuming a run require the permission its execution item type states.

  Scenario Outline: A caller cancels a run of a type
    Given a signed-in caller whose only run permission is "<held>"
    When they ask to cancel a running run of the type "<type>"
    Then the cancel is "<outcome>"

    Examples:
      | held              | type     | outcome   |
      | datatests:execute | Test     | made      |
      | datatests:execute | Pipeline | forbidden |
      | pipelines:execute | Test     | forbidden |
      | pipelines:execute | Pipeline | made      |

  Scenario: Every execution item type states its permission
    Then a "Test" run is changed with "datatests:execute" and every other type's with "pipelines:execute"
