@FDW-8584 @P1 @Scheduling
Feature: A schedule read states what an Event or Once schedule waits for
  An Event schedule waits for a named event and a Once schedule fires at a time, and the create routes require each of them, but no read said so: a person
  or a client could not tell what an Event schedule waited for, and the console could not prefill Raise event. Every read of a schedule, the single read and
  each row of the list, states the event name and the one-time date the schedule stores, and states neither for a kind that has none.

  Scenario: An Event schedule states the event it waits for, alone and in the list
    Given a stored "Event" schedule "On file arrival" that waits for the event "FileArrived"
    When the schedule is read alone and as a row of the list
    Then both reads state the event "FileArrived"
    And both reads state no one-time date

  Scenario: A Once schedule states when it fires, alone and in the list
    Given a stored "Once" schedule "Year end" that fires once at "2026-12-31T23:00:00+00:00"
    When the schedule is read alone and as a row of the list
    Then both reads state the one-time date "2026-12-31T23:00:00+00:00"
    And both reads state no event

  Scenario: A Cron schedule states neither
    Given a stored "Cron" schedule "Nightly" with the cron expression "0 0 2 * * ?"
    When the schedule is read alone and as a row of the list
    Then both reads state no event
    And both reads state no one-time date
