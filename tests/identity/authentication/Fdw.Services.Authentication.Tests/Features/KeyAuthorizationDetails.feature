@FDW-9649 @P0 @Security
Feature: A key carries the authorization details it was created with, and never more
  A key created with RFC 9396 authorization details states so on its own row, and its details are stored apart, by its id.
  Presented, it carries exactly its stored details, narrowed to what its owner is granted.
  A key whose row states details and has none stored is refused: it is never read as stating none, which would carry everything its owner
  is granted. That holds whatever became of the revoke after its details failed to be stored.

  Scenario Outline: A key whose details are stored carries exactly them
    Given a user who holds the permission "connections:read"
    And the user's audience is the tenant "larosai"
    And the user has <a key>
    And the user's keys were created with the details of the tenant "larosai", and the details are stored
    When a request presents <the key>
    Then the request is signed in as the user
    And the request serves the tenant "larosai"

    Examples:
      | a key                                    | the key                   |
      | an agent key labelled "claude on devbox" | the agent key             |
      | a personal access token                  | the personal access token |

  Scenario Outline: A key that states details and has none stored is refused
    Given a user who holds the permission "connections:read"
    And the user's audience is the tenant "larosai"
    And the user has <a key>
    And the user's keys were created with authorization details, and none are stored
    When a request presents <the key>
    Then the request is refused with status 401
    And the refusal is logged as 71125
    And the request carries no authorization details

    Examples:
      | a key                                    | the key                   |
      | an agent key labelled "claude on devbox" | the agent key             |
      | a personal access token                  | the personal access token |
