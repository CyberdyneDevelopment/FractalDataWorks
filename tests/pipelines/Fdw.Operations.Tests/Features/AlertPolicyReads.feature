@FDW-4874 @FDW-9493 @P0 @Etl
Feature: The escalation engine reads the Alert policies of the policy domain
  The list read returns every Alert policy with its state, so a policy created not in force can be found; the alert engine's read returns only the enabled
  ones and does not read a disabled policy in full. A policy of another type is not an escalation policy: no read returns it, and a read of it by its Id
  answers it as one that does not exist.

  Background:
    Given these policies:
      | name       | type    | enabled |
      | InForce    | Alert   | yes     |
      | NotInForce | Alert   | no      |
      | Stop       | StopRun | yes     |

  Scenario: The list read returns every Alert policy with its state, each read in full
    When every escalation policy is read
    Then the policies read are:
      | name       | enabled |
      | InForce    | yes     |
      | NotInForce | no      |
    And "InForce" was read in full 1 time
    And "NotInForce" was read in full 1 time
    And "Stop" was read in full 0 times

  Scenario: The engine's read returns only the enabled Alert policies, and reads no disabled one in full
    When the enabled escalation policies are read
    Then the policies read are:
      | name    | enabled |
      | InForce | yes     |
    And "InForce" was read in full 1 time
    And "NotInForce" was read in full 0 times

  Scenario: A policy of another type read by its Id is answered as one that does not exist
    When the escalation policy "Stop" is read by its Id
    Then the read is refused
