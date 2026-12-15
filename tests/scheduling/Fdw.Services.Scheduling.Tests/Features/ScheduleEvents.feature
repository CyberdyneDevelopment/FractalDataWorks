@FDW-8220 @P1 @Scheduling
Feature: Raising a schedule event
  An Event schedule fires when its event is raised (Mike, 2026-11-29: "it should fire all of them"). Raising an event fires every enabled Event
  schedule whose event name is exactly that name, and answers which fired and which could not, each with its reason. An event nothing waits for
  fires nothing and is not an error.

  Scenario: An event fires only the enabled Event schedules waiting for it
    Given these schedules:
      | name           | kind  | enabled | event         |
      | Load orders    | Event | yes     | files-arrived |
      | Load customers | Event | yes     | files-arrived |
      | Paused load    | Event | no      | files-arrived |
      | Month end      | Event | yes     | month-closed  |
      | Nightly        | Cron  | yes     | files-arrived |
    When the event "files-arrived" is raised
    Then the schedules fired are "Load customers, Load orders"
    And no schedule is reported as not fired

  Scenario: An event name is matched exactly, letter case counted
    Given these schedules:
      | name        | kind  | enabled | event         |
      | Load orders | Event | yes     | files-arrived |
    When the event "Files-Arrived" is raised
    Then no schedule is fired

  Scenario: An event no schedule waits for fires nothing
    Given these schedules:
      | name    | kind | enabled | event    |
      | Nightly | Cron | yes     | no value |
    When the event "files-arrived" is raised
    Then no schedule is fired
    And the answer is for the event "files-arrived"

  Scenario: A schedule the engine cannot fire is reported with its reason and does not stop the others
    Given these schedules:
      | name           | kind  | enabled | event         |
      | Load customers | Event | yes     | files-arrived |
      | Load orders    | Event | yes     | files-arrived |
    And the engine refuses "Load customers" with the code "REFQUARTZ-30001"
    When the event "files-arrived" is raised
    Then the schedules fired are "Load orders"
    And "Load customers" is reported as not fired with the code "REFQUARTZ-30001"
