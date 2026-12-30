@FDW-7441 @FDW-8146
Feature: A page of whole records chosen by one query on the domain's table
  A list that hands out whole records is searched, ordered and paged by one query on the domain's table, and each record's own description is read with its
  row. A page fails for what is wrong on it, and for nothing on another page.

  The steps run the real provider base over a store held in memory; the description service is stood in for.

  Background:
    Given a domain holding the members "alpha" described as "the first", "beta" described as "the second" and "gamma" with no description

  Scenario: A page holds its members in name order, each with its own description, and says another follows
    When a page of 2 is read with the total
    Then the page holds "alpha, beta"
    And "alpha" shows the description "the first"
    And "beta" shows the description "the second"
    And another page follows
    And the total is 3

  Scenario: A member with no description keeps its row
    When a page of 3 is read with the total
    Then the page holds "alpha, beta, gamma"
    And "gamma" shows no description
    And no other page follows

  Scenario: A search keeps the members it matches, and the total counts the same members
    When a page of 2 is read with the total, searching for "et"
    Then the page holds "beta"
    And the total is 1
    And no other page follows

  Scenario Outline: A broken description on the first row of the next page does not fail this page
    Given the description of "gamma" is broken
    When a page of 2 is read <how>
    Then the page holds "alpha, beta"
    And another page follows

    Examples:
      | how              |
      | by a query       |
      | by skip and take |

  Scenario: A broken description fails the page that shows its member
    Given the description of "beta" is broken
    When a page of 2 is read with the total
    Then the page is refused for the broken description of "beta"

  Scenario: A page read without the descriptions does not fail on a broken one
    Given the description of "beta" is broken
    When a page of 3 is read leaving out the descriptions
    Then the page holds "alpha, beta, gamma"
    And "alpha" shows no description

  Scenario: A member deleted while the page is read is left out and is not counted
    Given "beta" is deleted after the page's rows are read
    When a page of 3 is read with the total
    Then the page holds "alpha, gamma"
    And the total is 2

  Scenario: A current member with no implementation row fails the page
    Given "beta" has no implementation row
    When a page of 3 is read with the total
    Then the page is refused because "beta" has no implementation row

  Scenario: A member with no implementation row on the next page does not fail this page
    Given "gamma" has no implementation row
    When a page of 2 is read with the total
    Then the page holds "alpha, beta"

  Scenario: The page read by skip and take still leaves out a member with no implementation row
    Given "beta" has no implementation row
    When a page of 3 is read by skip and take
    Then the page holds "alpha, gamma"
