@nonparallelizable
Feature: A row's slot placeholders are filled where the row is used
  A connection, secret manager or identity row may state ${name} in the fields its configuration declares.
  Each copy of a host fills them from its own slot file or its environment when it builds the member, on a copy
  of the configuration, so the stored row keeps the text it states (FDW-8433).

  Scenario: A slot file fills a declared field
    Given a slot file that states "services__etl__address" as "http://127.0.0.1:5168"
    And a stored row whose address is "${services__etl__address}/api/v1/"
    When the domain builds the row's member
    Then the member is built with the address "http://127.0.0.1:5168/api/v1/"
    And the stored row still states the address "${services__etl__address}/api/v1/"

  Scenario: A literal is passed on as it is, with no slot file
    Given no slot file
    And a stored row whose address is "http://127.0.0.1:5068/api/v1/"
    When the domain builds the row's member
    Then the member is built from the stored configuration itself
    And the member is built with the address "http://127.0.0.1:5068/api/v1/"

  Scenario: A name nothing states fails and says the row, the field and the name
    Given no slot file
    And a stored row whose address is "${services__etl__address}/api/v1/"
    When the domain builds the row's member
    Then building fails and says "Relay"
    And building fails and says "Address"
    And building fails and says "services__etl__address"
    And nothing is built

  Scenario: A name the slot file and the environment both state fails
    Given a slot file that states "SLOTVALUE_ADDRESS" as "http://127.0.0.1:5168"
    And the environment states "SLOTVALUE_ADDRESS" as "http://127.0.0.1:5068"
    And a stored row whose address is "${SLOTVALUE_ADDRESS}/api/v1/"
    When the domain builds the row's member
    Then building fails and says "SLOTVALUE_ADDRESS"
    And nothing is built

  Scenario: A field the configuration does not declare is not filled
    Given a slot file that states "SLOTVALUE_NOTE" as "filled"
    And a stored row whose note is "${SLOTVALUE_NOTE}"
    When the domain builds the row's member
    Then the member is built with the note "${SLOTVALUE_NOTE}"

  Scenario: A domain that fills no placeholders refuses a row that states one
    Given a domain that fills no placeholders
    And a stored row whose address is "${SLOTVALUE_ADDRESS}/api/v1/"
    When the domain builds the row's member
    Then building fails with the code SERVICES-61090
    And nothing is built
