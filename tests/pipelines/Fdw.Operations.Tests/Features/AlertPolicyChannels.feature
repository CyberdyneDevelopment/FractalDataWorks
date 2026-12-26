@FDW-10864 @P0 @Notifications
Feature: An Alert policy is saved only with channels its tenant can use
  A level is sent through a channel of its policy's tenant, or through one the platform shares. A policy with a level on any other channel is refused when it
  is saved, in the unit of its write, so nothing of it is kept.

  Scenario Outline: A level on a channel of the policy's tenant or of the platform is taken
    Given the stored channel "OpsMail" of "<channel's tenant>"
    When an Alert policy of "<policy's tenant>" is saved with levels on the channels "OpsMail"
    Then the Alert policy is taken

    Examples:
      | policy's tenant    | channel's tenant   |
      | our tenant         | our tenant         |
      | our tenant         | the global tenant  |
      | our tenant         | the default tenant |
      | the default tenant | the global tenant  |

  Scenario Outline: A level on a channel the policy's tenant cannot use is refused
    Given the stored channel "OpsMail" of "<channel's tenant>"
    When an Alert policy of "<policy's tenant>" is saved with levels on the channels "OpsMail"
    Then the Alert policy is refused with "ChannelNotInTenant", saying "OpsMail", and is not described

    Examples:
      | policy's tenant   | channel's tenant |
      | our tenant        | another tenant   |
      | the global tenant | our tenant       |

  Scenario: Every level is checked
    Given the stored channel "OpsMail" of "our tenant"
    And the stored channel "OpsHook" of "another tenant"
    When an Alert policy of "our tenant" is saved with levels on the channels "OpsMail, OpsHook"
    Then the Alert policy is refused with "ChannelNotInTenant", saying "OpsHook", and is not described

  Scenario: A policy of a type without levels has no channel to check
    When a policy of "our tenant" that has no level is saved
    Then the Alert policy is taken
