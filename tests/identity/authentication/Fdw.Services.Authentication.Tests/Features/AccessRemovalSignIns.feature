@FDW-8406 @P0 @Security
Feature: Removing access ends the sign-ins a user already has
  A token or a session keeps the permissions it was given. So each route that takes access away from a user ends the sign-ins the user
  already has. The checks that answer every request refuse them, and accept the ones the user gets afterwards.

  Background:
    Given the signed-in person "dana", a "Clerk" of the organization
    And the signed-in person "noor", a "Reader" of the organization

  Scenario: Removing a person from an organization ends what they had
    When "dana" is removed from the organization
    Then the request is answered 204
    And the sign-ins "dana" had are refused
    And new sign-ins of "dana" are accepted
    And the sign-ins of "noor" are still accepted

  Scenario: Giving a member another role ends what they had
    When "dana" is given the role "Reader" in the organization
    Then the request is answered 200
    And the sign-ins "dana" had are refused
    And new sign-ins of "dana" are accepted

  Scenario: Adding a person to an organization ends nothing
    Given the signed-in person "sam", who is not in the organization
    When "sam" is given the role "Reader" in the organization
    Then the request is answered 200
    And the sign-ins of "sam" are still accepted

  Scenario: Changing a role's permissions ends what its holders had
    When the permissions of the organization role "Clerk" are changed
    Then the request is answered 200
    And the sign-ins "dana" had are refused
    And the sign-ins of "noor" are still accepted

  Scenario: A removal sent again ends the sign-ins the first one could not
    Given sign-ins cannot be ended
    When "dana" is removed from the organization
    Then the request is answered 500
    And the sign-ins of "dana" are still accepted
    Given sign-ins can be ended again
    When "dana" is removed from the organization
    Then the request is answered 404
    And the sign-ins "dana" had are refused

  Scenario: Deleting a user ends what they had
    When the user "dana" is deleted
    Then the request is answered 204
    And the sign-ins "dana" had are refused
    And the sign-ins of "noor" are still accepted

  Scenario: A user is not deleted when their sign-ins cannot be ended
    Given sign-ins cannot be ended
    When the user "dana" is deleted
    Then the request is answered 500
    And the user "dana" is still there

  Scenario: Disabling a user ends what they had, when the request is sent again too
    Given sign-ins cannot be ended
    When the user "dana" is disabled
    Then the request is answered 500
    Given sign-ins can be ended again
    When the user "dana" is disabled
    Then the request is answered 204
    And the sign-ins "dana" had are refused

  Scenario: Removing a password login ends what the user had
    When the password login of "dana" is removed
    Then the request is answered 204
    And the sign-ins "dana" had are refused

  Scenario: Removing an external identity ends what the user had
    When an external identity of "dana" is removed
    Then the request is answered 204
    And the sign-ins "dana" had are refused

  Scenario: A host without the audit still disables a user and ends what they had
    Given the host registers no administrative audit
    When the user "dana" is disabled
    Then the request is answered 204
    And the sign-ins "dana" had are refused

  Scenario: A host without the audit still deletes a user
    Given the host registers no administrative audit
    When the user "dana" is deleted
    Then the request is answered 204
    And the sign-ins "dana" had are refused

  Scenario: Deactivating a tenant ends what its members had
    When the tenant of "dana" is deactivated
    Then the request is answered 200
    And the sign-ins "dana" had are refused
    And the sign-ins of "noor" are still accepted

  Scenario: A tenant deactivation sent again ends the sign-ins the first one could not
    Given sign-ins cannot be ended
    When the tenant of "dana" is deactivated
    Then the request is answered 500
    Given sign-ins can be ended again
    When the tenant of "dana" is deactivated
    Then the request is answered 200
    And the sign-ins "dana" had are refused

  Scenario: Deleting a tenant ends what its members had
    When the tenant of "dana" is deleted
    Then the request is answered 204
    And the sign-ins "dana" had are refused

  Scenario: Deactivating an organization ends what its people had
    When the organization is deactivated
    Then the request is answered 200
    And the sign-ins "dana" had are refused
    And the sign-ins "noor" had are refused
