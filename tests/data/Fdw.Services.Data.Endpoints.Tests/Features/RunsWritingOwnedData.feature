@FDW-8482
Feature: Runs that write data a workspace owns
  A pipeline run that writes a path or a container a workspace owns is judged at the owner's scope when it is admitted, by the decision a change of
  the item asks, as a run asks it: a member writes; anyone else is answered by the setting DataStoreOwnerNonMemberWrite alone, because whether the run's
  roles may write the store was judged when the start was checked. A record states that the run was admitted to write the item.

  Background:
    Given a workspace that owns a container of a shared data store

  Scenario: A member of the owner runs a pipeline that writes the container, and nothing records it
    Given the setting for changes by non-members is "Refuse"
    When a run by a member of the workspace writes "AcmeFeed"
    Then the run is admitted
    And the record is "none"

  Scenario Outline: A non-member is answered by the setting
    Given the setting for changes by non-members is "<setting>"
    When a run by a tenant administrator outside the workspace writes "AcmeFeed"
    Then the run is <outcome>
    And the record is "<record>"

    Examples:
      | setting | outcome  | record                     |
      | Record  | admitted | DataStoreNonMemberWriteRun |
      | Allow   | admitted | none                       |
      | Refuse  | refused  | none                       |

  Scenario: The refusal under Refuse states the setting
    Given the setting for changes by non-members is "Refuse"
    When a run by a tenant administrator outside the workspace writes "AcmeFeed"
    Then the refusal of the run states "DataStoreOwnerNonMemberWrite"
    And the refusal of the run states "Refuse"

  Scenario Outline: A data writer without the permission to write workspaces is answered by the setting alone
    Given the setting for changes by non-members is "<setting>"
    When a run by a data writer outside the workspace writes "AcmeFeed"
    Then the run is <outcome>
    And the record is "<record>"

    Examples:
      | setting | outcome  | record                     |
      | Record  | admitted | DataStoreNonMemberWriteRun |
      | Allow   | admitted | none                       |
      | Refuse  | refused  | none                       |

  Scenario: The platform administrator's override passes where the setting refuses, and is recorded
    Given the setting for changes by non-members is "Refuse"
    When a run by a platform administrator outside the workspace writes "AcmeFeed"
    Then the run is admitted
    And the record is "DataStoreOwnerOverrideRun"

  Scenario: A run that states the path in other letters writes the same container and is judged at its owner's scope
    Given the run states the path in capital letters
    And the setting for changes by non-members is "Refuse"
    When a run by a tenant administrator outside the workspace writes "AcmeFeed"
    Then the run is refused
    And the record is "none"

  Scenario: A container nobody owns is not judged at an owner's scope
    Given nobody owns the container
    And the setting for changes by non-members is "Refuse"
    When a run by a data writer outside the workspace writes "AcmeFeed"
    Then the run is admitted
    And the record is "none"

  Scenario Outline: A table the owned path does not record is the path owner's
    Given the workspace owns the path and not the container
    And the setting for changes by non-members is "<setting>"
    When a run by a tenant administrator outside the workspace writes "NewTable"
    Then the run is <outcome>
    And the record is "<record>"

    Examples:
      | setting | outcome  | record                     |
      | Record  | admitted | DataStoreNonMemberWriteRun |
      | Refuse  | refused  | none                       |

  Scenario: A setting that cannot be read refuses the run
    Given the setting for changes by non-members cannot be read
    When a run by a tenant administrator outside the workspace writes "AcmeFeed"
    Then the run is refused
    And the record is "none"

  Scenario: A record that cannot be kept refuses the run
    Given the record cannot be kept
    And the setting for changes by non-members is "Record"
    When a run by a tenant administrator outside the workspace writes "AcmeFeed"
    Then the run is refused
    And the record is "none"
