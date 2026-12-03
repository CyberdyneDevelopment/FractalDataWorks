Feature: An escalation policy needs no scope
  Nothing reads a policy's workflow or schedule to find it: an alert and a pipeline's failure rule find their policy by name (FDW-8222).
  So a policy that states neither is valid, and one that states either or both is stored as it is stated.

  Scenario: A policy that states neither a workflow nor a schedule is valid
    Given an escalation policy named "DevFailureAlerts"
    When the policy is validated
    Then the policy is valid

  Scenario: A policy that states a workflow only is valid
    Given an escalation policy named "DevFailureAlerts"
    And the policy states a workflow
    When the policy is validated
    Then the policy is valid

  Scenario: A policy that states a schedule only is valid
    Given an escalation policy named "DevFailureAlerts"
    And the policy states a schedule
    When the policy is validated
    Then the policy is valid

  Scenario: A policy that states both a workflow and a schedule is valid
    Given an escalation policy named "DevFailureAlerts"
    And the policy states a workflow
    And the policy states a schedule
    When the policy is validated
    Then the policy is valid

  Scenario: A policy with no name is refused for its name and for nothing about a scope
    Given an escalation policy named ""
    When the policy is validated
    Then the policy is refused and says "Name is required"
    And the refusal does not mention a scope
