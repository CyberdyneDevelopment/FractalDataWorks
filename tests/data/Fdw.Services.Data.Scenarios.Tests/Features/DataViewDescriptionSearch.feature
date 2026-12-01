@FDW-7441 @FDW-8144 @nonparallelizable
Feature: A data view list finds a data view by its descriptions
  A person who searches the data views finds one by its name, its display name and its description, in the list they already use.

  A data view holds no fields, joins or aggregates. A sample attached to it through the data set routes is read under datasets:read and this list
  does not show it, so this list does not search it; the data set list still does.

  A description is stored in parts. A search finds a text inside any one part and misses a text that crosses the boundary between two parts.

  Words in braces, such as {alpha}, stand for a text nothing else holds, made for the scenario that uses it.

  Background:
    Given a person who may read and change data views
    And the search reach is "Everything"

  Scenario: A data view is found by its name, and one with no description keeps its row
    Given a data view "plain" with no description
    When the person searches the data views for the name of "plain"
    Then the answer lists exactly "plain"
    And the row "plain" shows no description

  Scenario: A data view is found by its display name
    Given a data view "shown" with the display name "The {alpha} board"
    When the person searches the data views for "{alpha}"
    Then the answer lists exactly "shown"

  Scenario: A data view is found by its own description, which the list shows
    Given a data view "ledger" with the description "The {alpha} ledger view"
    When the person searches the data views for "{alpha}"
    Then the answer lists exactly "ledger"
    And the row "ledger" shows the description "The {alpha} ledger view"

  Scenario: A sample attached to a data view is found by the data set list and not by the data view list
    Given a data view "sampled" with no description
    And the data view "sampled" has a sample described as "Three {gamma} rows"
    When the person searches the data views for "{gamma}"
    Then the search finds nothing
    When the person searches the data sets for "{gamma}"
    Then the answer lists exactly "sampled"

  Scenario: Reaching names only, a description finds nothing and is still shown
    Given a data view "ledger" with the description "The {alpha} ledger view"
    And the search reach is "Names"
    When the person searches the data views for "{alpha}"
    Then the search finds nothing
    When the person searches the data views for the name of "ledger"
    Then the answer lists exactly "ledger"
    And the row "ledger" shows the description "The {alpha} ledger view"

  Scenario: Reaching its own descriptions, a data view is found by its description
    Given a data view "ledger" with the description "The {alpha} ledger view"
    And the search reach is "Own"
    When the person searches the data views for "{alpha}"
    Then the answer lists exactly "ledger"

  Scenario: The three ways of matching over a description of one part
    Given a data view "ledger" with the description "{alpha} counts {beta}"
    When the person searches the data views for "counts {beta}" matching "contains"
    Then the answer lists exactly "ledger"
    When the person searches the data views for "{alpha}" matching "startsWith"
    Then the answer lists exactly "ledger"
    When the person searches the data views for "counts {beta}" matching "startsWith"
    Then the search finds nothing
    When the person searches the data views for "{alpha} counts {beta}" matching "exact"
    Then the answer lists exactly "ledger"
    When the person searches the data views for "{alpha} counts" matching "exact"
    Then the search finds nothing

  Scenario: A description of two parts is shown whole, found inside each part and started only by its first
    Given a data view "long" whose description fills its first part from {head} and then reads "{beta} {gamma}"
    When the person searches the data views for "{gamma}" matching "contains"
    Then the answer lists exactly "long"
    And the row "long" shows its whole description
    When the person searches the data views for "{head}" matching "startsWith"
    Then the answer lists exactly "long"
    When the person searches the data views for "{beta}" matching "startsWith"
    Then the search finds nothing
    When the person searches the data views for the first part of "long" matching "exact"
    Then the search finds nothing
    When the person searches the data views for the text across the first boundary of "long"
    Then the search finds nothing

  Scenario: Paging and the total count data views
    Given a data view "first" with the description "A {delta} view"
    And a data view "second" with the display name "A {delta} board"
    And a data view "third" with the description "A third {delta} view"
    When the person searches the data views for "{delta}" taking 2 with the total
    Then the answer holds 2 of a total of 3 and says more follow
    When the person searches the data views for "{delta}" skipping 2 and taking 2 with the total
    Then the answer holds 1 of a total of 3 and says no more follow

  Scenario: A view of a view shows its parent's name
    Given a data view "base" with the description "The {alpha} base"
    And a data view "child" of the view "base" with no description
    When the person searches the data views for the name of "child"
    Then the answer lists exactly "child"
    And the row "child" shows the parent "base"

  Scenario: A changed description is seen by the next search
    Given a data view "ledger" with the description "The {alpha} ledger view"
    When the person searches the data views for "{alpha}"
    Then the answer lists exactly "ledger"
    When the person changes the description of the data view "ledger" to "The {beta} ledger view"
    And the person searches the data views for "{beta}"
    Then the answer lists exactly "ledger"
    When the person searches the data views for "{alpha}"
    Then the search finds nothing

  Scenario: A person of another tenant finds nothing by a description
    Given a data view "ledger" with the description "The {alpha} ledger view"
    When a person of another tenant searches the data views for "{alpha}"
    Then the search finds nothing

  @broken-parts
  Scenario: A description with a part missing fails the page that shows it and is never shown short
    Given the data view whose description the fixture broke
    When the person searches the data views for the name of the broken data view
    Then the answer carries the code Descriptions-91400

  @broken-parts
  Scenario: A broken description on the first row of the next page does not fail the page before it
    Given the data view whose description the fixture broke
    And a data view "before" that sorts before the broken one and is found with it
    When the person searches the data views for the name of the broken data view taking 1 with the total
    Then the answer holds 1 of a total of 2 and says more follow
    And the answer lists exactly "before"

  @broken-parts
  Scenario: A page that shows a child of the broken data view answers
    Given the data view whose description the fixture broke
    And the child of the broken data view, made before it was broken
    When the person searches the data views for the name of the child of the broken data view
    Then the answer status is 200
    And the child of the broken data view is listed with its parent
