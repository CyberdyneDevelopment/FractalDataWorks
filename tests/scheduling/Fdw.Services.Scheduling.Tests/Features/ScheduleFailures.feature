@FDW-6144 @FDW-9493 @FDW-9494 @P0 @Scheduling
Feature: The failed fires of a schedule are judged as that schedule and fire its rule's policy
  A fire of a schedule is judged as a ScheduleFire against the evaluations attached to the schedule (ScheduleFails) and to its tenant's Server
  (ServerScheduleFails), each schedule as itself: a tenant-wide rule fires its PauseSchedule policy on exactly the schedule whose fires failed, one
  schedule's success never ends another's count, and a schedule that is not the tenant's problem is left running. The rule fires its policy by the
  policy's Id.

  Scenario: A tenant-wide rule pauses exactly the schedule whose fires failed
    Given the tenant states the evaluation "ScheduleFailureLimit" that pauses a schedule at 2 failed fires in a row
    When these fires are reported:
      | schedule | failures |
      | Nightly  | 1        |
      | Hourly   | 1        |
      | Hourly   | 0        |
      | Nightly  | 2        |
    Then every report is taken
    And the schedules paused are "Nightly"
    And a pause of "Nightly" says why: "ScheduleFailureLimit" and "consecutiveFailures = 2"

  Scenario: Another schedule reaching the number afterwards is paused too, and the first is not paused again
    Given the tenant states the evaluation "ScheduleFailureLimit" that pauses a schedule at 2 failed fires in a row
    When these fires are reported:
      | schedule | failures |
      | Nightly  | 1        |
      | Nightly  | 2        |
      | Hourly   | 1        |
      | Nightly  | 3        |
      | Hourly   | 2        |
    Then the schedules paused are "Nightly, Hourly"

  Scenario: A schedule paused and enabled again is paused again when its count reaches the number again
    Given the tenant states the evaluation "ScheduleFailureLimit" that pauses a schedule at 2 failed fires in a row
    When these fires are reported:
      | schedule | failures |
      | Nightly  | 1        |
      | Nightly  | 2        |
      | Nightly  | 1        |
      | Nightly  | 2        |
    Then the schedules paused are "Nightly, Nightly"

  Scenario: An evaluation attached to one schedule pauses that schedule after three failed fires and leaves the others running
    Given the schedule "Nightly" states the evaluation "NightlyFails" that pauses it at 3 failed fires in a row
    When these fires are reported:
      | schedule | failures |
      | Nightly  | 1        |
      | Hourly   | 1        |
      | Nightly  | 2        |
      | Hourly   | 2        |
      | Hourly   | 3        |
      | Nightly  | 3        |
    Then every report is taken
    And the schedules paused are "Nightly"
    And a pause of "Nightly" says why: "NightlyFails" and "consecutiveFailures = 3"

  Scenario: An evaluation of the schedule and one of the tenant are both judged on the same fires
    Given the schedule "Nightly" states the evaluation "NightlyFails" that pauses it at 3 failed fires in a row
    And the tenant states the evaluation "ScheduleFailureLimit" that pauses a schedule at 2 failed fires in a row
    When these fires are reported:
      | schedule | failures |
      | Nightly  | 1        |
      | Nightly  | 2        |
      | Nightly  | 3        |
    Then the schedules paused are "Nightly, Nightly"
    And a pause of "Nightly" says why: "ScheduleFailureLimit" and "consecutiveFailures = 2"
    And a pause of "Nightly" says why: "NightlyFails" and "consecutiveFailures = 3"

  Scenario: An evaluation of another type attached to the tenant is not judged as failed fires
    Given the tenant's only evaluation is "Waits", which judges waiting runs
    When these fires are reported:
      | schedule | failures |
      | Nightly  | 5        |
    Then every report is taken
    And no schedule is paused

  Scenario: A schedule with no tenant cannot be judged and says so
    Given the tenant states the evaluation "ScheduleFailureLimit" that pauses a schedule at 2 failed fires in a row
    When a fire of "Nightly" with 5 failures and no tenant is reported
    Then the report is refused with the code "SCHEDULEFAILS-20103"
    And no schedule is paused

  Scenario: Evaluations that cannot be read fail the report and nothing is paused
    Given the tenant states the evaluation "ScheduleFailureLimit" that pauses a schedule at 2 failed fires in a row
    And the evaluations cannot be read
    When these fires are reported:
      | schedule | failures |
      | Nightly  | 5        |
    Then the report is refused with the code "SCHEDULEFAILS-70108"
    And no schedule is paused
