@FDW-8360 @P1 @Scheduling
Feature: A schedule the host cannot read is stated, never dropped without a word
  A schedule of a kind nothing is attached under is left out of the schedule list and stated with its code. The scheduler's loop warns about it on every
  pass, and raising an event answers it as not fired, since whether it waits for the event cannot be known.

  Scenario: Every pass that read the schedules without one warns about it
    Given a scheduler pass that reads the schedules without "Nightly" with the code "SERVICES-61006"
    When the loop runs 2 passes
    Then 2 warnings state that "Nightly" does not fire, with the code "SERVICES-61006"

  Scenario: A pass that read every schedule warns about none
    Given a scheduler pass that reads every schedule
    When the loop runs 2 passes
    Then no warning states a schedule left out

  Scenario: A raised event states the schedule the host could not read as not fired
    Given the schedule list was read without "Nightly" with the code "SERVICES-61006"
    When the schedules the read left out are stated for an event
    Then "Nightly" is stated as not fired by the event with the code "SERVICES-61006"
