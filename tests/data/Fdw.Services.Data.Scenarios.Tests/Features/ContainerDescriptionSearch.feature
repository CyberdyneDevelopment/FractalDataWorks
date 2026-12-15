@FDW-7441 @FDW-8144 @nonparallelizable
Feature: A container list finds a container by its descriptions
  A person who searches containers finds one by its name, by its description and by the descriptions of its fields and keys, in the lists they
  already use: the containers of all data stores, of one data store and of one path. Each list shows a container's description.

  The list of all stores is read under datastore-containers:read and descriptions under datastores:read. A person without datastores:read searches
  names and kinds only, sees no description, and the answer says descriptions were left out.

  A description is stored in parts. A search finds a text inside any one part and misses a text that crosses the boundary between two parts.

  The fixture (Fixture/setup-search-containers.sql) declares three containers in the scenario data store: "SearchOwn" with the description
  "The qfixtureown ledger", "SearchParts" with a description of two parts, and "SearchBare" with none.

  Background:
    Given a person who may read and change data stores
    And the search reach is "Everything"
    And the fixture containers are declared in the data store "fixture"

  Scenario Outline: A container is found by its name, and one with no description keeps its row
    When the person searches the containers of "fixture" for "SearchBare" in the "<list>" list
    Then the answer lists exactly "SearchBare"
    And the row "SearchBare" shows no description

    Examples:
      | list       |
      | all stores |
      | one store  |
      | one path   |

  Scenario Outline: A container is found by its own description, which the list shows
    When the person searches the containers of "fixture" for "qfixtureown" in the "<list>" list
    Then the answer lists exactly "SearchOwn"
    And the row "SearchOwn" shows the description "The qfixtureown ledger"

    Examples:
      | list       |
      | all stores |
      | one store  |
      | one path   |

  Scenario Outline: A container is found by the description of a field or a key it contains
    Given a data store "holder" whose <part> is described as "Holds the {beta} rows"
    When the person searches the containers of "holder" for "{beta}" in the "<list>" list
    Then the answer lists exactly "holder container"

    Examples:
      | part  | list       |
      | field | all stores |
      | field | one store  |
      | field | one path   |
      | key   | all stores |
      | key   | one store  |
      | key   | one path   |

  Scenario Outline: Reaching names only, a description finds nothing and is still shown
    Given the search reach is "Names"
    When the person searches the containers of "fixture" for "qfixtureown" in the "<list>" list
    Then the search finds nothing
    When the person searches the containers of "fixture" for "SearchOwn" in the "<list>" list
    Then the answer lists exactly "SearchOwn"
    And the row "SearchOwn" shows the description "The qfixtureown ledger"

    Examples:
      | list       |
      | all stores |
      | one store  |

  Scenario Outline: Reaching its own descriptions, a container is not found by what it contains
    Given a data store "holder" whose field is described as "Holds the {beta} rows"
    And the search reach is "Own"
    When the person searches the containers of "holder" for "{beta}" in the "<list>" list
    Then the search finds nothing
    When the person searches the containers of "fixture" for "qfixtureown" in the "<list>" list
    Then the answer lists exactly "SearchOwn"

    Examples:
      | list       |
      | all stores |
      | one store  |

  Scenario Outline: The three ways of matching over a description of one part
    When the person searches the containers of "fixture" for "qfixtureown ledger" matching "contains" in the "<list>" list
    Then the answer lists exactly "SearchOwn"
    When the person searches the containers of "fixture" for "The qfixtureown" matching "startsWith" in the "<list>" list
    Then the answer lists exactly "SearchOwn"
    When the person searches the containers of "fixture" for "qfixtureown ledger" matching "startsWith" in the "<list>" list
    Then the search finds nothing
    When the person searches the containers of "fixture" for "The qfixtureown ledger" matching "exact" in the "<list>" list
    Then the answer lists exactly "SearchOwn"
    When the person searches the containers of "fixture" for "The qfixtureown" matching "exact" in the "<list>" list
    Then the search finds nothing

    Examples:
      | list       |
      | all stores |
      | one store  |

  Scenario Outline: A description of two parts is shown whole and found inside a part, never across two
    When the person searches the containers of "fixture" for "qfixturetail" matching "contains" in the "<list>" list
    Then the answer lists exactly "SearchParts"
    And the row "SearchParts" shows the description "qfixturehead filler qfixtureone qfixturetwo qfixturetail"
    When the person searches the containers of "fixture" for "qfixturehead" matching "startsWith" in the "<list>" list
    Then the answer lists exactly "SearchParts"
    When the person searches the containers of "fixture" for "qfixturetwo" matching "startsWith" in the "<list>" list
    Then the search finds nothing
    When the person searches the containers of "fixture" for "qfixturehead filler qfixtureone" matching "exact" in the "<list>" list
    Then the search finds nothing
    When the person searches the containers of "fixture" for "qfixtureone qfixturetwo" matching "contains" in the "<list>" list
    Then the search finds nothing

    Examples:
      | list       |
      | all stores |
      | one store  |

  Scenario Outline: Paging and the total count containers, however many descriptions match
    Given a data store "holder" whose 3 containers each hold a field described as "A {delta} field"
    When the person searches the containers of "holder" for "{delta}" taking 2 with the total in the "<list>" list
    Then the answer holds 2 of a total of 3 and says more follow
    When the person searches the containers of "holder" for "{delta}" skipping 2 and taking 2 with the total in the "<list>" list
    Then the answer holds 1 of a total of 3 and says no more follow

    Examples:
      | list       |
      | all stores |
      | one store  |
      | one path   |

  Scenario: A person who may not read data stores searches names only and is told descriptions were left out
    Given a person who may read the containers of all data stores and not the data stores
    When the person searches the containers of "fixture" for "qfixtureown" in the "all stores" list
    Then the search finds nothing
    And the answer says descriptions were left out
    When the person searches the containers of "fixture" for "SearchOwn" in the "all stores" list
    Then the answer lists exactly "SearchOwn"
    And the row "SearchOwn" shows no description
    And the answer says descriptions were left out

  Scenario: A person who may read both is told nothing was left out
    When the person searches the containers of "fixture" for "qfixtureown" in the "all stores" list
    Then the answer lists exactly "SearchOwn"
    And the answer says nothing was left out

  Scenario: A person who may read data stores and not the list of all containers is refused that list and searches one store
    Given a person who holds datastores:read
    When the person searches the containers of "fixture" for "qfixtureown" in the "all stores" list
    Then the answer status is 403
    When the person searches the containers of "fixture" for "qfixtureown" in the "one store" list
    Then the answer lists exactly "SearchOwn"

  Scenario: A person of another tenant finds nothing by a description
    Given a data store "holder" whose field is described as "Holds the {beta} rows"
    When a person of another tenant searches the containers of all data stores for "{beta}"
    Then the search finds nothing

  @broken-container
  Scenario Outline: A container description with a part missing fails the page that shows it
    Given the fixture broke the description of the container "SearchParts"
    When the person searches the containers of "fixture" for "SearchParts" in the "<list>" list
    Then the answer carries the code Descriptions-91400

    Examples:
      | list       |
      | all stores |
      | one store  |

  @broken-container
  Scenario: A broken description on the first row of the next page does not fail the page before it
    Given the fixture broke the description of the container "SearchParts"
    And a data store "holder" holding a container that sorts before "SearchParts" and is found with it
    When the person searches the containers of "fixture" for "SearchParts" taking 1 with the total in the "all stores" list
    Then the answer holds 1 of a total of 2 and says more follow
    And the answer lists exactly "holder container"

  @broken-container
  Scenario Outline: A page that does not show the broken container answers
    Given the fixture broke the description of the container "SearchParts"
    When the person searches the containers of "fixture" for "SearchOwn" in the "<list>" list
    Then the answer lists exactly "SearchOwn"

    Examples:
      | list       |
      | all stores |
      | one store  |
