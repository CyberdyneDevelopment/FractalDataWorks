@FDW-8366 @P0 @Security
Feature: An audience change ends the sign-ins a user already has
  A token or a session keeps the audience it was given. So each change to a user's audience ends those the user already has, as revoking a
  role does. The checks that answer every request refuse them, and accept the ones the user gets afterwards. Only that user's end.

  Background:
    Given the signed-in user "dana", whose audience is "larosai"
    And the signed-in user "noor", whose audience is "larosai"
    And the access token and the session of "dana" are accepted

  Scenario: Replacing an audience ends what the user had
    When a platform administrator changes the audience of "dana" to "cyberdyne"
    Then the change is answered 204
    And the access token and the session "dana" had are refused
    And a new access token and a new session of "dana" are accepted

  Scenario: Clearing an audience ends what the user had
    When a platform administrator removes the audience of "dana"
    Then the change is answered 204
    And the access token and the session "dana" had are refused
    And a new access token and a new session of "dana" are accepted

  Scenario: Another user's sign-ins go on
    When a platform administrator removes the audience of "dana"
    Then the change is answered 204
    And the access token and the session of "noor" are still accepted

  Scenario: A change that is refused ends nothing
    When someone who is not a platform administrator removes the audience of "dana"
    Then the change is answered 403
    And the access token and the session of "dana" are still accepted

  Scenario: A user who has no sign-ins can be changed
    Given the user "sam", who has never signed in, whose audience is "larosai"
    When a platform administrator removes the audience of "sam"
    Then the change is answered 204
    And a new access token and a new session of "sam" are accepted
