@orders
Feature: Orders
  The words of a step are the keyword collection's, and this project adds one.

  Background:
    Given the data set "Orders"

  Scenario: The load holds its rows
    Then "Orders" holds exactly 2 rows

  Scenario Outline: The load holds rows by a comparison
    Then "Orders" holds <comparison> <count> rows

    Examples:
      | comparison | count |
      | at least   | 1     |
      | at most    | 2     |

  Scenario: A keyword the project adds is read
    Probe the data set "Orders"

  Rule: Under a rule

    Scenario: A scenario under a rule runs
      Then "Orders" holds exactly 2 rows
