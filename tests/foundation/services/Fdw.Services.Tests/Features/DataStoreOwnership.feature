@FDW-8980 @P0 @Workspaces
Feature: One rule for who owns a data store
  A data store is placed in a workspace as owned when it is made, and a finished one is promoted into another workspace by moving that link. Every write of
  an Owns link asks the resource kind first (FDW-8980): placement, re-owning and attaching as owned refuse a kind that states it cannot be owned, each with
  a code of its own, and write nothing in its place. Archiving the workspace that owns a data store leaves the store's link, as the data store kind states.

  Scenario: A new data store is placed as owned by the default workspace
    When a "DataStore" is placed
    Then the placement succeeds
    And one Owns link of the kind "DataStore" is written under the default workspace

  Scenario: A data store is re-owned by moving its Owns link
    When a "DataStore" is re-owned by another workspace
    Then the placement succeeds
    And the Owns link is retired and one Owns link of the kind "DataStore" is written

  Scenario: A kind that states it cannot be owned is not placed
    When a "TestUnowned" is placed
    Then the placement is refused with the code "PlacementKindNotOwnable"
    And nothing is written

  Scenario: A kind that states it cannot be owned is not re-owned
    When a "TestUnowned" is re-owned by another workspace
    Then the placement is refused with the code "PlacementKindNotOwnable"
    And nothing is written

  Scenario: A kind that states it cannot be owned is refused when attached as owned
    When a "TestUnowned" is attached to a workspace as "Owns"
    Then the attach is refused with the code "WorkspaceResourceKindNotOwnable"

  Scenario: A kind that states it cannot be owned is not refused for that when attached as used
    When a "TestUnowned" is attached to a workspace as "Uses"
    Then the attach is refused with the workspace read's own failure, past the ownership check

  Scenario: Archiving the workspace that owns a data store leaves the store's link
    Given a workspace that owns a "DataStore" and uses a "DataStore"
    When the workspace's owned resources are released on archive
    Then no resource is released
