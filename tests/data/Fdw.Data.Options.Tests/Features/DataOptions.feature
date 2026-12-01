@FDW-7454 @P1 @CoreFramework
Feature: Data options
  A stored row names an option type and an option, and is applied from that text alone. A name no option answers to is refused with a numbered code, and nothing throws.
  Converted from DataOptionsTests (5 tests). The three DataOptionKindsTests tests, which only checked that type collections hold their options, are not converted.

  Scenario: The options of the select list are Include and Exclude
    When the options of the option type "SelectList" are listed
    Then the options are "Include, Exclude", in any order

  Scenario: An option of an unknown option type is refused
    Given a stored row of the option type "NoSuchType" and the option "Include"
    When the row is applied
    Then it is refused with the code "DataOptionTypeNotFound" numbered 31000

  Scenario: An unknown option of the select list is refused
    Given a stored row of the option type "SelectList" and the option "NoSuchOption"
    When the row is applied
    Then it is refused with the code "DataOptionNotFound" numbered 30000

  Scenario: A refusal carries the names that were asked for
    Given a stored row of the option type "SelectList" and the option "NoSuchOption"
    When the row is applied
    Then the refusal carries the option type "SelectList" and the option "NoSuchOption"

  Scenario: A stored row applies from its text alone
    Given a stored row of the option type "SelectList" and the option "Include" with the value "A"
    When the row is applied
    Then the row is not refused
    And the list is "A"
