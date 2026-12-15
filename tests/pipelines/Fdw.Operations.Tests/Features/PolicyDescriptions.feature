@FDW-7205 @FDW-9493 @P0 @Descriptions
Feature: A policy's description lives in the descriptions table, under the type Policy
  A policy's description is not a column of its type's table: the policy provider describes the policy in the unit of its save, fills the text once for
  every set of policies it reads, and removes it with the policy. The text is kept under the Id of the domain row and the description type "Policy".

  Scenario: The provider declares the write and read observers and the removal, so every path of the base calls them
    Then the policy provider observes writes and reads and removes references

  # A policy list offers q, so the provider declares what a search looks in: the name, and the descriptions under the type Policy (round 7: SERVICES-21083).
  Scenario: The provider declares its list search over the name and the policy descriptions
    Then the policy provider searches the field "Name" and the descriptions under "Policy"

  Scenario: The Alert type's mapper has no description, so no read selects the column and no save writes it
    Then the mapper of "AlertPolicyConfiguration" has no property "Description"

  Scenario Outline: A saved policy is described under the type Policy with the text it carries, or none
    When the policy "DevFailureAlerts" is saved with the description <text>
    Then it is described under "Policy" with that text

    Examples:
      | text                                                          |
      | "Dev: tells the on-call channel that a pipeline was disabled" |
      | none                                                          |
      | ""                                                            |

  Scenario: A failed description fails the save, so its unit rolls back
    Given describing fails with "language not stated"
    When the policy "DevFailureAlerts" is saved with the description "Dev: tells the on-call channel that a pipeline was disabled"
    Then the save fails with "language not stated"

  Scenario: One fill puts the text on every policy read, and one with none stays empty
    Given the description of "DevFailureAlerts" is "Dev: tells the on-call channel that a pipeline was disabled"
    When the policies "DevFailureAlerts, other" are read
    Then "DevFailureAlerts" carries "Dev: tells the on-call channel that a pipeline was disabled"
    And "other" carries no description

  Scenario: A failed fill fails the read
    Given filling fails with "language not stated"
    When the policies "DevFailureAlerts" are read
    Then the read fails with "language not stated"

  @P1
  Scenario: The read passes the caller's token to the fill
    When the policies "DevFailureAlerts" are read with a cancelled token
    Then the fill was handed that token

  Scenario: Deleting a policy removes its descriptions in every language
    When the references of the policy "DevFailureAlerts" are removed
    Then its descriptions under "Policy" are removed
