@FDW-8053 @P0 @DataSets
Feature: A Graph data set read joins text by the server's choice
  A Graph data set that joins two data sets in memory matches key texts that differ only in case when the server's joins ignore case, and leaves them unmatched when its joins match exact text.
  A read that cannot learn the server's choice fails. It never joins by an assumed one.

  Background:
    Given orders keyed "alpha" and "bravo"
    And refunds keyed "ALPHA" and "bravo"

  Scenario: A server whose joins ignore case matches key texts that differ only in case
    Given the server's joins in memory ignore case
    When the Graph data set that joins orders to refunds is read
    Then the read answers the orders "alpha" and "bravo"

  Scenario: A server whose joins match exact text leaves out a pair that differs only in case
    Given the server's joins in memory match exact text
    When the Graph data set that joins orders to refunds is read
    Then the read answers only the order "bravo"

  Scenario: A server's choice that cannot be read fails the read
    Given the server's choice about case in joins cannot be read because "the settings store is unavailable"
    When the Graph data set that joins orders to refunds is read
    Then the read fails saying "the settings store is unavailable"
