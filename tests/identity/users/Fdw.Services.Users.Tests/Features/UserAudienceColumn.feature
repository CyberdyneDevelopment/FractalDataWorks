@FDW-8366 @P0 @Security
Feature: A host that stores users declares their audience
  A host that declares the users table without its AudienceTenantId column would read every user as having no audience. It could not tell
  that from a user who has none, so it does not start. A host that does not store users is not asked.

  Scenario: A host that declares the users table without the audience column does not start
    Given a host whose store declares the users table without the audience column
    When the users domain is initialized
    Then the host does not start, with the code "USERS-61004"
    And the reason states the store, the users table and the audience column

  Scenario: A host that declares the users table with the audience column starts
    Given a host whose store declares the users table with the audience column
    When the users domain is initialized
    Then the host starts

  Scenario: A host that declares no users table starts
    Given a host whose store declares no users table
    When the users domain is initialized
    Then the host starts

  Scenario: A host whose store cannot be reached does not start
    Given a host whose store cannot be reached
    When the users domain is initialized
    Then the host does not start

  Scenario: A host whose store is answered with nothing does not start
    Given a host whose store is answered with nothing
    When the users domain is initialized
    Then the host does not start, with the code "USERS-61005"
