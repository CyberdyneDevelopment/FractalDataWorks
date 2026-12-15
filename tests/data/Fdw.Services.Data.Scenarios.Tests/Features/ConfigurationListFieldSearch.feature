@FDW-7441 @FDW-8168 @nonparallelizable
Feature: The workspace list finds a workspace by its display name and purpose, and the connection list a connection by its environment
  A workspace's display name and purpose are kept beside the workspace, not on its own row, and a connection's environment on its row. A search of the
  list finds a thing by these fields too, in the one query that reads the page, as ?match= says. They are searched as names: the search reach does not
  limit them.

  Words in braces, such as {alpha}, stand for a text nothing else holds, made for the scenario that uses it.

  Background:
    Given a person who may read and change the configuration lists
    And the search reach is "Everything"

  Scenario: A workspace is found by its display name
    Given the workspace "atlas" with the display name "The {alpha} atlas"
    When the person searches the workspace list for "{alpha}"
    Then the list answers exactly "atlas"

  Scenario: A workspace is found by its purpose
    Given the workspace "atlas" with the purpose "Tracks the {beta} claims"
    When the person searches the workspace list for "{beta}"
    Then the list answers exactly "atlas"

  Scenario Outline: A display name matches as ?match= says
    Given the workspace "atlas" with the display name "{alpha} {beta}"
    When the person searches the workspace list for "<text>" matching "<match>"
    Then the list answers <answer>

    Examples:
      | text            | match      | answer           |
      | {alpha} {beta}  | exact      | exactly "atlas"  |
      | {alpha}         | exact      | nothing          |
      | {alpha}         | startsWith | exactly "atlas"  |
      | {beta}          | startsWith | nothing          |
      | {beta}          | contains   | exactly "atlas"  |

  Scenario: A display name is searched as a name, whatever the search reach
    Given the workspace "atlas" with the display name "The {alpha} atlas"
    And the search reach is "Names"
    When the person searches the workspace list for "{alpha}"
    Then the list answers exactly "atlas"

  Scenario: A person who may not view a workspace does not find it by its display name, and the total leaves it out
    Given the workspace "private" with the display name "The {alpha} plans"
    When a person who holds no permission searches the workspace list for "{alpha}" taking 5 with the total
    Then the list answers 0 of a total of 0 and says no more follow
    When the person searches the workspace list for "{alpha}" taking 5 with the total
    Then the list answers 1 of a total of 1 and says no more follow

  Scenario: A page of workspaces found by display name counts workspaces
    Given the workspace "first" with the display name "{delta} one"
    And the workspace "second" with the display name "{delta} two"
    And the workspace "third" with the display name "{delta} three"
    When the person searches the workspace list for "{delta}" taking 2 with the total
    Then the list answers 2 of a total of 3 and says more follow
    When the person searches the workspace list for "{delta}" skipping 2 and taking 2 with the total
    Then the list answers 1 of a total of 3 and says no more follow

  Scenario: A workspace found by its display name and its purpose is one workspace
    Given the workspace "atlas" with the display name "{alpha} atlas" and the purpose "Keeps the {alpha} claims"
    When the person searches the workspace list for "{alpha}" taking 5 with the total
    Then the list answers 1 of a total of 1 and says no more follow

  Scenario: A connection keeps the environment it is saved with
    Given the connection "warehouse" in the environment "{gamma}-staging"
    When the person reads the connection "warehouse"
    Then the connection shows the environment "{gamma}-staging"

  Scenario Outline: A connection is found by its environment, as ?match= says
    Given the connection "warehouse" in the environment "{gamma}-staging"
    When the person searches the connection list for "<text>" matching "<match>"
    Then the list answers <answer>

    Examples:
      | text             | match      | answer               |
      | {gamma}-staging  | exact      | exactly "warehouse"  |
      | {gamma}          | startsWith | exactly "warehouse"  |
      | staging          | startsWith | nothing              |
      | {gamma}          | contains   | exactly "warehouse"  |

  Scenario: A connection whose environment changes is found by the new one only
    Given the connection "warehouse" in the environment "{gamma}-staging"
    When the person changes the environment of the connection "warehouse" to "{epsilon}-live"
    And the person searches the connection list for "{epsilon}"
    Then the list answers exactly "warehouse"
    When the person searches the connection list for "{gamma}"
    Then the list answers nothing
