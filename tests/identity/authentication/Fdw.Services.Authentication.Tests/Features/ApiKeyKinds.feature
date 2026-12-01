@FDW-8372 @P0 @Security
Feature: A key authenticates as the one kind whose format it has
  A user may hold keys of several kinds: personal access tokens (user) and agent keys (agent).
  Each kind says whether a key has its format. Exactly one kind must say so, and that kind validates the key.
  No kind takes a key because another kind refused it.

  Scenario: An agent key signs its owner in and says which agent is driving
    Given a user who holds the permission "connections:read"
    And the user has an agent key labelled "claude on devbox"
    When a request presents the agent key
    Then the request is signed in as the user
    And the request carries the permission "connections:read"
    And the request says the agent "claude on devbox" is driving

  Scenario: A personal access token signs its owner in and no agent is driving
    Given a user who holds the permission "connections:read"
    And the user has a personal access token
    When a request presents the personal access token
    Then the request is signed in as the user
    And the request carries the permission "connections:read"
    And the request says no agent is driving

  Scenario: A key in no kind's format is refused, and no kind validates it
    Given a user who holds the permission "connections:read"
    When a request presents a key in no kind's format
    Then the request is refused with status 401
    And the refusal is logged as 61132
    And no kind was asked to validate the key

  Scenario: A key in two kinds' formats is refused rather than guessed
    Given a user who holds the permission "connections:read"
    And the user has an agent key labelled "claude on devbox"
    And personal access tokens have the same format as agent keys
    When a request presents the agent key
    Then the request is refused with status 401
    And the refusal is logged as 61133
    And no kind was asked to validate the key
