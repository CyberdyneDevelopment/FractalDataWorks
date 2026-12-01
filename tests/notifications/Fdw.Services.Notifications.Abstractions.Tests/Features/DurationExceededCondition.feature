@FDW-7950 @P2 @CoreFramework
Feature: Duration exceeded rule
  The duration exceeded rule fires when a run lasted longer than the duration threshold, and a negated rule answers the opposite.
  Converted from DurationExceededConditionTests (5 of 6 tests). Not converted: the test that only read back the rule's name, icon and color. A rule with no duration threshold is refused with a code (Mike, 2026-11-24, FDW-7951: "return an error code"); it used to answer that it does not fire.

  Background:
    Given the duration exceeded rule

  Scenario Outline: A run of <run> minutes against a duration threshold of <threshold> minutes, so the rule <outcome>
    Given the run lasted <run> minutes
    And the duration threshold is <threshold> minutes
    When the rule is evaluated
    Then the rule <outcome>

    Examples:
      | run | threshold | outcome       |
      | 10  | 5         | fires         |
      | 5   | 10        | does not fire |
      | 5   | 5         | does not fire |

  Scenario: A negated duration exceeded rule does not fire for a run that lasted longer than the threshold
    Given the run lasted 10 minutes
    And the duration threshold is 5 minutes
    And the rule is negated
    When the rule is evaluated
    Then the rule does not fire

  Scenario: A duration exceeded rule with no duration threshold is refused
    Given the run lasted 10 minutes
    When the rule is evaluated
    Then the rule is refused with the code "NOTIFICATIONCONDITION-21000" for its missing "duration threshold"
