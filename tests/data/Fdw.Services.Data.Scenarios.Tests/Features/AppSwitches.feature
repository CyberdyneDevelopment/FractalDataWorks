@FDW-10296 @nonparallelizable
Feature: An app is switched off and on for a tenant and for an organization
  PATCH /tenants/{TenantId}/apps/{App} and PATCH /organizations/{OrganizationId}/apps/{App} switch an app. An organization has an app only while its tenant has it.

  The app is the seeded Data Portal (slug data-portal). Other features put things in the same app, so this feature runs alone.

  Scenario Outline: A tenant loses an app and gets it back
    When the app "<app>" is switched off for the scenario tenant
    Then the scenario tenant has the app "Data Portal" off
    And the scenario organization is not offered the app "Data Portal"
    And the tenant administrator's own apps do not hold "Data Portal"
    When the app "<app>" is switched off for the scenario tenant
    Then the scenario tenant has the app "Data Portal" off
    When the app "<app>" is switched on for the scenario tenant
    Then the scenario tenant has the app "Data Portal" on
    And the scenario organization has the app "Data Portal" on
    And the tenant administrator's own apps hold "Data Portal"

    Examples:
      | app         |
      | data-portal |
      | Data Portal |

  Scenario Outline: An organization loses an app of its tenant and gets it back
    When the app "<app>" is switched off for the scenario organization
    Then the scenario organization has the app "Data Portal" off
    And the scenario tenant has the app "Data Portal" on
    When the app "<app>" is switched on for the scenario organization
    Then the scenario organization has the app "Data Portal" on

    Examples:
      | app         |
      | data-portal |
      | Data Portal |

  Scenario: An organization is not given an app its tenant does not have
    Given the app "data-portal" is switched off for the scenario tenant
    When the app "data-portal" is asked on for the scenario organization
    Then the answer status is 409
    And the answer carries the code APPS-41320
    And the scenario organization is not offered the app "Data Portal"

  Scenario Outline: A switch that cannot be carried out is refused, and the app stays on
    When the app "scenario-no-such-app" is asked on for the scenario <holder>
    Then the answer status is 404
    And the answer carries the code APPS-31320
    When the app "data-portal" is asked for the scenario <holder> with no word on whether it goes on or off
    Then the answer status is 400
    And the answer carries the code APPENDPOINTS-21311
    When a person who may not switch apps asks the app "data-portal" off for the scenario <holder>
    Then the answer status is 403
    And the scenario <holder> has the app "Data Portal" on

    Examples:
      | holder       |
      | tenant       |
      | organization |
