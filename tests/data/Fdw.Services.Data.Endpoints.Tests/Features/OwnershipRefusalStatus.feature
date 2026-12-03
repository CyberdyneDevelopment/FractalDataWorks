@FDW-8486
Feature: A refusal of a caller who is known answers forbidden
  A signed-in caller who is refused a change of an owned path or container is answered 403 with the refusal's own code, because signing in again
  changes nothing. Only a caller who could not be resolved is answered 401.

  Background:
    Given a workspace that owns a container of a shared data store

  Scenario Outline: The setting refuses a change by someone outside the owning workspace
    Given the setting for changes by non-members is "Refuse"
    When the route answers a tenant administrator outside the workspace who <change>
    Then the answer is 403 with the code "<code>"
    And the change is refused

    Examples:
      | change                     | code        |
      | detaches the container     | DATA-101763 |
      | adds a member              | DATA-101764 |
      | approves a request to join | DATA-101764 |

  Scenario: Giving a path nobody owns to a workspace without the store's write permission
    When the route answers a caller without the store's write permission who gives the path to the workspace
    Then the answer is 403 with the code "DATA-101760"
    And the change is refused

  Scenario: A caller who is not signed in is asked to sign in
    When the route answers a caller who is not signed in who gives the path to the workspace
    Then the answer is 401 with the code "DATA-51761"
    And the change is refused

  Scenario: The read of a caller's rights answers "may not" where the owning workspace's rule refuses the caller
    When a data store writer outside the workspace reads what they may do with the container
    Then the read answers that the caller may not release it
    And a host answers the owner rule's refusal with 403 and the code "DATA-101762"
