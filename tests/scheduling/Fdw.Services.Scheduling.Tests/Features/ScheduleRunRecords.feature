@FDW-4598 @FDW-6144 @FDW-9494 @P0 @Scheduling
Feature: A fire's run fields are written on the schedule's own row, and the fire is reported to the evaluations that judge it
  A fire's last run, next run, status and count of failed fires in a row are written to the schedule's implementation container (the one that holds
  the columns) by the schedule's durable Id, and the container's cached reads are invalidated. A row that does not take the update is a coded
  failure. A fire that failed adds one to the count the schedule holds; any other fire starts it again. Once the row is written the fire is reported,
  with when it was due, when it ran and whether it started a run, so a count that was never written is never judged.

  Scenario: A fire is recorded on the container that owns the columns and its cached reads are invalidated
    Given the schedule row takes the update
    When a fire that started a run is recorded for a schedule with 0 failed fires so far
    Then the recording succeeds
    And the update was sent to "ConfigurationDb" "sched" "ScheduleConfiguration"
    And the cached reads of "ConfigurationDb" "sched" "ScheduleConfiguration" were invalidated

  Scenario Outline: A schedule whose current row does not take the update once is a coded failure
    Given the schedule row answers the update with <rows> rows
    When a fire that failed is recorded for a schedule with 0 failed fires so far
    Then the recording is refused with the code "<code>"

    # 2.0: no current row and more than one are two codes (ScheduleRunRecordLog 34310 and 94310).
    Examples:
      | rows | code               |
      | 0    | SCHEDULERUNS-34310 |
      | 2    | SCHEDULERUNS-94310 |

  Scenario: A failed write is passed on and the cache is left alone
    Given the schedule store refuses the update
    When a fire that failed is recorded for a schedule with 0 failed fires so far
    Then the recording fails
    And no cached read was invalidated

  Scenario: A fire that failed adds one to the count, and the count is written and reported with the fire
    Given the schedule row takes the update
    When a fire that failed is recorded for a schedule with 2 failed fires so far
    Then the recording succeeds
    And the count written is 3
    And the fire reported is the schedule's with 3 failed fires in a row, not started, due and run when it was

  Scenario: A fire that did not fail starts the count again and reports the zero
    Given the schedule row takes the update
    When a fire that started a run is recorded for a schedule with 2 failed fires so far
    Then the recording succeeds
    And the count written is 0
    And the fire reported is the schedule's with 0 failed fires in a row, started, due and run when it was

  Scenario: A row that did not take the update reports nothing, so a count that was not written is never judged
    Given the schedule row answers the update with 0 rows
    When a fire that failed is recorded for a schedule with 0 failed fires so far
    Then the recording fails
    And no fire was reported

  Scenario: A report that cannot be made fails the recording after the outcome is written
    Given the schedule row takes the update
    And the evaluations of the fire cannot be read
    When a fire that failed is recorded for a schedule with 0 failed fires so far
    Then the recording fails
    And the update was sent to "ConfigurationDb" "sched" "ScheduleConfiguration"
    And the cached reads of "ConfigurationDb" "sched" "ScheduleConfiguration" were invalidated
