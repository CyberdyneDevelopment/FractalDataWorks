@FDW-3951 @FDW-9493 @CoreFramework
Feature: A DisableConnection policy disables the connection a rule fired on
  The connection is disabled with the firing's sentence as the reason and the evaluation and rule as the author. A rule on a pipeline disables the
  connection its values state, never the pipeline's Id. Whether a rule may reach another tenant's connection is the platform's to allow, and then only
  for the global tenant.

  @P0
  Scenario: A rule that fires on a connection disables it
    Given the platform's default connection disabling
    When the rule "SalesDbFailures" 2 fires on a "Connection" because "3 failures in 10 minutes"
    Then the connection "66666666-6666-6666-6666-666666666666" is disabled with the reason "3 failures in 10 minutes" by "evaluation 'SalesDbFailures' rule 2"
    And other tenants' connections may not be reached

  @P0
  Scenario: A rule that fires on a pipeline disables the connection its values state, not the pipeline
    Given the platform's default connection disabling
    When the rule "SalesDbFailures" 2 fires on a "Pipeline" whose values state the failed connection "99999999-9999-9999-9999-999999999999"
    Then the connection "99999999-9999-9999-9999-999999999999" is disabled with the reason "3 failures in 10 minutes" by "evaluation 'SalesDbFailures' rule 2"

  @P0
  Scenario: A failure to record the state fails the policy
    Given the platform's default connection disabling
    And the connection states refuse the write
    When the rule "SalesDbFailures" 2 fires on a "Connection" because "3 failures in 10 minutes"
    Then the policy fails

  @P0
  Scenario: A rule that fires on something that is neither a connection nor a pipeline is refused, and nothing is disabled
    Given the platform's default connection disabling
    When the rule "SalesDbFailures" 2 fires on a "Schedule" because "3 failures in 10 minutes"
    Then the policy fails, and nothing is disabled

  @P0
  Scenario Outline: A rule on a pipeline whose values state no connection Id fails loudly, and nothing is disabled
    Given the platform's default connection disabling
    When the rule "SalesDbFailures" 2 fires on a "Pipeline" whose values state <values>
    Then the policy fails, and nothing is disabled

    Examples:
      | values                                                       |
      | no failed connection                                         |
      | the failed connection "not a guid"                           |
      | the failed connection "00000000-0000-0000-0000-000000000000" |

  @P0 @Security
  Scenario: By default the tenant is not looked up, and even a global tenant's rule may not reach other tenants' connections
    Given the platform's default connection disabling
    And the rule's tenant is the global tenant
    When the rule "SalesDbFailures" 2 fires on a "Connection" because "3 failures in 10 minutes"
    Then the connection "66666666-6666-6666-6666-666666666666" is disabled with the reason "3 failures in 10 minutes" by "evaluation 'SalesDbFailures' rule 2"
    And other tenants' connections may not be reached
    And the rule's tenant is not looked up

  @P0 @Security
  Scenario Outline: When the platform allows it, only the global tenant's rule may reach other tenants' connections
    Given a platform that lets a global tenant's rule disable other tenants' connections
    And the rule's tenant <is> the global tenant
    When the rule "SalesDbFailures" 2 fires on a "Connection" because "3 failures in 10 minutes"
    Then the connection "66666666-6666-6666-6666-666666666666" is disabled with the reason "3 failures in 10 minutes" by "evaluation 'SalesDbFailures' rule 2"
    And other tenants' connections <reach> be reached

    Examples:
      | is     | reach   |
      | is     | may     |
      | is not | may not |

  @P0 @Security
  Scenario: When the platform allows it, a tenant that cannot be read fails the policy, and nothing is disabled
    Given a platform that lets a global tenant's rule disable other tenants' connections
    And the rule's tenant cannot be read
    When the rule "SalesDbFailures" 2 fires on a "Connection" because "3 failures in 10 minutes"
    Then the policy fails, and nothing is disabled

  @P0 @FDW-7025
  Scenario: A cancelled write of the state cancels the policy, and is not a failure
    Given the platform's default connection disabling
    And the write of the connection state is cancelled
    When the rule "SalesDbFailures" 2 fires on a "Connection" because "3 failures in 10 minutes"
    Then the policy is cancelled

  @P0 @FDW-7025
  Scenario: A cancelled read of the rule's tenant cancels the policy, and nothing is disabled
    Given a platform that lets a global tenant's rule disable other tenants' connections
    And the read of the rule's tenant is cancelled
    When the rule "SalesDbFailures" 2 fires on a "Connection" because "3 failures in 10 minutes"
    Then the policy is cancelled, and nothing is disabled
