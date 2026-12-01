@FDW-8372 @P0 @Security
Feature: The key routes serve the kinds of API key the host holds
  The routes that mint, list and revoke keys ask the kinds the host holds and state none of their own. A key list that cannot be read in full
  is a failure: a list without one kind's keys would look like an account that holds none.

  Background:
    Given the host holds the key kinds "agent" and "user"
    And the account "dana" holds the agent key "claude on devbox" and the token "laptop"
    And "dana" is signed in

  Scenario: Every kind's keys are in one list
    When "dana" lists the keys
    Then the key route answers 200
    And the list holds the "agent" key "claude on devbox" and the "user" key "laptop"

  Scenario Outline: A list that one kind cannot answer is a failure
    Given the <store> cannot be read
    When "dana" lists the keys
    Then the key route answers a failure
    And the answer holds no key

    Examples:
      | store       |
      | agent keys  |
      | user tokens |

  Scenario: Minting a key of an unknown kind is refused, and the kinds are listed
    When "dana" mints a key of the kind "robot"
    Then the key route answers 400
    And the answer lists the kinds "agent, user"
    And no key was minted

  Scenario: Revoking a key of an unknown kind is refused, and the kinds are listed
    When "dana" revokes a key of the kind "robot"
    Then the key route answers 400
    And the answer lists the kinds "agent, user"
    And no key was revoked

  Scenario: A kind is found in any case
    When "dana" mints a key of the kind "AGENT"
    Then the key route answers 201
    And an "agent" key was minted
