@FDW-8504 @P0 @Security
Feature: A role change whose sign-ins cannot be ended says what is stored
  Revoking a role, replacing a role's permissions and deleting a role end the sign-ins of those it affects. When that cannot be done, or the
  change cannot be recorded, the answer says what is stored and whether sending the request again helps, and sending it again does that.

  Background:
    Given the role "Analyst", held by "dana" and "noor"

  Scenario: A revoke whose sign-ins cannot be ended says it is stored and to send it again
    Given sign-ins cannot be ended
    When the role "Analyst" is revoked from "dana"
    Then the role answer is 500 with code "TOKENMANAGER-91207"
    And the role answer says "Role 'Analyst' was removed from the user and is stored, but the user's sign-ins could not be ended, so those keep the role until they expire. Send the same request again to end them."
    And "dana" no longer holds the role
    And the role change "RoleRevoked" is recorded

  Scenario: The same revoke sent again ends the sign-ins
    Given sign-ins cannot be ended
    And the role "Analyst" is revoked from "dana"
    And sign-ins can be ended again
    When the role "Analyst" is revoked from "dana"
    Then the role answer is 204
    And the sign-ins of "dana" are ended

  Scenario: Revoking a role the user does not hold ends the user's sign-ins and records that they were ended
    Given "sam", who holds no role
    When the role "Analyst" is revoked from "sam"
    Then the role answer is 204
    And the sign-ins of "sam" are ended
    And the role change "UserSignInsEnded" is recorded

  Scenario: Sign-ins ended for a user who holds no role, that cannot be recorded, say so
    Given "sam", who holds no role
    And role changes cannot be recorded
    When the role "Analyst" is revoked from "sam"
    Then the role answer is 502 with code "OPERATIONS-72700"
    And the role answer says "The user does not hold role 'Analyst'; the user's sign-ins were ended, but that could not be recorded in the audit. Sending the request again ends them again and records it."
    And the sign-ins of "sam" are ended

  Scenario: Revoking a role the user does not hold, when sign-ins cannot be ended, says to send it again
    Given "sam", who holds no role
    And sign-ins cannot be ended
    When the role "Analyst" is revoked from "sam"
    Then the role answer is 500 with code "TOKENMANAGER-91207"
    And the role answer says "The user does not hold role 'Analyst', but the user's sign-ins could not be ended. Send the same request again to end them."

  Scenario: A revoke that cannot be recorded says it is stored
    Given role changes cannot be recorded
    When the role "Analyst" is revoked from "dana"
    Then the role answer is 502 with code "OPERATIONS-72700"
    And the role answer says "Role 'Analyst' was removed from the user and is stored, but the change could not be recorded in the audit. Sending the request again does not record it."
    And the sign-ins of "dana" are ended

  Scenario: A revoke that can neither end the sign-ins nor be recorded says both
    Given sign-ins cannot be ended
    And role changes cannot be recorded
    When the role "Analyst" is revoked from "dana"
    Then the role answer is 500 with code "TOKENMANAGER-91207"
    And the role answer says "Role 'Analyst' was removed from the user and is stored, but the user's sign-ins could not be ended and the change could not be recorded. Send the same request again to end the sign-ins; it does not record the change."

  Scenario: Permissions replaced whose sign-ins cannot be ended say they are stored and to send it again
    Given sign-ins cannot be ended
    When the permissions of "Analyst" are replaced
    Then the role answer is 500 with code "TOKENMANAGER-91207"
    And the role answer says "The permissions of role 'Analyst' were replaced and are stored, but the sign-ins of some who hold it could not be ended, so those keep the old permissions until they expire. Send the same request again to end them."
    And the role change "RolePermissionsSet" is recorded

  Scenario: The same permissions sent again end every holder's sign-ins
    Given sign-ins cannot be ended
    And the permissions of "Analyst" are replaced
    And sign-ins can be ended again
    When the permissions of "Analyst" are replaced
    Then the role answer is 200
    And the sign-ins of "dana" are ended
    And the sign-ins of "noor" are ended

  Scenario: Permissions replaced that cannot be recorded say to send the request again
    Given role changes cannot be recorded
    When the permissions of "Analyst" are replaced
    Then the role answer is 502 with code "OPERATIONS-72700"
    And the role answer says "The permissions of role 'Analyst' were replaced and are stored, but the change could not be recorded in the audit. Send the same request again to record it."
    And the sign-ins of "dana" are ended

  Scenario: Permissions replaced with sign-ins not ended and no record say both
    Given sign-ins cannot be ended
    And role changes cannot be recorded
    When the permissions of "Analyst" are replaced
    Then the role answer is 500 with code "TOKENMANAGER-91207"
    And the role answer says "The permissions of role 'Analyst' were replaced and are stored, but the sign-ins of some who hold it could not be ended and the change could not be recorded. Send the same request again."

  Scenario: A tenant's administrator who deletes a role shared by every tenant is refused before anyone is signed out
    Given the role "Analyst" is shared by every tenant
    And the caller administers one tenant
    When the role "Analyst" is deleted
    Then the role answer is 403 with code "ENDPOINTS5-100006"
    And the role answer says "Role 'Analyst' is shared by every tenant; only a platform administrator may delete it"
    And no sign-in was ended
    And the role "Analyst" still exists
    And no role change is recorded

  Scenario: A platform administrator may delete a role shared by every tenant
    Given the role "Analyst" is shared by every tenant
    And the caller is a platform administrator
    When the role "Analyst" is deleted
    Then the role answer is 204
    And the sign-ins of "dana" are ended
    And the role "Analyst" no longer exists

  Scenario: A role of another tenant is refused before anyone is signed out
    Given the caller acts in another tenant
    When the role "Analyst" is deleted
    Then the role answer is 403 with code "ENDPOINTS5-100007"
    And no sign-in was ended
    And the role "Analyst" still exists

  Scenario: A delete the store refuses after the sign-ins were ended says so, and records it
    Given the store refuses to delete the role
    When the role "Analyst" is deleted
    Then the role answer is 403 with code "STORE-100010"
    And the role answer says "Role 'Analyst' was not deleted, but the sign-ins of its holders were ended, so they must sign in again. Send the same request again to delete it."
    And the sign-ins of "dana" are ended
    And the role "Analyst" still exists
    And the role change "RoleHoldersSignedOut" is recorded

  Scenario: A delete the store refuses, whose sign-out cannot be recorded, says both
    Given the store refuses to delete the role
    And role changes cannot be recorded
    When the role "Analyst" is deleted
    Then the role answer is 403 with code "STORE-100010"
    And the role answer says "Role 'Analyst' was not deleted, but the sign-ins of its holders were ended, so they must sign in again, and that could not be recorded in the audit. Send the same request again to delete it."

  Scenario: A role is not deleted while its holders' sign-ins cannot be ended
    Given sign-ins cannot be ended
    When the role "Analyst" is deleted
    Then the role answer is 500 with code "TOKENMANAGER-91207"
    And the role answer says "Role 'Analyst' was not deleted, because the sign-ins of some who hold it could not be ended. Send the same request again."
    And the role "Analyst" still exists
    And no role change is recorded

  Scenario: The same delete sent again deletes the role and ends its holders' sign-ins
    Given sign-ins cannot be ended
    And the role "Analyst" is deleted
    And sign-ins can be ended again
    When the role "Analyst" is deleted
    Then the role answer is 204
    And the role "Analyst" no longer exists
    And the sign-ins of "dana" are ended
    And the sign-ins of "noor" are ended

  Scenario: Sign-ins made during a delete that cannot be ended are said to stay
    Given sign-ins cannot be ended once the role is deleted
    When the role "Analyst" is deleted
    Then the role answer is 500 with code "TOKENMANAGER-91207"
    And the role answer says "Role 'Analyst' was deleted, but the sign-ins some holders made while it was being deleted could not be ended; those keep the role's permissions until they expire. Sending the request again cannot end them, because the role no longer exists."
    And the role "Analyst" no longer exists
    And the role change "RoleDeleted" is recorded

  Scenario: A delete that cannot be recorded says it is deleted
    Given role changes cannot be recorded
    When the role "Analyst" is deleted
    Then the role answer is 502 with code "OPERATIONS-72700"
    And the role answer says "Role 'Analyst' was deleted, but the change could not be recorded in the audit. Sending the request again does not record it, because the role no longer exists."
    And the role "Analyst" no longer exists

  Scenario: A delete with sign-ins not ended and no record says both
    Given sign-ins cannot be ended once the role is deleted
    And role changes cannot be recorded
    When the role "Analyst" is deleted
    Then the role answer is 500 with code "TOKENMANAGER-91207"
    And the role answer says "Role 'Analyst' was deleted, but the sign-ins some holders made while it was being deleted could not be ended and the change could not be recorded. Those sign-ins keep the role's permissions until they expire, and sending the request again does neither, because the role no longer exists."
