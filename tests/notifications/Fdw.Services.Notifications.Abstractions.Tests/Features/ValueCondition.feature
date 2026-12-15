@FDW-7950 @P2 @CoreFramework
Feature: Value rule
  The value rule compares the actual value of a field with a comparison value by an operator, and a negated rule answers the opposite. The number operators compare two numbers as numbers and two texts as text, and refuse a number against a text.
  Converted from ValueConditionTests (24 of 25 tests; the test that only read back the rule's name, icon and color is not converted). A value rule with a missing input is refused with a code (Mike, 2026-11-24, FDW-7951: "return an error code"); the four old tests said it does not fire. An operator the rule does not know is refused too, and the number operators compare by type (Mike, 2026-11-27, FDW-7951); the two old tests said an unknown operator does not fire and that a number operator compares anything that is not a number as text.

  Background:
    Given the value rule

  Scenario Outline: The operator <operator> on the actual value <actual> against the comparison value <comparison>, so the rule <outcome>
    Given the operator is <operator>
    And the comparison value is <comparison>
    And the actual value is <actual>
    When the rule is evaluated
    Then the rule <outcome>

    Examples:
      | operator     | comparison | actual                 | outcome       |
      | "Equal"      | "test"     | "test"                 | fires         |
      | "Equal"      | "test1"    | "test2"                | does not fire |
      | "NotEqual"   | "test1"    | "test2"                | fires         |
      | "Contains"   | "test"     | "this is a test value" | fires         |
      | "Contains"   | "missing"  | "this is a test value" | does not fire |
      | "StartsWith" | "test"     | "test value"           | fires         |
      | "StartsWith" | "prefix"   | "test value"           | does not fire |
      | "EndsWith"   | "value"    | "test value"           | fires         |
      | "EndsWith"   | "suffix"   | "test value"           | does not fire |

  Scenario Outline: The number operator <operator> on the actual value <actual> against the comparison value <comparison>, so the rule <outcome>
    Given the operator is <operator>
    And the comparison value is <comparison>
    And the actual value is <actual>
    When the rule is evaluated
    Then the rule <outcome>

    Examples:
      | operator             | comparison | actual | outcome       |
      | "GreaterThan"        | "5"        | "10"   | fires         |
      | "GreaterThan"        | "10"       | "5"    | does not fire |
      | "LessThan"           | "10"       | "5"    | fires         |
      | "LessThan"           | "5"        | "10"   | does not fire |
      | "GreaterThanOrEqual" | "10"       | "10"   | fires         |
      | "GreaterThanOrEqual" | "5"        | "10"   | fires         |
      | "LessThanOrEqual"    | "10"       | "10"   | fires         |
      | "LessThanOrEqual"    | "10"       | "5"    | fires         |

  Scenario: A negated value rule does not fire when the values are equal
    Given the operator is "Equal"
    And the comparison value is "test"
    And the actual value is "test"
    And the rule is negated
    When the rule is evaluated
    Then the rule does not fire

  Scenario: A value rule with no operator is refused
    Given the comparison value is "test"
    And the actual value is "test"
    When the rule is evaluated
    Then the rule is refused with the code "NOTIFICATIONCONDITION-21000" for its missing "operator"

  Scenario: A value rule with an empty operator is refused
    Given the operator is ""
    And the comparison value is "test"
    And the actual value is "test"
    When the rule is evaluated
    Then the rule is refused with the code "NOTIFICATIONCONDITION-21000" for its missing "operator"

  Scenario: A value rule with no comparison value is refused
    Given the operator is "Equal"
    And the actual value is "test"
    When the rule is evaluated
    Then the rule is refused with the code "NOTIFICATIONCONDITION-21000" for its missing "comparison value"

  Scenario: A value rule with no actual value is refused
    Given the operator is "Equal"
    And the comparison value is "test"
    When the rule is evaluated
    Then the rule is refused with the code "NOTIFICATIONCONDITION-21001" for its missing "actual value"

  Scenario Outline: The number operator <operator> compares two texts, the actual value <actual> and the comparison value <comparison>, so the rule <outcome>
    Given the operator is <operator>
    And the comparison value is <comparison>
    And the actual value is <actual>
    When the rule is evaluated
    Then the rule <outcome>

    Examples:
      | operator             | comparison | actual | outcome       |
      | "GreaterThan"        | "abc"      | "def"  | fires         |
      | "GreaterThan"        | "def"      | "abc"  | does not fire |
      | "LessThan"           | "def"      | "abc"  | fires         |
      | "LessThan"           | "abc"      | "def"  | does not fire |
      | "GreaterThanOrEqual" | "abc"      | "abc"  | fires         |
      | "LessThanOrEqual"    | "def"      | "abc"  | fires         |

  Scenario Outline: The number operator <operator> is refused for the actual value <actual> against the comparison value <comparison>, a number against a text
    Given the operator is <operator>
    And the comparison value is <comparison>
    And the actual value is <actual>
    When the rule is evaluated
    Then the rule is refused with the code "NOTIFICATIONCONDITION-21003" because the <number> is a number and the <text> is text

    Examples:
      | operator             | comparison | actual | number             | text               |
      | "GreaterThan"        | "abc"      | "10"   | "actual value"     | "comparison value" |
      | "LessThan"           | "10"       | "abc"  | "comparison value" | "actual value"     |
      | "GreaterThanOrEqual" | "abc"      | "10"   | "actual value"     | "comparison value" |
      | "LessThanOrEqual"    | "10"       | "abc"  | "comparison value" | "actual value"     |

  Scenario: A value rule with an operator it does not know is refused
    Given the operator is "UnknownOperator"
    And the comparison value is "test"
    And the actual value is "test"
    When the rule is evaluated
    Then the rule is refused with the code "NOTIFICATIONCONDITION-21002" for the operator "UnknownOperator"

  Scenario: A negated value rule with an operator it does not know is refused and does not fire
    Given the operator is "UnknownOperator"
    And the comparison value is "test"
    And the actual value is "test"
    And the rule is negated
    When the rule is evaluated
    Then the rule is refused with the code "NOTIFICATIONCONDITION-21002" for the operator "UnknownOperator"

  Scenario: A value rule with an operator written in another letter case is refused
    Given the operator is "equal"
    And the comparison value is "test"
    And the actual value is "test"
    When the rule is evaluated
    Then the rule is refused with the code "NOTIFICATIONCONDITION-21002" for the operator "equal"
