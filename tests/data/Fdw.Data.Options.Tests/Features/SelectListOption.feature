@FDW-7454 @P1 @CoreFramework
Feature: Select list options
  A select list option puts a value in a list of values or takes it out. A row is applied to the list it is given, and a row that is not active changes nothing.
  Converted from SelectListOptionTests (13 tests).

  Scenario: Include puts the value in the list
    Given a list of "A"
    When the value "B" is included
    Then the list is "A, B"

  Scenario: Include does not list a value twice
    Given a list of "A, B"
    When the value "A" is included
    Then the list is "A, B"

  Scenario: Include compares values exactly
    Given a list of "A"
    When the value "a" is included
    Then the list is "A, a"

  Scenario: Exclude takes the value out of the list
    Given a list of "A, B, C"
    When the value "B" is excluded
    Then the list is "A, C"

  Scenario: Excluding a value that is not in the list leaves the list as it was
    Given a list of "A, B"
    When the value "Z" is excluded
    Then the list is "A, B"

  Scenario: An inactive include leaves the list as it was
    Given a list of "A"
    When the value "B" is included by an inactive row
    Then the list is "A"

  Scenario: An inactive exclude leaves the list as it was
    Given a list of "A"
    When the value "A" is excluded by an inactive row
    Then the list is "A"

  Scenario: An inactive row with no value is not refused
    Given an empty list
    When an inactive Include row carries no value
    Then the row is not refused

  Scenario: Applying a row does not change the list it was given
    Given a list of "A, B"
    When the value "C" is included and the value "A" is excluded, each applied to the list as it was given
    Then the given list is still "A, B"

  Scenario Outline: A row with no value is refused with the value-required code
    When an Include row and an Exclude row both carry <kind of value>
    Then both are refused with the code "DataOptionValueRequired" numbered 20000

    Examples:
      | kind of value  |
      | no value       |
      | an empty value |
      | a blank value  |

  Scenario: The outcome names the option type and the option that were applied
    Given an empty list
    When the value "A" is included
    Then the outcome names the option type "SelectList" and the option "Include"

  Scenario: Include applies before Exclude
    Then Include applies before Exclude

  Scenario: A value that is included and then excluded ends out of the list
    Given an empty list
    When the value "A" is included
    And the value "A" is excluded
    Then the list is empty
