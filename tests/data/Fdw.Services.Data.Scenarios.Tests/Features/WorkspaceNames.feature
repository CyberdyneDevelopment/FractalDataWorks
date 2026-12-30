@FDW-10677
Feature: Two tenants may each have a workspace of one name, and each is reached by its id
  A name is a workspace's own within its tenant. A person who sees both workspaces is told which two the name finds, and every workspace route takes the id in the place of the name.

  Background:
    Given a workspace of the global tenant
    And a tenant administrator makes a workspace with the same name

  Scenario: The name alone is refused and shows both workspaces
    When the tenant administrator opens the workspace by its name
    Then the answer status is 400
    And the answer shows the id of each of the two workspaces

  Scenario: Each workspace is opened by its id
    When the tenant administrator opens their own workspace by its id
    Then the answer status is 200
    And the answer is the tenant's own workspace, under its name

  Scenario: A change by the id reaches that workspace only
    When the tenant administrator changes the purpose of their own workspace by its id
    Then the answer status is 200
    And the answer is the tenant's own workspace, under its name
    And the workspace of the global tenant is unchanged

  Scenario: A tenant has one workspace of a name
    When the tenant administrator makes another workspace with the same name
    Then the answer status is 409
