@FDW-8785
Feature: A create and an update of a data set take an owner and refuse one that does not resolve
  A create or an update of a data set, whichever kind it is, may state its owner as a kind and an id. The owner is judged before anything is written, so one that
  does not resolve is refused with its own code and the data set is left as it was. A create that states none is owned by the caller; an update that states none
  keeps the owner it has. A variation keeps its owner in columns of its own, so an update that states one for it is refused.

  Scenario: A create that states no owner is owned by the caller
    Given a caller
    When a data set is created stating no owner
    Then the data set is owned by the caller as a User
    And the owner is not checked

  Scenario Outline: A create that states an owner that passes is owned by it
    Given a caller
    And the owner check passes
    When a data set is created stating a <kind> owner
    Then the data set is owned by that <kind>
    And the user owner is <user>

    Examples:
      | kind         | user    |
      | User         | stated  |
      | Workspace    | none    |
      | Organization | none    |

  Scenario: A create that states an owner that does not resolve is refused
    Given a caller
    And the owner check refuses
    When a data set is created stating a Workspace owner
    Then the create is refused with the check's own code

  Scenario Outline: An update that states an owner changes it
    Given a stored Graph data set owned by a User
    And the owner check passes
    When an update states a <kind> owner
    Then the data set is owned by that <kind>
    And the user owner is <user>
    And the check was given the stored owner

    Examples:
      | kind         | user   |
      | Workspace    | none   |
      | Organization | none   |
      | User         | stated |

  Scenario: An update that states no owner keeps the stored one
    Given a stored Graph data set owned by a Workspace
    When an update states no owner
    Then the data set is still owned by that Workspace
    And the owner is not checked

  Scenario: An update that states an owner that does not resolve keeps the stored one
    Given a stored Graph data set owned by a User
    And the owner check refuses
    When an update states a Workspace owner
    Then the update is refused with the check's own code
    And the data set is still owned by that User

  Scenario: An update that states an owner for a variation is refused
    Given a Scoped variation of a workspace
    When an update states a User owner
    Then the update is refused with OwnerNotAccepted
    And the owner is not checked
