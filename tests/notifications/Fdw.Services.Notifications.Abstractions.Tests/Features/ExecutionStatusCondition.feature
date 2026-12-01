@FDW-7950 @P2 @CoreFramework
Feature: Execution status rule
  The execution status rule fires when the run's execution status is the expected status, ignoring letter case, and a negated rule answers the opposite.
  Converted from ExecutionStatusConditionTests (8 of 9 tests). Not converted: the test that only read back the rule's name, icon and color. A rule with no expected status, or for a run with no status, is refused with a code (Mike, 2026-11-24, FDW-7951: "return an error code"); the four old tests said it does not fire.

  Background:
    Given the execution status rule

  Scenario Outline: A run status of <run status> against an expected status of <expected status>, so the rule <outcome>
    Given the run's execution status is <run status>
    And the expected status is <expected status>
    When the rule is evaluated
    Then the rule <outcome>

    Examples:
      | run status | expected status | outcome       |
      | "Failed"   | "Failed"        | fires         |
      | "Failed"   | "Succeeded"     | does not fire |

  Scenario: The execution status rule fires when the statuses differ only in letter case
    Given the run's execution status is "Failed"
    And the expected status is "failed"
    When the rule is evaluated
    Then the rule fires

  Scenario: A negated execution status rule does not fire when the statuses match
    Given the run's execution status is "Failed"
    And the expected status is "Failed"
    And the rule is negated
    When the rule is evaluated
    Then the rule does not fire

  Scenario: An execution status rule with no expected status is refused
    Given the run's execution status is "Failed"
    When the rule is evaluated
    Then the rule is refused with the code "NOTIFICATIONCONDITION-21000" for its missing "expected status"

  Scenario: An execution status rule with an empty expected status is refused
    Given the run's execution status is "Failed"
    And the expected status is ""
    When the rule is evaluated
    Then the rule is refused with the code "NOTIFICATIONCONDITION-21000" for its missing "expected status"

  Scenario: An execution status rule for a run with no status is refused
    Given the expected status is "Failed"
    When the rule is evaluated
    Then the rule is refused with the code "NOTIFICATIONCONDITION-21001" for its missing "execution status"

  Scenario: An execution status rule for a run with an empty status is refused
    Given the run's execution status is ""
    And the expected status is "Failed"
    When the rule is evaluated
    Then the rule is refused with the code "NOTIFICATIONCONDITION-21001" for its missing "execution status"
