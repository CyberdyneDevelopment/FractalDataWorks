@FDW-8360 @P1 @Scheduling
Feature: The schedule client states the schedules a list answered without
  The scheduler's list answers the schedules it read and, in its leftOut member, each schedule it could not read with its code. The client hands the
  schedules back and carries each one left out on its success, so a caller that passes the list on states it too.

  Scenario: An answer that leaves a schedule out carries it with its code
    Given the host answers the schedules "alpha" and "gamma", leaving out "beta" with the code "SERVICES-61006"
    When the client lists the schedules
    Then the client lists "alpha, gamma"
    And the client states "beta" left out with the code "SERVICES-61006"

  Scenario: An answer that is a plain array states nothing left out
    Given the host answers the schedules "alpha" and "gamma" as a plain array
    When the client lists the schedules
    Then the client lists "alpha, gamma"
    And the client states nothing left out
