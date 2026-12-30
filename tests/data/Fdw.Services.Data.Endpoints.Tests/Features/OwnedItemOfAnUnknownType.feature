@FDW-10678
Feature: A workspace that owns an item of a type the host does not have
  A package can be removed from a host while a workspace still owns an item of its type. Nobody can then decide who may make a change that touches
  the item, so the change is refused with a conflict that tells what to do. The workspace's owner or a member who manages its items can detach the link.

  Background:
    Given a workspace that owns a container of a shared data store
    And the host does not have the type of the item the workspace owns

  Scenario Outline: A change that touches the item is refused with a conflict
    When the route answers a tenant administrator outside the workspace who <change>
    Then the answer is 409 with the code "Workspaces-41009"
    And the change is refused

    Examples:
      | change                     |
      | adds a member              |
      | raises a member's role     |
      | approves a request to join |
      | detaches the container     |

  Scenario: A member who manages the items detaches the link
    When a member of the workspace detaches the container
    Then the only change made is "detach"
