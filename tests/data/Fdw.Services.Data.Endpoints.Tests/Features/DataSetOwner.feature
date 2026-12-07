@FDW-8784
Feature: A data set answers who owns it as a kind and an id
  Every kind of data set (Simple, Compound, Federated, Graph) stores its owner as a kind, User, Workspace or Organization, and the owner's id. The list, the detail
  and the graph read answer it in that shape; OwnerUserId and OwnerWorkspaceId stay and answer the same owner when its kind is User or Workspace. A data set with
  no owner answers none, and a rule still takes no User as its owner.

  Scenario Outline: Each kind of data set answers the owner it stores
    Given a <implementation> data set owned by a <kind>
    When the data set is listed and read in detail
    Then the list and the detail answer the owner as that kind and id
    And the user owner is <user> and the workspace owner is <workspace>

    Examples:
      | implementation | kind         | user    | workspace |
      | Simple         | User         | stated  | none      |
      | Simple         | Workspace    | none    | stated    |
      | Compound       | Organization | none    | none      |
      | Compound       | User         | stated  | none      |
      | Federated      | Workspace    | none    | stated    |
      | Federated      | Organization | none    | none      |
      | Graph          | User         | stated  | none      |
      | Graph          | Workspace    | none    | stated    |
      | Graph          | Organization | none    | none      |

  Scenario Outline: A data set with no owner answers none
    Given a <implementation> data set with no owner
    When the data set is listed and read in detail
    Then the list and the detail answer no owner

    Examples:
      | implementation |
      | Simple         |
      | Compound       |
      | Federated      |
      | Graph          |

  Scenario: The graph read answers the owner
    Given a Graph data set owned by a Workspace
    When the graph of the data set is read
    Then the graph read answers the owner as that kind and id

  Scenario Outline: Moving a data set to another kind keeps its owner
    Given a Simple data set owned by a <kind>
    When the data set moves to the <target> kind
    Then the moved data set stores the same owner and the same user owner

    Examples:
      | kind         | target    |
      | User         | Compound  |
      | Workspace    | Federated |
      | Organization | Compound  |

  Scenario: A variation answers its own owner in the same shape
    Given a Scoped variation of a workspace and a data view of a user
    When the variations are read in detail
    Then the Scoped variation answers a Workspace owner and the data view a User owner

  Scenario: Naming a new owner of another kind clears the user owner
    Given a Graph data set owned by a User
    When its owner is stated as a Workspace
    Then the data set stores the Workspace and no user owner

  Scenario: A rule's owner kinds do not include the user
    When the option tree is read
    Then the owner kinds a rule may have are Organization and Workspace
