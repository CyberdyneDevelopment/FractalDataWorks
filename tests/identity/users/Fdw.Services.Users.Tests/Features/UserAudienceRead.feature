@FDW-8531 @P1 @Security
Feature: Reading the tenant a user serves
  An administrator sees a user's audience before setting or clearing it. The single read of a user answers it, as it is stored and never from a
  cache. A list reads no account, so it states nothing about an audience: "not read" is never told as "none".

  Background:
    Given the platform holds the tenant "larosai"
    And the user "dana" with no audience

  Scenario: The single read answers the audience stored for the user
    Given the audience of "dana" is "larosai"
    When the user "dana" is read
    Then the answer is 200
    And the answer states the audience "larosai"

  Scenario: A user who serves no tenant is answered with an audience of no tenant
    When the user "dana" is read
    Then the answer is 200
    And the answer states that the user serves no tenant

  Scenario: The audience answered is the stored one, not a cached copy
    Given the audience of "dana" is "larosai"
    And an older copy of "dana" with no audience is held in a cache
    When the user "dana" is read
    Then the answer states the audience "larosai"

  Scenario: An account that cannot be read is answered with its own refusal
    Given the account of "dana" cannot be read because the caller may not read it
    When the user "dana" is read
    Then the answer is 403
    And no user is answered

  Scenario: A user removed before the account is read is not found
    Given "dana" is removed before the account is read
    When the user "dana" is read
    Then the answer is 404
    And no user is answered

  Scenario: A listed user states no audience
    Given the audience of "dana" is "larosai"
    When the row of "dana" is listed
    Then the listed row states nothing about an audience
    And the account of the user was not read
