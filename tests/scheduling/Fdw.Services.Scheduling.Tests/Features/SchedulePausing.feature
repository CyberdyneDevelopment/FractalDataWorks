@FDW-6144 @FDW-9493 @Scheduling
Feature: A PauseSchedule policy pauses the schedule its rule fired on
  The schedule the firing is about, and no other, is disabled with when and why; a firing on anything but a schedule writes nothing. Enabling a
  paused schedule starts it afresh.

  @P0
  Scenario: The schedule the firing is about is disabled with when and why
    Given the schedule's current row takes the write 1 time
    When a rule pauses the "Schedule" the firing is about
    Then the pause succeeds
    And the schedule's row is disabled, paused now, with the firing's reason
    And the cached reads of the schedules are cleared

  @P0
  Scenario: A firing on anything but a schedule is refused and writes nothing
    Given the schedule's current row takes the write 1 time
    When a rule pauses the "Server" the firing is about
    Then the pause is refused with the code "SCHEDULEFAILS-20104"
    And nothing is written

  @P0
  Scenario Outline: A schedule whose current row does not take the write once is not paused
    Given the schedule's current row takes the write <rows> time
    When a rule pauses the "Schedule" the firing is about
    Then the pause is refused with the code "SCHEDULEFAILS-30105"

    Examples:
      | rows |
      | 0    |
      | 2    |

  @P1 @FDW-10711
  Scenario: A pause whose write the store refuses carries the store's reason
    Given the store refuses the write because "the row is locked"
    When a rule pauses the "Schedule" the firing is about
    Then the pause is refused because "the row is locked", then with the code "SCHEDULEFAILS-70110"

  @P0
  Scenario: Enabling a paused schedule starts it afresh, and enabling a running one changes nothing
    Given a schedule paused after 3 failed fires
    When the schedule is enabled
    Then it is enabled, with no failed fires, no pause time and no pause reason
    When it has failed 2 fires in a row and is enabled again
    Then it is enabled, with 2 failed fires
    When the schedule is disabled
    Then it is disabled, with 2 failed fires
