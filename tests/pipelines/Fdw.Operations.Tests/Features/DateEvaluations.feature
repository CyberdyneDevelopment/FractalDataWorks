@FDW-9500 @FDW-9621 @FDW-9624 @P1 @Etl
Feature: Date and DateWindow evaluations judge when something happened, on the wall clock of a stated zone
  Both types judge every subject by its moment, so either attaches at every kind. Each configuration is read from JSON by the type, as the create
  and update routes read it, checked by the type's Check, and built into an evaluator by its factory. 2026-12-08 is a Tuesday; in December
  Europe/London is UTC and America/Chicago is six hours behind.

  Scenario: Both types are options of EvaluationTypes, judge every subject and attach at every kind
    Then the evaluation type "Date" judges every subject and attaches at every kind
    And the evaluation type "DateWindow" judges every subject and attaches at every kind
    And the member "Granularity" of "Date" takes "Instant, Minute, Hour, Day"
    And the member "WindowKind" of "DateWindow" takes "Fixed, Recurring"
    And the member "Days" of "DateWindow" takes "Monday, Tuesday, Wednesday, Thursday, Friday, Saturday, Sunday"

  Scenario Outline: A Date evaluation compares a pipeline run's moment with its own at its granularity, in its zone
    Given a Date evaluation of the moment "2026-12-08T09:00:00Z" in "<zone>" at the granularity "<granularity>"
    When a pipeline run of "<at>" is measured
    Then the measured "relation" is "<relation>"

    Examples:
      | zone            | granularity | at                   | relation |
      | Europe/London   | Instant     | 2026-12-08T10:30:00Z | After    |
      | Europe/London   | Instant     | 2026-12-08T09:00:00Z | On       |
      | Europe/London   | Instant     | 2026-12-08T08:59:59Z | Before   |
      | Europe/London   | Minute      | 2026-12-08T09:00:30Z | On       |
      | Europe/London   | Minute      | 2026-12-08T09:01:00Z | After    |
      | Europe/London   | Hour        | 2026-12-08T09:59:00Z | On       |
      | Europe/London   | Hour        | 2026-12-08T08:59:00Z | Before   |
      | Europe/London   | Day         | 2026-12-08T23:30:00Z | On       |
      | Europe/London   | Day         | 2026-12-09T03:00:00Z | After    |
      | America/Chicago | Day         | 2026-12-09T03:00:00Z | On       |
      | America/Chicago | Day         | 2026-12-08T05:59:00Z | Before   |

  Scenario: A Date evaluation measures the run's moment and how far it is from its own
    Given a Date evaluation of the moment "2026-12-08T09:00:00Z" in "Europe/London" at the granularity "Day"
    When a pipeline run of "2026-12-08T10:30:00Z" is measured
    Then the measured "at" is the moment "2026-12-08T10:30:00Z"
    And the measured "offset" is "01:30:00"

  Scenario Outline: A Recurring window that crosses midnight holds the moment on the wall clock of its zone
    Given a Recurring DateWindow evaluation on "Tuesday" from "22:00:00" to "02:00:00" in "<zone>"
    When a pipeline run of "<at>" is measured
    Then the measured "inside" is <inside>
    And the measured "windowStart" is the moment "<start>"
    And the measured "windowEnd" is the moment "<end>"
    And the measured "untilEdge" is "<until>"

    Examples:
      | zone            | at                   | inside | start                | end                  | until      |
      | Europe/London   | 2026-12-09T01:00:00Z | true   | 2026-12-08T22:00:00Z | 2026-12-09T02:00:00Z | 01:00:00   |
      | America/Chicago | 2026-12-09T01:00:00Z | false  | 2026-12-09T04:00:00Z | 2026-12-09T08:00:00Z | 03:00:00   |
      | Europe/London   | 2026-12-08T21:00:00Z | false  | 2026-12-08T22:00:00Z | 2026-12-09T02:00:00Z | 01:00:00   |
      | Europe/London   | 2026-12-09T03:00:00Z | false  | 2026-12-15T22:00:00Z | 2026-12-16T02:00:00Z | 6.19:00:00 |

  Scenario Outline: A Fixed window holds a moment from its start up to, not including, its end, and measures the time to its edge
    Given a Fixed DateWindow evaluation from "2026-12-08T09:00:00Z" to "2026-12-08T17:00:00Z" in "Europe/London"
    When a pipeline run of "<at>" is measured
    Then the measured "inside" is <inside>
    And the measured "untilEdge" is "<until>"

    Examples:
      | at                   | inside | until     |
      | 2026-12-08T09:00:00Z | true   | 08:00:00  |
      | 2026-12-08T12:00:00Z | true   | 05:00:00  |
      | 2026-12-08T17:00:00Z | false  | 00:00:00  |
      | 2026-12-08T18:00:00Z | false  | -01:00:00 |
      | 2026-12-08T08:59:59Z | false  | 00:00:01  |

  Scenario: The days of a Recurring window are written back as a request states them
    Given a Recurring DateWindow evaluation on "Monday, Friday" from "08:00:00" to "18:00:00" in "Europe/London"
    Then the configuration written back states the days "Monday, Friday"

  Scenario Outline: A configuration the type cannot judge by is refused with its code
    Given the <type> configuration <json>
    When it is read and checked
    Then it is refused with "<code>"

    Examples:
      | type       | json                                                                                                                                          | code                           |
      | Date       | {"moment":"2026-12-08T09:00:00Z","timeZone":"Mars/Olympus","granularity":"Day"}                                                               | TimeZoneUnknown                |
      | Date       | {"moment":"2026-12-08T09:00:00Z","timeZone":"Europe/London","granularity":"Week"}                                                             | EvaluationConfigurationInvalid |
      | Date       | {"timeZone":"Europe/London","granularity":"Day"}                                                                                              | EvaluationConfigurationInvalid |
      | DateWindow | {"windowKind":"Recurring","days":["Tuesday"],"fromTime":"22:00:00","toTime":"22:00:00","timeZone":"Europe/London"}                            | DateWindowInvalid              |
      | DateWindow | {"windowKind":"Recurring","days":["Tuesday","Tuesday"],"fromTime":"22:00:00","toTime":"02:00:00","timeZone":"Europe/London"}                  | DateWindowInvalid              |
      | DateWindow | {"windowKind":"Recurring","days":[],"fromTime":"22:00:00","toTime":"02:00:00","timeZone":"Europe/London"}                                     | DateWindowInvalid              |
      | DateWindow | {"windowKind":"Recurring","days":["Funday"],"fromTime":"22:00:00","toTime":"02:00:00","timeZone":"Europe/London"}                             | EvaluationConfigurationInvalid |
      | DateWindow | {"windowKind":"Fixed","startsAt":"2026-12-08T09:00:00Z","endsAt":"2026-12-08T17:00:00Z","days":["Monday"],"timeZone":"Europe/London"}         | DateWindowInvalid              |
      | DateWindow | {"windowKind":"Fixed","startsAt":"2026-12-08T17:00:00Z","endsAt":"2026-12-08T09:00:00Z","timeZone":"Europe/London"}                           | DateWindowInvalid              |
      | DateWindow | {"windowKind":"Weekly","timeZone":"Europe/London"}                                                                                            | EvaluationConfigurationInvalid |
      | DateWindow | {"windowKind":"Fixed","startsAt":"2026-12-08T09:00:00Z","endsAt":"2026-12-08T17:00:00Z","timeZone":"Nowhere/Town"}                            | TimeZoneUnknown                |
