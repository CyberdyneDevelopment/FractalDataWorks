@FDW-7950 @P2 @CoreFramework
Feature: Time window rule
  The time window rule fires while a run has lasted no longer than the window, and a negated rule answers the opposite.
  Converted from TimeWindowConditionTests (5 of 6 tests). Not converted: the test that only read back the rule's name, icon and color. A rule with no window is refused with a code (Mike, 2026-11-24, FDW-7951: "return an error code"); it used to answer that it does not fire.

  Background:
    Given the time window rule

  Scenario Outline: A run of <run> minutes against a window of <window> minutes, so the rule <outcome>
    Given the run lasted <run> minutes
    And the window is <window> minutes
    When the rule is evaluated
    Then the rule <outcome>

    Examples:
      | run | window | outcome       |
      | 5   | 10     | fires         |
      | 10  | 5      | does not fire |
      | 5   | 5      | fires         |

  Scenario: A negated time window rule does not fire for a run within the window
    Given the run lasted 5 minutes
    And the window is 10 minutes
    And the rule is negated
    When the rule is evaluated
    Then the rule does not fire

  Scenario: A time window rule with no window is refused
    Given the run lasted 5 minutes
    When the rule is evaluated
    Then the rule is refused with the code "NOTIFICATIONCONDITION-21000" for its missing "time window"
