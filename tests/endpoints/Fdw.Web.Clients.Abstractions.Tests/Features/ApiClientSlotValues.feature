@nonparallelizable
Feature: An API client reaches this copy's endpoint
  The HTTP connection that declares an API client's endpoint may state ${name} in its address (FDW-8433). The registration reads
  the row itself, so it fills the placeholders on a copy. The stored row keeps the text it states.

  Scenario: A client is created with the address of this copy
    Given the environment states "ports__web" as "5160"
    And the connection "SchemaClient" declares the address "http://127.0.0.1:${ports__web}/api/v1/"
    When the client "SchemaClient" is created
    Then the client's base address is "http://127.0.0.1:5160/api/v1/"
    And the stored connection still declares "http://127.0.0.1:${ports__web}/api/v1/"

  Scenario: A client whose address states a name nothing states has no base address
    Given the connection "SchemaClient" declares the address "http://127.0.0.1:${ports__web}/api/v1/"
    When the client "SchemaClient" is created
    Then the client has no base address

  Scenario: A host that fills no placeholders gives such a client no base address
    Given the environment states "ports__web" as "5160"
    And a host that fills no placeholders
    And the connection "SchemaClient" declares the address "http://127.0.0.1:${ports__web}/api/v1/"
    When the client "SchemaClient" is created
    Then the client has no base address
