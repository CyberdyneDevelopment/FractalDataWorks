@FDW-8366 @P0 @Security
Feature: Setting the tenant a user serves
  A user's audience decides which tenant the user's credentials say they serve. Only the platform's administrators may set or clear it:
  a tenant's own administrator could otherwise point one of its users at another tenant. Each change is recorded.
  A token or a session keeps the audience it was given, so each change ends those the user already has, as revoking a role does.

  Background:
    Given the platform holds the tenant "larosai"
    And the platform holds the tenant "cyberdyne"
    And the user "dana" with no audience

  Scenario: A platform administrator sets a user's audience
    Given the caller is a platform administrator
    When the caller sets the audience of "dana" to "larosai"
    Then the answer is 204
    And the stored audience of "dana" is "larosai"
    And the change is recorded from no audience to "larosai"
    And the sign-ins "dana" had are ended after the change is stored

  Scenario: Replacing an audience ends the sign-ins that carry the old one
    Given the caller is a platform administrator
    And the audience of "dana" is "larosai"
    When the caller sets the audience of "dana" to "cyberdyne"
    Then the answer is 204
    And the stored audience of "dana" is "cyberdyne"
    And the sign-ins "dana" had are ended after the change is stored

  Scenario: A platform administrator clears a user's audience
    Given the caller is a platform administrator
    And the audience of "dana" is "larosai"
    When the caller clears the audience of "dana"
    Then the answer is 204
    And "dana" has no stored audience
    And the change is recorded from "larosai" to no audience
    And the sign-ins "dana" had are ended after the change is stored

  @FDW-8504
  Scenario: Sign-ins that cannot be ended answer that the change is stored and to send it again
    Given the caller is a platform administrator
    And the audience of "dana" is "larosai"
    And sign-ins cannot be ended
    When the caller clears the audience of "dana"
    Then the answer is 500
    And the answer's code is "TOKENMANAGER-91207"
    And the audience answer is "The audience of user 'dana' was changed and is stored, but the sign-ins the user already has could not be ended. Send the same request again to end them."
    And "dana" has no stored audience
    And the change is recorded from "larosai" to no audience

  @FDW-8504
  Scenario: Sign-ins that cannot be ended and a change that cannot be recorded are answered together
    Given the caller is a platform administrator
    And the audience of "dana" is "larosai"
    And sign-ins cannot be ended
    And changes cannot be recorded
    When the caller clears the audience of "dana"
    Then the answer is 500
    And the answer's code is "TOKENMANAGER-91207"
    And the audience answer is "The audience of user 'dana' was changed and is stored, but the sign-ins the user already has could not be ended and the change could not be recorded. Send the same request again to end them; the record it makes gives the new audience as both the old and the new value."
    And "dana" has no stored audience

  Scenario: The same request sent again ends the sign-ins that could not be ended
    Given the caller is a platform administrator
    And the audience of "dana" is "larosai"
    And sign-ins cannot be ended
    And the caller clears the audience of "dana"
    And sign-ins can be ended again
    When the caller clears the audience of "dana"
    Then the answer is 204
    And the sign-ins "dana" had are ended after the change is stored

  Scenario: A tenant's administrator sets no audience, not even for a user of its own tenant
    Given the caller administers the tenant of "dana"
    When the caller sets the audience of "dana" to "larosai"
    Then the answer is 403
    And nothing was stored or recorded

  Scenario: A tenant's administrator clears no audience
    Given the caller administers the tenant of "dana"
    And the audience of "dana" is "larosai"
    When the caller clears the audience of "dana"
    Then the answer is 403
    And nothing was stored or recorded
    And no sign-in was ended

  Scenario: A tenant the platform does not hold is refused
    Given the caller is a platform administrator
    When the caller sets the audience of "dana" to a tenant the platform does not hold
    Then the answer is 404
    And nothing was stored or recorded

  Scenario Outline: An audience that is not a tenant is refused
    Given the caller is a platform administrator
    When the caller sets the audience of "dana" to <value>
    Then the answer is 400
    And nothing was stored or recorded

    Examples:
      | value        |
      | no tenant    |
      | the empty id |

  Scenario: A user who does not exist is refused
    Given the caller is a platform administrator
    When the caller sets the audience of "nobody" to "larosai"
    Then the answer is 404
    And nothing was stored or recorded

  Scenario: A change that is not stored is not recorded
    Given the caller is a platform administrator
    And the users cannot be written
    When the caller sets the audience of "dana" to "larosai"
    Then the answer is a failure
    And nothing was recorded
    And no sign-in was ended

  @FDW-8504
  Scenario: A change that cannot be recorded answers that it is stored and what sending it again records
    Given the caller is a platform administrator
    And changes cannot be recorded
    When the caller sets the audience of "dana" to "larosai"
    Then the answer is 502
    And the answer's code is "OPERATIONS-72700"
    And the audience answer is "The audience of user 'dana' was changed and is stored, but the change could not be recorded. Sending the same request again records it with the new audience as both the old and the new value."
    And the stored audience of "dana" is "larosai"
    And the sign-ins "dana" had are ended after the change is stored

  @FDW-8504
  Scenario: The same request sent again records a change that could not be recorded
    Given the caller is a platform administrator
    And changes cannot be recorded
    And the caller sets the audience of "dana" to "larosai"
    And changes can be recorded again
    When the caller sets the audience of "dana" to "larosai"
    Then the answer is 204
    And the change is recorded from "larosai" to "larosai"
