@FDW-7950 @P2 @CoreFramework
Feature: Retry threshold rule
  The retry threshold rule fires when a run has been retried at least as often as the threshold, and a negated rule answers the opposite.
  Converted from RetryThresholdConditionTests (5 of 6 tests). Not converted: the test that only read back the rule's name, icon and color. A rule with no threshold is refused with a code (Mike, 2026-11-24, FDW-7951: "return an error code"); it used to answer that it does not fire.

  Background:
    Given the retry threshold rule

  Scenario Outline: A run retried <retries> times against a threshold of <threshold>, so the rule <outcome>
    Given the run has been retried <retries> times
    And the threshold is <threshold>
    When the rule is evaluated
    Then the rule <outcome>

    Examples:
      | retries | threshold | outcome       |
      | 5       | 5         | fires         |
      | 10      | 5         | fires         |
      | 3       | 5         | does not fire |

  Scenario: A negated retry threshold rule does not fire for a run retried more often than the threshold
    Given the run has been retried 10 times
    And the threshold is 5
    And the rule is negated
    When the rule is evaluated
    Then the rule does not fire

  Scenario: A retry threshold rule with no threshold is refused
    Given the run has been retried 5 times
    When the rule is evaluated
    Then the rule is refused with the code "NOTIFICATIONCONDITION-21000" for its missing "threshold"
