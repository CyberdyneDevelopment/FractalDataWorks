@FDW-8979 @FDW-8973 @Documents
Feature: A document can be linked to a path or a container of a data store
  A path and a container are children of a data store with no domain of their own, so the store provider is asked, as the caller, whether a current store holds one, and the item is
  there only when a store that holds it is in the organization's tenant.

  Scenario Outline: A path or a container a store of the organization's tenant holds is there
    Given a store "S1" of the organization's tenant that holds the path "P1" with the container "C1"
    When the link target "<kind>" "<item>" is checked
    Then the target is there

    Examples:
      | kind          | item |
      | DataPath      | P1   |
      | DataContainer | C1   |

  Scenario: A container no store holds is not there
    Given a store "S1" of the organization's tenant that holds the path "P1" with the container "C1"
    When the link target "DataContainer" "C9" is checked
    Then the target is not there

  Scenario: A container only a store of another tenant holds is not there
    Given a store "S2" of another tenant that holds the path "P2" with the container "C2"
    When the link target "DataContainer" "C2" is checked
    Then the target is not there

  Scenario: A read of the stores that fails is passed up unchanged
    Given the read of the stores fails
    When the link target "DataPath" "P1" is checked
    Then the check fails with the stores' own failure

  Scenario: The kinds the source answers are the path and the container
    Then the source answers the kinds "DataPath, DataContainer" in any order
