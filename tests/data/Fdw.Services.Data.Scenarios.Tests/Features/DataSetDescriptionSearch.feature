@FDW-7441 @FDW-8143 @nonparallelizable
Feature: A data set list finds a data set by its descriptions
  A person who searches the data sets finds one by its names, by its description and by the descriptions of what it contains, in the list they
  already use. A server setting says how far the search reaches.

  A description is stored in parts. A search finds a text inside any one part and misses a text that crosses the boundary between two parts.

  Words in braces, such as {alpha}, stand for a text no other data set holds, made for the scenario that uses it.

  Background:
    Given a person who may read and change data sets
    And the search reach is "Everything"

  Scenario: A data set is found by its name
    Given a data set "plain" with no description
    When the person searches the data sets for the name of "plain"
    Then the search finds exactly "plain"
    And the found data set "plain" shows no description

  Scenario: A data set is found by its own description, which the list shows
    Given a data set "ledger" with the description "The {alpha} ledger of premiums"
    When the person searches the data sets for "{alpha}"
    Then the search finds exactly "ledger"
    And the found data set "ledger" shows the description "The {alpha} ledger of premiums"

  Scenario: A data set is found by the description of a field it contains
    Given a data set "fields" whose field is described as "Counts the {beta} orders"
    When the person searches the data sets for "{beta}"
    Then the search finds exactly "fields"

  Scenario: A data set is found by the description of a sample it contains
    Given a data set "samples" with no description
    And "samples" has a sample described as "Three {gamma} rows"
    When the person searches the data sets for "{gamma}"
    Then the search finds exactly "samples"

  Scenario: Reaching names only, a description finds nothing
    Given a data set "ledger" with the description "The {alpha} ledger"
    And the search reach is "Names"
    When the person searches the data sets for "{alpha}"
    Then the search finds nothing
    When the person searches the data sets for the name of "ledger"
    Then the search finds exactly "ledger"

  Scenario: Reaching its own descriptions, a data set is not found by what it contains
    Given a data set "ledger" with the description "The {alpha} ledger"
    And a data set "fields" whose field is described as "Counts the {beta} orders"
    And the search reach is "Own"
    When the person searches the data sets for "{alpha}"
    Then the search finds exactly "ledger"
    When the person searches the data sets for "{beta}"
    Then the search finds nothing

  Scenario: The three ways of matching over a description of one part
    Given a data set "ledger" with the description "{alpha} counts {beta}"
    When the person searches the data sets for "counts {beta}" matching "contains"
    Then the search finds exactly "ledger"
    When the person searches the data sets for "{alpha}" matching "startsWith"
    Then the search finds exactly "ledger"
    When the person searches the data sets for "counts {beta}" matching "startsWith"
    Then the search finds nothing
    When the person searches the data sets for "{alpha} counts {beta}" matching "exact"
    Then the search finds exactly "ledger"
    When the person searches the data sets for "{alpha} counts" matching "exact"
    Then the search finds nothing

  Scenario: A description of two parts saved through the route is shown whole and found in its second part
    Given a data set "long" whose description fills its first part from {head} and then reads "{beta} {gamma}"
    When the person searches the data sets for "{gamma}" matching "contains"
    Then the search finds exactly "long"
    And the found data set "long" shows its whole description

  # The scenarios below read a description Fixture/setup-list-two-parts.sql split, so the run knows exactly what each part holds.
  @two-parts-fixture
  Scenario: A description of two parts is shown whole and found inside each part
    Given the data set "long" whose description the fixture stored in two parts
    When the person searches the data sets for the second part of "long" matching "contains"
    Then the search finds exactly "long"
    And the found data set "long" shows its whole description
    When the person searches the data sets for the first part of "long" matching "contains"
    Then the search finds exactly "long"

  @two-parts-fixture
  Scenario: Starting with matches the start of the first part only
    Given the data set "long" whose description the fixture stored in two parts
    When the person searches the data sets for the first part of "long" matching "startsWith"
    Then the search finds exactly "long"
    When the person searches the data sets for the second part of "long" matching "startsWith"
    Then the search finds nothing

  @two-parts-fixture
  Scenario: Exact does not match the first part of a longer description
    Given the data set "long" whose description the fixture stored in two parts
    When the person searches the data sets for the first part of "long" matching "exact"
    Then the search finds nothing

  @two-parts-fixture
  Scenario: A text that crosses the boundary between two parts is not found
    Given the data set "long" whose description the fixture stored in two parts
    When the person searches the data sets for the text across the first boundary of "long"
    Then the search finds nothing

  Scenario: Paging and the total count data sets, however many descriptions match
    Given a data set "first" with the description "A {delta} set"
    And a data set "second" with the description "Another {delta} set"
    And "second" has a sample described as "More {delta} rows"
    And a data set "third" whose field is described as "A {delta} field"
    When the person searches the data sets for "{delta}" taking 2 with the total
    Then the answer holds 2 data sets of a total of 3 and says more follow
    When the person searches the data sets for "{delta}" skipping 2 and taking 2 with the total
    Then the answer holds 1 data sets of a total of 3 and says no more follow

  Scenario: A changed description is seen by the next search
    Given a data set "ledger" with the description "The {alpha} ledger"
    When the person searches the data sets for "{alpha}"
    Then the search finds exactly "ledger"
    When the person changes the description of "ledger" to "The {beta} ledger"
    And the person searches the data sets for "{beta}"
    Then the search finds exactly "ledger"
    When the person searches the data sets for "{alpha}"
    Then the search finds nothing

  Scenario: A person of another tenant finds nothing by a description
    Given a data set "ledger" with the description "The {alpha} ledger"
    When a person of another tenant searches the data sets for "{alpha}"
    Then the search finds nothing

  @broken-parts
  Scenario: A description with a part missing fails the list and is never shown short
    Given the data set whose description the fixture broke
    When the person searches the data sets for the name of the broken data set
    Then the answer carries the code Descriptions-91400
