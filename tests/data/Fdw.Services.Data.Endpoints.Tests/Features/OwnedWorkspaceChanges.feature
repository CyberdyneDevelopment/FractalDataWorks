@FDW-8121
Feature: Changes of a workspace that owns data
  A path or a container of a shared data store that a workspace owns is changed from outside the workspace only as the setting
  DataStoreOwnerNonMemberWrite allows, whichever way the change is made: releasing it, or giving someone a member's standing over it.

  Background:
    Given a workspace that owns a container of a shared data store

  Scenario Outline: Someone outside the workspace releases what it owns, or gives standing in it
    Given the setting for changes by non-members is "<setting>"
    When a tenant administrator outside the workspace <change>
    Then the change is <outcome>
    And the record is "<record>"

    Examples:
      | change                            | setting | outcome | record                                 |
      | detaches the container            | Record  | made    | DataStoreNonMemberWriteRelease         |
      | closes the workspace              | Record  | made    | DataStoreNonMemberWriteRelease         |
      | deletes the workspace             | Record  | made    | DataStoreNonMemberWriteRelease         |
      | adds a member                     | Record  | made    | WorkspaceNonMemberGrantMemberAdd       |
      | adds a viewer                     | Record  | made    | WorkspaceNonMemberGrantMemberAdd       |
      | raises a member's role            | Record  | made    | WorkspaceNonMemberGrantRoleRaise       |
      | approves a request to join        | Record  | made    | WorkspaceNonMemberGrantRequestApprove  |
      | opens joining without an approval | Record  | made    | WorkspaceNonMemberGrantAutoApproveOpen |
      | detaches the container            | Allow   | made    | none                                   |
      | closes the workspace              | Allow   | made    | none                                   |
      | deletes the workspace             | Allow   | made    | none                                   |
      | adds a member                     | Allow   | made    | none                                   |
      | adds a viewer                     | Allow   | made    | none                                   |
      | raises a member's role            | Allow   | made    | none                                   |
      | approves a request to join        | Allow   | made    | none                                   |
      | opens joining without an approval | Allow   | made    | none                                   |
      | detaches the container            | Refuse  | refused | none                                   |
      | closes the workspace              | Refuse  | refused | none                                   |
      | deletes the workspace             | Refuse  | refused | none                                   |
      | adds a member                     | Refuse  | refused | none                                   |
      | adds a viewer                     | Refuse  | refused | none                                   |
      | raises a member's role            | Refuse  | refused | none                                   |
      | approves a request to join        | Refuse  | refused | none                                   |
      | opens joining without an approval | Refuse  | refused | none                                   |

  Scenario Outline: The platform administrator's override passes where the setting refuses, and is recorded
    Given the setting for changes by non-members is "Refuse"
    When a platform administrator outside the workspace <change>
    Then the change is made
    And the record is "<record>"

    Examples:
      | change                            | record                                     |
      | detaches the container            | DataStoreOwnerOverrideRelease              |
      | closes the workspace              | DataStoreOwnerOverrideRelease              |
      | deletes the workspace             | DataStoreOwnerOverrideRelease              |
      | adds a member                     | WorkspaceOwnerOverrideGrantMemberAdd       |
      | adds a viewer                     | WorkspaceOwnerOverrideGrantMemberAdd       |
      | raises a member's role            | WorkspaceOwnerOverrideGrantRoleRaise       |
      | approves a request to join        | WorkspaceOwnerOverrideGrantRequestApprove  |
      | opens joining without an approval | WorkspaceOwnerOverrideGrantAutoApproveOpen |

  Scenario Outline: A member of the workspace makes the change, whatever the setting says, and nothing records it
    Given the setting for changes by non-members is "Refuse"
    When a member of the workspace <change>
    Then the change is made
    And the record is "none"

    Examples:
      | change                            |
      | detaches the container            |
      | closes the workspace              |
      | deletes the workspace             |
      | adds a member                     |
      | adds a viewer                     |
      | raises a member's role            |
      | approves a request to join        |
      | opens joining without an approval |

  Scenario Outline: A setting that cannot be read fails the change and changes nothing
    Given the setting for changes by non-members cannot be read
    When a tenant administrator outside the workspace <change>
    Then the change is refused
    And the record is "none"

    Examples:
      | change                            |
      | detaches the container            |
      | closes the workspace              |
      | deletes the workspace             |
      | adds a member                     |
      | adds a viewer                     |
      | raises a member's role            |
      | approves a request to join        |
      | opens joining without an approval |

  Scenario: A delete releases what the workspace owns in the delete's own write
    Given the setting for changes by non-members is "Record"
    When a tenant administrator outside the workspace deletes the workspace
    Then the only change made is "delete"
    And the record is "DataStoreNonMemberWriteRelease"

  Scenario Outline: A write that fails after the decision releases nothing and gives no standing, and the record says it failed
    Given the setting for changes by non-members is "Record"
    And the write of the change fails
    When a tenant administrator outside the workspace <change>
    Then the change is refused
    And the record is "<record>" marked as failed

    Examples:
      | change                            | record                                 |
      | detaches the container            | DataStoreNonMemberWriteRelease         |
      | closes the workspace              | DataStoreNonMemberWriteRelease         |
      | deletes the workspace             | DataStoreNonMemberWriteRelease         |
      | adds a member                     | WorkspaceNonMemberGrantMemberAdd       |
      | adds a viewer                     | WorkspaceNonMemberGrantMemberAdd       |
      | raises a member's role            | WorkspaceNonMemberGrantRoleRaise       |
      | approves a request to join        | WorkspaceNonMemberGrantRequestApprove  |
      | opens joining without an approval | WorkspaceNonMemberGrantAutoApproveOpen |

  Scenario: A close releases what the workspace owns in the write that closes it
    Given the setting for changes by non-members is "Record"
    When a tenant administrator outside the workspace closes the workspace
    Then the change is made
    And the record is "DataStoreNonMemberWriteRelease"

