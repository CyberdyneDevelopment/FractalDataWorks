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

  @FDW-9649
  Scenario: A key minted with authorization details its creator holds stores them and answers them
    Given "dana" carries the authorization detail of the tenant "acme"
    When "dana" mints an "agent" key with the details of the tenant "acme"
    Then the key route answers 201
    And the minted key states authorization details on its row
    And the details of the tenant "acme" were stored for the minted key
    And the answer carries the details of the tenant "acme"

  @FDW-9649
  Scenario: A key minted with no authorization details stores none and answers none
    Given "dana" carries the authorization detail of the tenant "acme"
    When "dana" mints a key of the kind "agent"
    Then the key route answers 201
    And the minted key states no authorization details on its row
    And no details were stored
    And the answer carries no details

  @FDW-9649
  Scenario: Authorization details beyond the creator's own are refused, and no key is minted
    Given "dana" carries the authorization detail of the tenant "acme"
    When "dana" mints an "agent" key with the details of the tenant "globex"
    Then the key route answers 400
    And the key route's answer contains "asks for more than the caller is granted"
    And no key was minted

  @FDW-9649
  Scenario: A creator whose credential carries no authorization details may give a key none
    When "dana" mints an "agent" key with the details of the tenant "acme"
    Then the key route answers 400
    And the key route's answer contains "invalid_authorization_details"
    And no key was minted

  @FDW-9649
  Scenario: Authorization details that cannot be read are refused, and no key is minted
    Given "dana" carries the authorization detail of the tenant "acme"
    When "dana" mints an "agent" key with the details '[{"type":"payment_initiation"}]'
    Then the key route answers 400
    And the key route's answer contains "not one of the declared types"
    And no key was minted

  @FDW-9649
  Scenario: A key whose authorization details cannot be stored states them on its row and is revoked
    Given "dana" carries the authorization detail of the tenant "acme"
    And the details of the keys cannot be stored
    When "dana" mints an "agent" key with the details of the tenant "acme"
    Then the key route answers a failure
    And the minted key states authorization details on its row
    And the minted key was revoked

  @FDW-9649
  Scenario: The list answers each key's authorization details, none for a key given none
    Given the agent key was given the details of the tenant "acme"
    When "dana" lists the keys
    Then the key route answers 200
    And the "agent" key "claude on devbox" carries the details of the tenant "acme"
    And the "user" key "laptop" carries no details
