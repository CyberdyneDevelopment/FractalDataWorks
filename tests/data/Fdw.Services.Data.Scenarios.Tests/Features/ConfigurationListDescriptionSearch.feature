@FDW-7441 @FDW-8146 @nonparallelizable
Feature: The connection, evaluation, transformation and workspace lists find a thing by its description
  A person who searches one of these lists finds a thing by its name and by its description, in one request. A server setting says how far the search
  reaches. None of the four holds anything with a description of its own, so reaching its own descriptions and reaching everything find the same.

  A description is stored in parts. A search finds a text inside any one part and misses a text that crosses the boundary between two parts.

  Words in braces, such as {alpha}, stand for a text nothing else holds, made for the scenario that uses it.

  Background:
    Given a person who may read and change the configuration lists
    And the search reach is "Everything"

  Scenario Outline: A thing with no description is found by its name and keeps its row
    Given the <kind> "plain" with no description
    When the person searches the <kind> list for the name of "plain"
    Then the list answers exactly "plain"
    And the configuration list shows "plain" with no description

    Examples:
      | kind           |
      | connection     |
      | evaluation     |
      | transformation |
      | workspace      |

  Scenario Outline: A thing is found by its description, which the list shows
    Given the <kind> "ledger" described as "The {alpha} ledger of premiums"
    When the person searches the <kind> list for "{alpha}"
    Then the list answers exactly "ledger"
    And the configuration list shows "ledger" with the description "The {alpha} ledger of premiums"

    Examples:
      | kind           |
      | evaluation     |
      | transformation |
      | workspace      |

  Scenario: A connection is found by its description, which the connection list does not show
    Given the connection "warehouse" described as "The {alpha} warehouse"
    When the person searches the connection list for "{alpha}"
    Then the list answers exactly "warehouse"
    And the configuration list shows "warehouse" with no description

  Scenario Outline: The search reach decides whether a description finds anything
    Given the <kind> "ledger" described as "The {alpha} ledger"
    And the search reach is "Names"
    When the person searches the <kind> list for "{alpha}"
    Then the list answers nothing
    When the person searches the <kind> list for the name of "ledger"
    Then the list answers exactly "ledger"
    Given the search reach is "Own"
    When the person searches the <kind> list for "{alpha}"
    Then the list answers exactly "ledger"

    Examples:
      | kind           |
      | connection     |
      | evaluation     |
      | transformation |
      | workspace      |

  Scenario Outline: The three ways of matching over a description of one part
    Given the <kind> "ledger" described as "{alpha} counts {beta}"
    When the person searches the <kind> list for "counts {beta}" matching "contains"
    Then the list answers exactly "ledger"
    When the person searches the <kind> list for "{alpha}" matching "startsWith"
    Then the list answers exactly "ledger"
    When the person searches the <kind> list for "counts {beta}" matching "startsWith"
    Then the list answers nothing
    When the person searches the <kind> list for "{alpha} counts {beta}" matching "exact"
    Then the list answers exactly "ledger"
    When the person searches the <kind> list for "{alpha} counts" matching "exact"
    Then the list answers nothing

    Examples:
      | kind           |
      | connection     |
      | evaluation     |
      | transformation |
      | workspace      |

  Scenario Outline: A description of two parts is found inside each part, and by its start only in the first
    Given the <kind> "long" whose description fills its first part from {head} and then reads "{beta} {gamma}"
    When the person searches the <kind> list for "{beta}" matching "contains"
    Then the list answers exactly "long"
    When the person searches the <kind> list for "{gamma}" matching "contains"
    Then the list answers exactly "long"
    When the person searches the <kind> list for "{head}" matching "startsWith"
    Then the list answers exactly "long"
    When the person searches the <kind> list for "{beta}" matching "startsWith"
    Then the list answers nothing
    When the person searches the <kind> list for the first part of "long" matching "exact"
    Then the list answers nothing
    When the person searches the <kind> list for the text across the first boundary of "long"
    Then the list answers nothing

    Examples:
      | kind           |
      | connection     |
      | evaluation     |
      | transformation |
      | workspace      |

  Scenario Outline: Paging and the total count things
    Given the <kind> "first" described as "A {delta} one"
    And the <kind> "second" described as "Another {delta} one"
    And the <kind> "third" described as "A third {delta} one"
    When the person searches the <kind> list for "{delta}" taking 2 with the total
    Then the list answers 2 of a total of 3 and says more follow
    When the person searches the <kind> list for "{delta}" skipping 2 and taking 2 with the total
    Then the list answers 1 of a total of 3 and says no more follow

    Examples:
      | kind           |
      | connection     |
      | evaluation     |
      | transformation |
      | workspace      |

  Scenario Outline: A changed description is seen by the next search
    Given the <kind> "ledger" described as "The {alpha} ledger"
    When the person searches the <kind> list for "{alpha}"
    Then the list answers exactly "ledger"
    When the person changes the description of the listed "ledger" to "The {beta} ledger"
    And the person searches the <kind> list for "{beta}"
    Then the list answers exactly "ledger"
    When the person searches the <kind> list for "{alpha}"
    Then the list answers nothing

    Examples:
      | kind           |
      | connection     |
      | evaluation     |
      | transformation |
      | workspace      |

  Scenario Outline: A person of another tenant finds nothing by a description
    Given the <kind> "ledger" described as "The {alpha} ledger"
    When a person of another tenant searches the <kind> list for "{alpha}"
    Then the list answers nothing

    Examples:
      | kind           |
      | connection     |
      | evaluation     |
      | transformation |
      | workspace      |

  Scenario: A person who may not view a workspace does not find it, and the total leaves it out
    Given the workspace "private" described as "The {alpha} plans"
    When a person who holds no permission searches the workspace list for "{alpha}" taking 5 with the total
    Then the list answers 0 of a total of 0 and says no more follow
    When the person searches the workspace list for "{alpha}" taking 5 with the total
    Then the list answers 1 of a total of 1 and says no more follow

  @broken-parts
  Scenario Outline: A description with a part missing fails the list that shows it
    Given the <kind> whose description the fixture broke
    When the person searches the <kind> list for the name of the broken one
    Then the answer carries the code Descriptions-91400

    Examples:
      | kind           |
      | evaluation     |
      | transformation |

  # Known limit of 1.8.1 (FDW-8144, Release-Supervisor's ruling of 23:58 CST 12-06): GET /workspaces answers 500 Workspaces-90005 for a broken description, not Descriptions-91400; the list hides the description refusal under its own code.
  # It came from the outline "A description with a part missing fails the list that shows it" above, as its row 'workspace', and has the outline's steps with that value written in, so that it can carry the tag
  # (a tag on an Examples row is no trait). It goes back into that outline as a row when FDW-8144's fix lands.
  @broken-parts @known-limit-FDW-8144
  Scenario: A description with a part missing fails the list that shows it: workspace
    Given the workspace whose description the fixture broke
    When the person searches the workspace list for the name of the broken one
    Then the answer carries the code Descriptions-91400

  @broken-parts
  Scenario: A broken description does not fail the connection list, and fails the read of the connection
    Given the connection whose description the fixture broke
    When the person searches the connection list for the name of the broken one
    Then the answer status is 200
    When the person reads the broken connection
    Then the answer carries the code Descriptions-91400
