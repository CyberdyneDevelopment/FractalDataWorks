@FDW-7441 @FDW-8148 @nonparallelizable
Feature: A domain query filters on a description in the same query
  A person who queries a domain through its query route may filter on its things' descriptions, alone or with the route's other fields, and the page,
  its order and its total come from one query. The description is compared in the language the server states. A description cannot be sorted on.

  The scenarios query the roles; every route that declares a description answers the same way.

  Words in braces, such as {alpha}, stand for a text no other thing holds, made for the scenario that uses it.

  Background:
    Given a person who may read and change the things the domain lists show

  Scenario: A filter that a description contains a text finds the thing whose description holds it
    Given in the "roles" list a thing "ledger" with the description "Keeps the {alpha} ledger"
    And in the "roles" list a thing "other" with the description "Keeps the {beta} ledger"
    When the person queries the roles whose description contains "{alpha}"
    Then the domain list answers exactly "ledger"

  Scenario: A filter that a description starts with a text matches only its start
    Given in the "roles" list a thing "ledger" with the description "{alpha} keeps the {beta} ledger"
    When the person queries the roles whose description starts with "{alpha}"
    Then the domain list answers exactly "ledger"
    When the person queries the roles whose description starts with "{beta}"
    Then the domain list answers nothing

  Scenario: A filter that a description equals a text matches only the whole description
    Given in the "roles" list a thing "ledger" with the description "{alpha} {beta}"
    When the person queries the roles whose description equals "{alpha} {beta}"
    Then the domain list answers exactly "ledger"
    When the person queries the roles whose description equals "{alpha}"
    Then the domain list answers nothing

  Scenario: A description condition joins the route's other fields in one filter
    Given in the "roles" list a thing "named" with no description
    And in the "roles" list a thing "described" with the description "Keeps the {gamma} ledger"
    When the person queries the roles whose name is the name of "named" or whose description contains "{gamma}"
    Then the domain list answers "named" and "described" and a total of 2

  Scenario: A person of another tenant finds nothing by a description
    Given in the "roles" list a thing "ledger" with the description "Keeps the {alpha} ledger"
    When a person of another tenant queries the roles whose description contains "{alpha}"
    Then the domain list answers nothing

  Scenario: A description cannot be sorted on
    When the person queries the roles sorted by description
    Then the answer carries the code RESTENDPOINTS-20003

  Scenario: A description is compared only by contains, starts with or equals
    Given in the "roles" list a thing "ledger" with the description "Keeps the {alpha} ledger"
    When the person queries the roles whose description ends with "ledger"
    Then the answer carries the code Descriptions-21408
