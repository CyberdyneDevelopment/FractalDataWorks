@FDW-7441 @FDW-8144 @nonparallelizable
Feature: A data store list finds a data store by its descriptions
  A person who searches the data stores finds one by its name, by its description and by the descriptions of its paths, containers, fields and keys,
  in the list they already use. The server setting DescriptionSearchReach says how far the search reaches.

  A description is stored in parts. A search finds a text inside any one part and misses a text that crosses the boundary between two parts.

  Words in braces, such as {alpha}, stand for a text nothing else holds, made for the scenario that uses it. Words that start with "qfixture" are
  held by the containers the fixture declares in the scenario data store (Fixture/setup-search-containers.sql).

  Background:
    Given a person who may read and change data stores
    And the search reach is "Everything"

  Scenario: A data store is found by its name, and one with no description keeps its row
    Given a data store "plain" with no description
    When the person searches the data stores for the name of "plain"
    Then the answer lists exactly "plain"
    And the row "plain" shows no description

  Scenario: A data store is found by its own description, which the list shows
    Given a data store "ledger" with the description "The {alpha} ledger store"
    When the person searches the data stores for "{alpha}"
    Then the answer lists exactly "ledger"
    And the row "ledger" shows the description "The {alpha} ledger store"

  Scenario Outline: A data store is found by the description of what it contains
    Given a data store "holder" whose <part> is described as "Holds the {beta} rows"
    When the person searches the data stores for "{beta}"
    Then the answer lists exactly "holder"

    Examples:
      | part  |
      | path  |
      | field |
      | key   |

  Scenario: A data store is found by the description of a container it holds
    Given the fixture containers are declared in the data store "fixture"
    When the person searches the data stores for "qfixtureown"
    Then the answer lists exactly "fixture"

  Scenario: Reaching names only, a description finds nothing and is still shown
    Given a data store "ledger" with the description "The {alpha} ledger store"
    And the search reach is "Names"
    When the person searches the data stores for "{alpha}"
    Then the search finds nothing
    When the person searches the data stores for the name of "ledger"
    Then the answer lists exactly "ledger"
    And the row "ledger" shows the description "The {alpha} ledger store"

  Scenario: Reaching its own descriptions, a data store is not found by what it contains
    Given a data store "ledger" with the description "The {alpha} ledger store"
    And a data store "holder" whose field is described as "Holds the {beta} rows"
    And the search reach is "Own"
    When the person searches the data stores for "{alpha}"
    Then the answer lists exactly "ledger"
    When the person searches the data stores for "{beta}"
    Then the search finds nothing

  Scenario: The three ways of matching over a description of one part
    Given a data store "ledger" with the description "{alpha} counts {beta}"
    When the person searches the data stores for "counts {beta}" matching "contains"
    Then the answer lists exactly "ledger"
    When the person searches the data stores for "{alpha}" matching "startsWith"
    Then the answer lists exactly "ledger"
    When the person searches the data stores for "counts {beta}" matching "startsWith"
    Then the search finds nothing
    When the person searches the data stores for "{alpha} counts {beta}" matching "exact"
    Then the answer lists exactly "ledger"
    When the person searches the data stores for "{alpha} counts" matching "exact"
    Then the search finds nothing

  # Two scenarios are left out of this feature, by a ruling of Release-Supervisor (2026-11-30): "A description of two parts is shown whole and found inside each part"
  # and "Only the first part starts a description, and the first part alone is not the whole of it". They make a data store whose description is longer than the
  # part length (4000) through POST /datastores, and the route refuses it: a data store's description is at most 1000 characters, a limit written as a literal in
  # DataStoreConfigurationValidator (IsSafeString(1000)), as the data set routes cap theirs at 500 (FDW-8303; the data store site is on that item). A limit of 1.7.0,
  # stated, not a fault of this story. The container and data view features hold the same two scenarios, and they passed on dev (scen-desc-8144-dev).
  # They return when FDW-8303 lets a data store's description reach two parts. Their text is kept below, and the steps they use are still bound:
  #
  # Scenario: A description of two parts is shown whole and found inside each part
  #   Given a data store "long" whose description fills its first part from {head} and then reads "{beta} {gamma}"
  #   When the person searches the data stores for "{beta}" matching "contains"
  #   Then the answer lists exactly "long"
  #   And the row "long" shows its whole description
  #   When the person searches the data stores for "{gamma}" matching "contains"
  #   Then the answer lists exactly "long"
  #
  # Scenario: Only the first part starts a description, and the first part alone is not the whole of it
  #   Given a data store "long" whose description fills its first part from {head} and then reads "{beta} {gamma}"
  #   When the person searches the data stores for "{head}" matching "startsWith"
  #   Then the answer lists exactly "long"
  #   When the person searches the data stores for "{beta}" matching "startsWith"
  #   Then the search finds nothing
  #   When the person searches the data stores for the first part of "long" matching "exact"
  #   Then the search finds nothing
  #   When the person searches the data stores for the text across the first boundary of "long"
  #   Then the search finds nothing

  Scenario: Paging and the total count data stores, however many descriptions match
    Given a data store "first" with the description "A {delta} store"
    And a data store "second" whose path is described as "A {delta} path"
    And a data store "third" whose field and key are described as "A {delta} part"
    When the person searches the data stores for "{delta}" taking 2 with the total
    Then the answer holds 2 of a total of 3 and says more follow
    When the person searches the data stores for "{delta}" skipping 2 and taking 2 with the total
    Then the answer holds 1 of a total of 3 and says no more follow

  Scenario: The identifiers a request lists narrow the search
    Given a data store "first" with the description "A {delta} store"
    And a data store "second" with the description "Another {delta} store"
    When the person searches the data stores for "{delta}" keeping only "second"
    Then the answer lists exactly "second"

  Scenario: Narrowed to a tag, the search pages and counts only the tagged data stores
    Given a data store "first" with the description "A {delta} store"
    And a data store "second" with the description "Another {delta} store"
    And a data store "third" with the description "A third {delta} store"
    And the data stores "first" and "third" carry one tag
    When the person searches the data stores for "{delta}" with that tag, taking 1 with the total
    Then the answer holds 1 of a total of 2 and says more follow

  Scenario: The total counts only the data stores the list shows
    When the person pages through every data store with the total
    Then the total is the number of data stores the pages list
    And no page lists the data store "PlatformConfiguration"

  Scenario: A changed description is seen by the next search
    Given a data store "ledger" with the description "The {alpha} ledger store"
    When the person searches the data stores for "{alpha}"
    Then the answer lists exactly "ledger"
    When the person changes the description of the data store "ledger" to "The {beta} ledger store"
    And the person searches the data stores for "{beta}"
    Then the answer lists exactly "ledger"
    When the person searches the data stores for "{alpha}"
    Then the search finds nothing

  Scenario: A person of another tenant finds nothing by a description
    Given a data store "ledger" with the description "The {alpha} ledger store"
    And a data store "holder" whose field is described as "Holds the {beta} rows"
    When a person of another tenant searches the data stores for "{alpha}"
    Then the search finds nothing
    When a person of another tenant searches the data stores for "{beta}"
    Then the search finds nothing

  @broken-parts
  Scenario: A description with a part missing fails the page that shows it and is never shown short
    Given the data store whose description the fixture broke
    When the person searches the data stores for the name of the broken data store
    Then the answer carries the code Descriptions-91400

  @broken-parts
  Scenario: A broken description on the first row of the next page does not fail the page before it
    Given the data store whose description the fixture broke
    And a data store "before" that sorts before the broken one and is found with it
    When the person searches the data stores for the name of the broken data store taking 1 with the total
    Then the answer holds 1 of a total of 2 and says more follow
    And the answer lists exactly "before"

  @broken-parts
  Scenario: A page that does not show the broken data store answers
    Given the data store whose description the fixture broke
    And a data store "plain" with no description
    When the person searches the data stores for the name of "plain"
    Then the answer lists exactly "plain"
