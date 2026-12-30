@FDW-8386 @P0 @Security
Feature: A tenant's administrator may use its own tenant as an audience, when the host says so
  Only a platform administrator changes a user's audience, unless a host turns on TenantAdministratorsSetOwnAudience. Then a tenant's
  administrator may set or clear its own tenant for the users homed in it, and no other. An audience that is another tenant, which a
  platform administrator gave, is never replaced or cleared by a tenant's administrator. UserAudience.feature holds the rest with it off.

  Background:
    Given the platform holds the tenant "cyberdyne"
    And the platform holds the tenant "larosai"
    And the user "dana" with no audience
    And "dana" is homed in "cyberdyne"

  Scenario: The setting is off unless a host turns it on
    When the users domain registers on a host that states no value for the setting
    Then tenant administrators may not set their own tenant as an audience

  Scenario: A host turns the setting on in its configuration
    When the users domain registers on a host that states "true" for the setting
    Then tenant administrators may set their own tenant as an audience

  Scenario: A value that is neither true nor false stops the registration
    When the users domain registers on a host that states "perhaps" for the setting
    Then the registration fails

  Scenario: With the setting off, a tenant's administrator sets nothing and nothing is read
    Given the caller administers "cyberdyne"
    When the caller sets the audience of "dana" to "cyberdyne"
    Then the answer is 403
    And nothing was stored or recorded
    And neither the user nor the tenant was read

  Scenario: With the setting on, a tenant's administrator sets its own tenant
    Given tenant administrators may set their own tenant
    And the caller administers "cyberdyne"
    When the caller sets the audience of "dana" to "cyberdyne"
    Then the answer is 204
    And the stored audience of "dana" is "cyberdyne"
    And the change is recorded from no audience to "cyberdyne"

  Scenario: With the setting on, a tenant's administrator clears its own tenant
    Given tenant administrators may set their own tenant
    And the caller administers "cyberdyne"
    And the audience of "dana" is "cyberdyne"
    When the caller clears the audience of "dana"
    Then the answer is 204
    And "dana" has no stored audience
    And the change is recorded from "cyberdyne" to no audience

  Scenario: With the setting on, another tenant is still refused, and is not looked up
    Given tenant administrators may set their own tenant
    And the caller administers "cyberdyne"
    When the caller sets the audience of "dana" to "larosai"
    Then the answer is 403
    And nothing was stored or recorded
    And no tenant was read

  Scenario: With the setting on, an audience that is another tenant is not replaced
    Given tenant administrators may set their own tenant
    And the caller administers "cyberdyne"
    And the audience of "dana" is "larosai"
    When the caller sets the audience of "dana" to "cyberdyne"
    Then the answer is 403
    And the stored audience of "dana" is "larosai"
    And nothing was stored or recorded

  Scenario: With the setting on, an audience that is another tenant is not cleared
    Given tenant administrators may set their own tenant
    And the caller administers "cyberdyne"
    And the audience of "dana" is "larosai"
    When the caller clears the audience of "dana"
    Then the answer is 403
    And the stored audience of "dana" is "larosai"
    And nothing was stored or recorded

  Scenario: With the setting on, a user homed in another tenant is refused
    Given tenant administrators may set their own tenant
    And the caller administers "larosai"
    When the caller sets the audience of "dana" to "larosai"
    Then the answer is 403
    And nothing was stored or recorded

  Scenario: With the setting on, a member of the tenant who does not administer it is refused
    Given tenant administrators may set their own tenant
    And the caller acts in "cyberdyne" without administering it
    When the caller sets the audience of "dana" to "cyberdyne"
    Then the answer is 403
    And nothing was stored or recorded

  Scenario: With the setting on, a platform administrator still sets any tenant
    Given tenant administrators may set their own tenant
    And the caller is a platform administrator
    And the audience of "dana" is "cyberdyne"
    When the caller sets the audience of "dana" to "larosai"
    Then the answer is 204
    And the stored audience of "dana" is "larosai"
