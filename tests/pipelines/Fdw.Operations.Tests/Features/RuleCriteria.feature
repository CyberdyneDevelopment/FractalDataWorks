@FDW-3936 @FDW-9493 @P0 @Etl
Feature: A stored rule's filter group and condition rows make its criteria, and rows that do not make one are refused

  Scenario: Rows make the nested filter model
    Given the rule's rows are "any of failures at least 3, or all of rejected over 10 and run time over 5 minutes"
    When the criteria are read
    Then the criteria are an "Or" group of 2 nodes
    And its first node is a condition with the value 3
    And its second node is an "And" group

  Scenario Outline: The criteria are judged by the filter model's own logic, with typed values
    Given the rule's rows are "any of failures at least 3, or all of rejected over 10 and run time over 5 minutes"
    When the criteria are read
    Then <failures> failures, <rejected> rejected and a run time of <minutes> minutes <answer>

    Examples:
      | failures | rejected | minutes | answer       |
      | 3        | 0        | 0       | match        |
      | 1        | 11       | 6       | match        |
      | 1        | 11       | 1       | do not match |

  Scenario: A condition whose comparison takes no value needs no value
    Given the rule's rows are "all of state is null"
    When the criteria are read
    Then the criteria are an "And" group of 1 node
    And its first node is a condition with no value

  Scenario Outline: Rows that do not make a criteria are refused
    Given the rule's rows are "<rows>"
    When the criteria are read
    Then the criteria are refused

    Examples:
      | rows                                 |
      | no group                             |
      | two groups that hang from none       |
      | a group whose operator is Maybe      |
      | a group with no condition            |
      | a comparison NoSuchOperator          |
      | an Int64 value one                   |
      | Equal with no value                  |
      | a Decimal value                      |
      | a comparison In                      |
      | two groups that hang from each other |

  Scenario: A group that hangs from no group of the rule is refused, saying so
    Given the rule's rows are "a group that hangs from a group the rule does not hold"
    When the criteria are read
    Then the criteria are refused, saying "hangs from no group of the rule"

  Scenario: Groups that make a cycle among themselves are refused, saying so
    Given the rule's rows are "two groups that hang from each other beside the root"
    When the criteria are read
    Then the criteria are refused, saying "make a cycle"

  @P1 @Logging
  Scenario: A rule without a criteria writes its line
    Given the rule's rows are "no group"
    When the criteria are read
    Then the criteria are refused, and the line "EvaluationRuleInvalid" is the only line written
