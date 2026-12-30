@FDW-11100
Feature: A data set gives its reader only the rows the reader may read
  A container can ask for a permission. Whoever does not hold it is refused the rows, through a data set as in a direct read. A data set hands on no right.

  The fixture's container KindClosed asks for a permission that no scenario person holds.

  Background:
    Given a person who may read and change data sets

  Scenario: The rows of a data set over a closed container are refused
    Given a data set of one source over the closed container
    When the person reads the rows of the data set
    Then the answer status is 403
    And the answer carries the code DATA-101000

  Scenario: A preview of a data set over a closed container is refused
    Given a data set of one source over the closed container
    When the person previews the data set
    Then the answer status is 403
    And the answer carries the code DATA-101000

  Scenario: One closed container refuses a data set that stacks it with an open one
    Given a data set that stacks the orders container and the closed container
    When the person reads the rows of the data set
    Then the answer status is 403
    And the answer carries the code DATA-101000
