@FDW-9505 @P1
Feature: The executions of a subject
  An execution item states its subject, the pipeline a run runs or the schedule a fire fires, when its type takes one, and the tracker reads a subject's
  executions: those still running, the newest that ended, the last one, and those that ended in a window. Each read is of one item type, within the
  caller's tenants, newest first. A create without the subject its type needs, or with one its type does not take, is refused. A run a schedule's
  fire starts roots its own tree, so the run is what its report and its notifications are about (FDW-9505).

  Background:
    Given the caller is "a run of the global tenant"
    And the executions
      | item  | type         | subject  | created              | ended                |
      | one   | Job          | Orders   | 2026-12-01T01:00:00Z | 2026-12-01T01:10:00Z |
      | two   | Job          | Orders   | 2026-12-02T01:00:00Z | 2026-12-02T01:10:00Z |
      | three | Job          | Orders   | 2026-12-03T01:00:00Z |                      |
      | other | Job          | Invoices | 2026-12-04T01:00:00Z | 2026-12-04T01:10:00Z |
      | late  | Job          | Invoices | 2026-12-04T02:00:00Z |                      |
      | fire  | ScheduleFire | Nightly  | 2026-12-05T01:00:00Z |                      |

  Scenario Outline: The running executions are those of the type, and of the subject when one is stated, that have not ended
    When the running "<type>" executions of "<subject>" are read
    Then the executions read are "<read>"

    Examples:
      | type         | subject | read        |
      | Job          | Orders  | three       |
      | Job          | any     | late, three |
      | ScheduleFire | Nightly | fire        |
      | ScheduleFire | Orders  |             |

  Scenario Outline: The newest ended executions of a subject are read newest first, at most as many as asked
    When the newest <count> ended "Job" executions of "Orders" are read
    Then the executions read are "<read>"

    Examples:
      | count | read     |
      | 1     | two      |
      | 5     | two, one |

  Scenario: Asking for fewer than one ended execution is refused
    When the newest 0 ended "Job" executions of "Orders" are read
    Then the read is refused with the code "OPERATIONS-20034"

  Scenario Outline: The last execution of a subject is the one created last, ended or not
    When the last "Job" execution of "<subject>" is read
    Then the executions read are "<read>"

    Examples:
      | subject  | read  |
      | Orders   | three |
      | Invoices | late  |
      | Payroll  |       |

  Scenario Outline: The executions that ended in a window are those that ended at its start or after, and before its end
    When the "Job" executions of "<subject>" that ended from "<from>" to "<to>" are read
    Then the executions read are "<read>"

    Examples:
      | subject | from                 | to                   | read            |
      | Orders  | 2026-12-01T01:10:00Z | 2026-12-02T01:10:00Z | one             |
      | any     | 2026-12-01T00:00:00Z | 2026-12-05T00:00:00Z | other, two, one |

  Scenario: A window that ends where it starts is refused
    When the "Job" executions of "any" that ended from "2026-12-02T00:00:00Z" to "2026-12-02T00:00:00Z" are read
    Then the read is refused with the code "OPERATIONS-20031"

  Scenario Outline: A create without the subject its type needs, or with one its type does not take, is refused and records nothing
    When the caller records a "<type>" execution of "<subject>"
    Then the record is refused with the code "<code>"
    And nothing is recorded

    Examples:
      | type         | subject      | code             |
      | Job          | none         | OPERATIONS-20032 |
      | Job          | the empty Id | OPERATIONS-20032 |
      | ScheduleFire | none         | OPERATIONS-20032 |
      | Stage        | Orders       | OPERATIONS-20033 |

  Scenario: A run a schedule's fire starts is the fire's child and roots its own tree
    When the caller records a "Job" execution of "Orders" under the execution "fire"
    Then the execution recorded is a child of "fire"
    And the execution recorded roots its own tree

  Scenario: A stage of a run is in the run's tree
    When the caller records a "Stage" execution of "none" under the execution "three"
    Then the execution recorded is a child of "three"
    And the execution recorded is in the tree of "three"
