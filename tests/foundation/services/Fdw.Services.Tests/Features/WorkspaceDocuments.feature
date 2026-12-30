@FDW-8981 @P0 @Workspaces
Feature: Workspace documents
  A workspace holds documents (FDW-8981): the file goes to the organization's file store and its record, media row and links go to the organization's
  document record layer, each write at the revision the one before returned. The definitions the record is saved under are judged before any byte is stored,
  the size limit is the option's, a conflict is passed up and never retried, and a failed upload is undone.

  Background:
    Given a workspace "Quakes" in an organization with both document stores assigned and the document definitions in force

  Scenario: A file is uploaded and read back
    When "report.pdf" is uploaded with the content "hello quakes"
    Then the upload succeeds
    And the workspace lists the document "report.pdf" of 12 bytes
    And the listed content hash is the SHA-256 of "hello quakes"
    And reading the document's content returns "hello quakes"
    And the file is stored under the workspace's id and the document's id
    And the record, the media row and the workspace link are written in that order, each at the revision the write before returned

  Scenario: A document about a data set is listed by that subject
    Given a data set the organization knows
    When "levels.pdf" is uploaded about that data set
    And "other.pdf" is uploaded with no subject
    Then listing by that data set shows only "levels.pdf"
    And listing by another data set shows nothing
    And the workspace's document count is 2

  Scenario: A subject that is not there is refused before any byte is stored
    When "ghost.pdf" is uploaded about a data set nobody knows
    Then the upload is refused with the code "DocumentLinkTargetNotFound"
    And no file is stored and nothing is written

  Scenario: Documents of several workspaces are listed as one list, newest upload first
    Given a second workspace "Tremors" in the same organization
    When "first.pdf" is uploaded to "Quakes"
    And "second.pdf" is uploaded to "Tremors"
    And "third.pdf" is uploaded to "Quakes"
    Then listing both workspaces reads "third.pdf, second.pdf, first.pdf"

  @FDW-10692
  Scenario: The documents of a default workspace are listed
    Given the default workspace "AFC" of the organization, whose id the database made
    When "report.pdf" is uploaded to "AFC"
    Then the upload succeeds
    And the documents of "AFC" are "report.pdf"

  Scenario: A subject narrows a list across workspaces and the order holds
    Given a second workspace "Tremors" in the same organization
    And a data set the organization knows
    When "first.pdf" is uploaded to "Quakes" about that data set
    And "second.pdf" is uploaded to "Tremors"
    And "third.pdf" is uploaded to "Tremors" about that data set
    Then listing both workspaces by that data set reads "third.pdf, first.pdf"

  Scenario: A range that names neither a start nor a length is refused
    Then a range with no start and no length over a file of 10 bytes is refused with the code "WorkspaceDocumentInvalid"

  Scenario: A range that counts from the end reads the last bytes
    Then the last 4 bytes of a file of 10 bytes are read from offset 6 for 4 bytes

  Scenario: A range that starts past the end of the file is refused
    Then a range starting at 10 over a file of 10 bytes is refused with the code "WorkspaceDocumentInvalid"

  Scenario: A deleted document loses its file and its record is retired
    Given "old.pdf" was uploaded
    When it is deleted
    Then its file is removed from the store
    And its record is in the removed stage
    And the workspace lists no documents
    And reading its content is refused with the code "DocumentRecordNotFound"

  Scenario: A document the workspace does not hold is not found
    When a document that was never uploaded is deleted
    Then the delete is refused with the code "DocumentRecordNotFound"

  Scenario: A file over the limit is refused
    Given the largest file is 10 bytes
    When "big.pdf" is uploaded with the content "twelve bytes"
    Then the upload is refused with the code "DocumentTooLarge"
    And no file is stored and nothing is written

  Scenario: No limit is stated
    Given no largest file is stated
    When "big.pdf" is uploaded with a content of 5000 bytes
    Then the upload succeeds

  Scenario: A document type no level defines is refused
    Given no level defines the document type
    When "report.pdf" is uploaded with the content "hello quakes"
    Then the upload is refused with the code "DocumentDefinitionNotConfigured"
    And no file is stored and nothing is written

  Scenario: A workflow stage no level defines is refused
    Given no level defines the workflow stage
    When "report.pdf" is uploaded with the content "hello quakes"
    Then the upload is refused with the code "DocumentDefinitionNotConfigured"
    And no file is stored and nothing is written

  Scenario: A link kind no level defines is refused
    Given no level defines the link kind
    When "report.pdf" is uploaded with the content "hello quakes"
    Then the upload is refused with the code "DocumentDefinitionNotConfigured"
    And no file is stored and nothing is written

  Scenario: An organization with no document records store assigned is refused by the store's own failure
    Given the organization has no document records store assigned
    When "report.pdf" is uploaded with the content "hello quakes"
    Then the upload is refused with the code "DocumentRecordNotFound"
    And no file is stored and nothing is written

  Scenario: A stage of another document type is not a stage of this one
    Given the removed stage belongs to another document type
    When "report.pdf" is uploaded with the content "hello quakes"
    Then the upload is refused with the code "DocumentDefinitionNotConfigured"
    And no file is stored and nothing is written

  Scenario: An organization with no file store assigned is refused by the store's own failure
    Given the organization has no file store assigned
    When "report.pdf" is uploaded with the content "hello quakes"
    Then the upload is refused with the code "DocumentRecordNotFound"
    And no document record is written

  Scenario: A workspace with no tenant is refused
    Given the workspace states no tenant
    When "report.pdf" is uploaded with the content "hello quakes"
    Then the upload is refused with the code "WorkspaceDocumentTenantUnknown"
    And no file is stored and nothing is written

  Scenario: A revision conflict is passed up, not retried, and the upload is undone
    Given another writer moves the organization's revision after it was read
    When "report.pdf" is uploaded with the content "hello quakes"
    Then the upload is refused with the code "DocumentRevisionConflict"
    And the record store was asked to save once
    And the stored file was removed again
    And no document record is written

  Scenario Outline: The routes' access follows the caller's standing in the workspace
    Given the caller is a "<role>" of a private workspace
    Then asking to write its documents is <write>
    And asking to read its documents is <read>

    Examples:
      | role        | write   | read    |
      | Contributor | allowed | allowed |
      | Consumer    | refused | allowed |
      | Observer    | refused | refused |

  Scenario: A caller who cannot view the workspace is told it is not there
    Given the caller is no member of a private workspace
    Then asking to write its documents is answered as an absent workspace
    And asking to read its documents is answered as an absent workspace
