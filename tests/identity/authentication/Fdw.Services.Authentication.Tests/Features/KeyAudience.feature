@FDW-8366 @FDW-9652 @P0 @Security
Feature: A key carries the audience its owner states
  A user may state one audience: the tenant it serves, apart from the tenant it acts in.
  Every key of the user carries it as an RFC 9396 authorization detail of type tenant, whatever the key's kind, and never as a claim of
  its own (FDW-9652). It changes nothing else about the request.
  A user who states none has keys that carry none.

  Scenario Outline: A key of any kind carries its owner's audience
    Given a user who holds the permission "connections:read"
    And the user's audience is the tenant "larosai"
    And the user has <a key>
    When a request presents <the key>
    Then the request is signed in as the user
    And the request serves the tenant "larosai"
    And the request still acts in the user's own tenant

    Examples:
      | a key                                    | the key                   |
      | an agent key labelled "claude on devbox" | the agent key             |
      | a personal access token                  | the personal access token |

  Scenario Outline: A key whose owner states no audience carries none
    Given a user who holds the permission "connections:read"
    And the user has <a key>
    When a request presents <the key>
    Then the request is signed in as the user
    And the request serves no tenant

    Examples:
      | a key                                    | the key                   |
      | an agent key labelled "claude on devbox" | the agent key             |
      | a personal access token                  | the personal access token |

  Scenario: A key whose owner cannot be read is refused
    Given a user who holds the permission "connections:read"
    And the user has a personal access token
    And the users cannot be read
    When a request presents the personal access token
    Then the request is refused with status 401
    And the refusal is logged as 71129

  @FDW-8406
  Scenario Outline: A disabled user's key is refused
    Given a user who holds the permission "connections:read"
    And the user has <a key>
    And the user is disabled
    When a request presents <the key>
    Then the request is refused with status 401
    And the refusal is logged as 71132

    Examples:
      | a key                                    | the key                   |
      | an agent key labelled "claude on devbox" | the agent key             |
      | a personal access token                  | the personal access token |

  @FDW-8406
  Scenario: A key of an inactive tenant is refused
    Given a user who holds the permission "connections:read"
    And the user has a personal access token
    And the tenant the user acts in is inactive
    When a request presents the personal access token
    Then the request is refused with status 401
    And the refusal is logged as 71133

  Scenario: The owner is read before the request has a caller
    Given a user who holds the permission "connections:read"
    And the user's audience is the tenant "larosai"
    And the user has a personal access token
    When a request presents the personal access token
    Then the owner was read in the system's own context
    And no caller is left in place after the read

  Scenario: A host that takes API keys without the users domain does not start
    Given a host that takes API keys
    When the host checks what it needs at start
    Then the host does not start, and says why as "AUTHVALIDATION-61134" and "AUTHVALIDATION-61135"

  Scenario: The users domain is all a host that takes API keys needs to read owners
    Given a host that takes API keys
    And the host takes the users domain
    When the host checks what it needs at start
    Then the host has what it needs to take API keys
