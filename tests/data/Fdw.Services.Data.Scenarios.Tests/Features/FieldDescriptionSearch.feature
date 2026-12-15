@FDW-7441 @FDW-8149 @nonparallelizable
Feature: The catalog search finds a field by its description in the query that ranks and counts the fields
  A person who searches the catalog's data set fields or container fields finds a field by its name and by its description. A field the name finds
  ranks before one only its description finds, a field both find is listed and counted once, and the total counts every field either finds. The search
  reads the descriptions in the same query that reads the closest fields and in the same query that counts them.

  Words in braces, such as {alpha}, stand for a text nothing else holds, made for the scenario that uses it.

  Background:
    Given a person who may read and change data stores

  Scenario: A data set field is found by its description, which the catalog shows
    Given a data set "orders" whose field is described as "Counts the {alpha} orders"
    When the person searches the catalog's data set fields for "{alpha}"
    Then the catalog answers the field "OrderKey" with the description "Counts the {alpha} orders"
    And the catalog total is 1

  Scenario: A container field is found by its description, which the catalog shows
    Given a data store "holder" whose field is described as "Holds the {beta} rows"
    When the person searches the catalog's container fields for "{beta}"
    Then the catalog answers the field "Id" with the description "Holds the {beta} rows"
    And the catalog total is 1

  Scenario: The fields the name finds come first, and a field both find is listed and counted once
    Given a data store "named" holding a field named "{gamma}Count" described as "A plain count"
    And a data store "both" holding a field named "{gamma}Total" described as "The {gamma} total"
    And a data store "described" whose field is described as "The {gamma} amount"
    When the person searches the catalog's container fields for "{gamma}"
    Then the catalog answers the fields in this order:
      | name         |
      | {gamma}Count |
      | {gamma}Total |
      | Id           |
    And the catalog total is 3

  Scenario: The total counts every field the name or the description finds, beyond the page
    Given a data store "named" holding a field named "{delta}Count" described as "A plain count"
    And a data store "described" whose field is described as "The {delta} amount"
    And a data store "again" whose field is described as "Another {delta} amount"
    When the person searches the catalog's container fields for "{delta}" taking 1
    Then the catalog answers the fields in this order:
      | name         |
      | {delta}Count |
    And the catalog total is 3

  Scenario: A person of another tenant does not find a field by its description
    Given a data store "holder" whose field is described as "Holds the {beta} rows"
    And a data set "orders" whose field is described as "Counts the {alpha} orders"
    When a person of another tenant searches the catalog's container fields for "{beta}"
    Then the catalog answers no field
    When a person of another tenant searches the catalog's data set fields for "{alpha}"
    Then the catalog answers no field
