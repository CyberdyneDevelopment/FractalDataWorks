@FDW-8880 @P0 @DataIntegrity
Feature: Two containers of one name in different paths of one store
  A data store holds a container by its path and its name. Two paths may each hold a container of one name (the data makes a name unique within a path, not
  within a store), each with fields and keys of its own, and each is built from its own. A lookup that gives only a name and could mean either is refused,
  listing the paths; it is never answered with the first or the last.

  Background:
    Given a data store whose paths hold these containers:
      | path     | container | fields                | key      |
      | spglobal | Reference | Id, Symbol, Name      | Id       |
      | tmp      | Reference | TmpId, Symbol         | TmpId    |

  Scenario Outline: Each container is built with its own fields and its own key
    When the store is built with the paths in the order "<order>"
    Then the build is accepted
    And the container "Reference" in the path "spglobal" has the fields "Id, Symbol, Name" and the key field "Id"
    And the container "Reference" in the path "tmp" has the fields "TmpId, Symbol" and the key field "TmpId"

    Examples:
      | order        |
      | spglobal,tmp |
      | tmp,spglobal |

  Scenario Outline: A foreign key that states the id of the key it references references the container that holds that key
    Given the container "Orders" in the path "sales" has a foreign key to the key of the container "Reference" in the path "tmp"
    When the store is built with the paths in the order "<order>"
    Then the build is accepted
    And the foreign key of "Orders" references the container "Reference" in the path "tmp" by its field "TmpId"
    And the container "Reference" in the path "tmp" is referenced by "Orders"
    And the container "Reference" in the path "spglobal" is referenced by nothing

    Examples:
      | order              |
      | spglobal,tmp,sales |
      | sales,tmp,spglobal |

  Scenario: A foreign key that names only a container two paths hold is refused with the paths
    Given the container "Orders" in the path "sales" has a foreign key that names only the container "Reference"
    When the store is built with the paths in the order "spglobal,tmp,sales"
    Then the build is refused
    And the refusal lists the paths "spglobal, tmp"

  Scenario: A foreign key that names only a container one path holds still references it
    Given the container "Orders" in the path "sales" has a foreign key that names only the container "Customer" held in the path "sales"
    When the store is built with the paths in the order "spglobal,tmp,sales"
    Then the build is accepted
    And the foreign key of "Orders" references the container "Customer" in the path "sales" by its field "Id"

  Scenario: A slice that names the container reads each of the two with its own fields
    When the store is built as a slice of "Reference" with the paths in the order "tmp,spglobal"
    Then the build is accepted
    And the container "Reference" in the path "spglobal" has the fields "Id, Symbol, Name" and the key field "Id"
    And the container "Reference" in the path "tmp" has the fields "TmpId, Symbol" and the key field "TmpId"
