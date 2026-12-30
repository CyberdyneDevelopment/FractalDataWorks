@FDW-8366 @P0 @Security
Feature: Overlapping changes to a user
  A host can hold an old copy of a user, from its cache or from a request that overlaps another. Saving the whole of an old copy writes
  its old values over newer ones, so it can bring back an audience that was cleared or a password that was replaced. A change to a user
  is made on the user as stored now, and is refused as a conflict when another change got there first. A refused change writes nothing
  and can be sent again.
  The users domain, the credential service and the routes are real. The store is a stand-in: it keeps what is saved, and retires a version
  only while it is the current one.

  Background:
    Given the platform holds the tenant "larosai"
    And the platform holds the tenant "cyberdyne"
    And the caller is a platform administrator
    And a stored user "dana" whose audience is "larosai"

  Scenario: Update still writes the whole of an old copy
    Given this host has cached "dana"
    And another host has cleared the stored audience of "dana"
    When this host updates "dana" with its cached copy
    Then the store holds "dana" with the audience "larosai"

  Scenario Outline: A sign-in or a password change does not bring back a cleared audience
    Given "dana" has 1 failed sign-in
    And this host has cached "dana"
    And another host has cleared the stored audience of "dana"
    When <change>
    Then the store holds "dana" with no audience

    Examples:
      | change                                       |
      | "dana" signs in with a wrong password        |
      | "dana" signs in with the right password      |
      | a new password is stored for "dana"          |
      | "dana" is required to change their password  |

  Scenario: An audience change does not bring back an old password
    Given this host has cached "dana"
    And another host has replaced the password of "dana"
    When the caller clears the audience of "dana"
    Then the answer is 204
    And the store holds "dana" with no audience
    And the store holds the newer password of "dana"

  Scenario: An audience change does not undo a lockout
    Given this host has cached "dana"
    And another host has locked "dana" out after 5 failed sign-ins
    When the caller clears the audience of "dana"
    Then the answer is 204
    And the store holds "dana" locked out with 5 failed sign-ins

  Scenario: The stored audience is recorded as the old one, not the cached one
    Given this host has cached "dana"
    And another host has set the stored audience of "dana" to "cyberdyne"
    When the caller clears the audience of "dana"
    Then the answer is 204
    And the old audience recorded is "cyberdyne"

  Scenario: A tenant's administrator is refused on the stored audience, not the cached one
    Given "dana" is stored as homed in "larosai"
    And this host has cached "dana"
    And another host has set the stored audience of "dana" to "cyberdyne"
    And the caller is not a platform administrator
    And tenant administrators may set their own tenant
    And the caller administers "larosai"
    When the caller clears the audience of "dana"
    Then the answer is 403
    And the store holds "dana" with the audience "cyberdyne"
    And nothing was recorded
    And no sign-in was ended

  Scenario: A change made after the version is read makes this one a conflict
    Given another host will set the email of "dana" to "new@example.test" after the version is read
    When the caller clears the audience of "dana"
    Then the answer is 409
    And the store holds "dana" with the audience "larosai"
    And the store holds "dana" with the email "new@example.test"
    And nothing was recorded
    And no sign-in was ended

  Scenario: A change made just before the version is read is kept
    Given another host will set the email of "dana" to "new@example.test" before the version is read
    When the caller clears the audience of "dana"
    Then the answer is 204
    And the store holds "dana" with no audience
    And the store holds "dana" with the email "new@example.test"

  Scenario: Of two overlapping audience changes the second is a conflict, and it can be sent again
    Given another host will set the audience of "dana" to "cyberdyne" after the version is read
    When the caller clears the audience of "dana"
    Then the answer is 409
    And the store holds "dana" with the audience "cyberdyne"
    When the caller clears the audience of "dana"
    Then the answer is 204
    And the store holds "dana" with no audience
    And the old audience recorded is "cyberdyne"

  Scenario: A user removed while the change is read is a conflict, not a user who was never there
    Given another host will remove "dana" before the version is read
    When the caller clears the audience of "dana"
    Then the answer is 409
    And nothing was recorded

  Scenario: A user removed before the change starts is not found, and none is made
    Given this host has cached "dana"
    And another host has removed "dana"
    When this host clears the audience of "dana" by id
    Then the change is refused because there is no such user
    And the store holds no user

  Scenario: Overlapping wrong passwords each count
    Given this host has cached "dana"
    And another host has counted 1 failed sign-in of "dana"
    When "dana" signs in with a wrong password
    Then the store holds "dana" with 2 failed sign-ins

  Scenario: The wrong password that reaches the limit on the stored count locks the user out
    Given this host has cached "dana"
    And another host has counted 4 failed sign-ins of "dana"
    When "dana" signs in with a wrong password
    Then the sign-in is answered "TooManyAttempts"
    And the store holds "dana" with 5 failed sign-ins

  Scenario: A wrong password whose count is not stored is still refused
    Given another host will set the email of "dana" to "new@example.test" after the version is read
    When "dana" signs in with a wrong password
    Then the sign-in is answered "NoMatch"
    And the store holds "dana" with 0 failed sign-ins

  Scenario: The right password clears the failed sign-ins it saw
    Given "dana" has 1 failed sign-in
    When "dana" signs in with the right password
    Then the sign-in is answered "Match"
    And the store holds "dana" with 0 failed sign-ins

  Scenario: The right password leaves newer failed sign-ins alone
    Given "dana" has 1 failed sign-in
    And this host has cached "dana"
    And another host has counted 3 failed sign-ins of "dana"
    When "dana" signs in with the right password
    Then the sign-in is answered "Match"
    And the store holds "dana" with 3 failed sign-ins

  Scenario: A read that skips the cache answers the stored user
    Given this host has cached "dana"
    And another host has cleared the stored audience of "dana"
    When this host reads "dana" without its cache
    Then the user read has no audience
    And that read made 1 domain row read and 0 version reads

  Scenario: A read that skips the cache and fails is a failure, never the cached user
    Given this host has cached "dana"
    And the users cannot be read
    When this host reads "dana" without its cache
    Then the read fails and answers no user
