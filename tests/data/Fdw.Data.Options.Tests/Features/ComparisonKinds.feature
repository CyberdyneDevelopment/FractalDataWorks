@FDW-7454 @FDW-6340 @P1 @CoreFramework
Feature: Comparison kinds
  Each comparison kind adds one condition to a filter on a field, and the number of values it was given is checked once.
  Converted from ComparisonKindTests (9 tests; the 8 single-value and list rows are Scenario Outline examples).

  Scenario Outline: A single-value kind adds one condition on the field
    Given a filter with no conditions
    When the <kind> comparison is added on the field "Wins" with the number 10
    Then the comparison is accepted
    And the filter holds one condition on the field "Wins" with the operator "<operator>" and the number 10

    Examples:
      | kind               | operator           |
      | Equal              | Equal              |
      | NotEqual           | NotEqual           |
      | GreaterThan        | GreaterThan        |
      | GreaterThanOrEqual | GreaterThanOrEqual |
      | LessThan           | LessThan           |
      | LessThanOrEqual    | LessThanOrEqual    |

  Scenario Outline: A list kind adds one condition holding the whole list
    Given a filter with no conditions
    When the <kind> comparison is added on the field "Division" with the list "East, West"
    Then the filter holds one condition with the operator "<operator>" and the list "East, West"

    Examples:
      | kind  | operator |
      | In    | In       |
      | NotIn | NotIn    |

  Scenario: A list kind takes a single value as a list of one
    Given a filter with no conditions
    When the In comparison is added on the field "Division" with the text "East"
    Then the comparison is accepted
    And the filter holds one condition with the operator "In" and the list "East"

  Scenario: Between adds the low and the high as two conditions
    Given a filter with no conditions
    When the Between comparison is added on the field "Wins" with the low 5 and the high 12
    Then the comparison is accepted
    And the filter holds one group of a "GreaterThanOrEqual" condition on 5 and a "LessThanOrEqual" condition on 12

  Scenario: A second kind is added beside the first in one group
    Given a filter with no conditions
    When the Equal comparison is added on the field "Division" with the text "East"
    And the GreaterThan comparison is added on the field "Wins" with the number 10
    Then the filter holds one group of two conditions

  Scenario: A kind that takes one value refuses a list of two
    Given a filter with no conditions
    When the Equal comparison is added on the field "Division" with the list "East, West"
    Then it is refused with the code "DataOptionValueCountOutOfRange" numbered 20001

  Scenario: A kind that takes two values refuses one
    Given a filter with no conditions
    When the Between comparison is added on the field "Wins" with the number 5
    Then it is refused with the code "DataOptionValueCountOutOfRange" numbered 20001

  Scenario: A list kind refuses an empty list
    Given a filter with no conditions
    When the In comparison is added on the field "Division" with an empty list
    Then it is refused with the code "DataOptionValueCountOutOfRange" numbered 20001

  Scenario: A refused comparison leaves the filter as it was
    Given a filter with no conditions
    When the Equal comparison is added on the field "Division" with the list "East, West"
    Then the filter holds no condition
