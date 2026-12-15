@FDW-7950 @P2 @CoreFramework
Feature: Consecutive failures rule
  The consecutive failures rule fires when a run has failed at least as many times in a row as the threshold, and a negated rule answers the opposite.
  Converted from ConsecutiveFailuresConditionTests (5 of 6 tests). Not converted: the test that only read back the rule's name, icon and color. A rule with no threshold is refused with a code (Mike, 2026-11-24, FDW-7951: "return an error code"); it used to answer that it does not fire.

  Background:
    Given the consecutive failures rule

  Scenario Outline: A run that failed <failures> times in a row against a threshold of <threshold>, so the rule <outcome>
    Given the run has failed <failures> times in a row
    And the threshold is <threshold>
    When the rule is evaluated
    Then the rule <outcome>

    Examples:
      | failures | threshold | outcome       |
      | 5        | 5         | fires         |
      | 10       | 5         | fires         |
      | 3        | 5         | does not fire |

  Scenario: A negated consecutive failures rule does not fire for a run that failed more often than the threshold
    Given the run has failed 10 times in a row
    And the threshold is 5
    And the rule is negated
    When the rule is evaluated
    Then the rule does not fire

  Scenario: A consecutive failures rule with no threshold is refused
    Given the run has failed 5 times in a row
    When the rule is evaluated
    Then the rule is refused with the code "NOTIFICATIONCONDITION-21000" for its missing "threshold"
