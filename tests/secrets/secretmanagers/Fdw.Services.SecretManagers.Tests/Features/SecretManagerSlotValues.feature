@nonparallelizable
Feature: A secret manager is built with this copy's slot values
  A secret manager row may state ${name} in the fields its type declares (FDW-8433). The secret manager provider fills them,
  on a copy, where the secret manager is built. The stored row keeps the text it states.

  Scenario: A secret manager is built with the database of this copy
    Given the environment states "databases__devConfigurationDb" as "devConfigurationDb_B"
    And a stored secret manager "SlotSecrets" whose database is "${databases__devConfigurationDb}"
    When the secret manager "SlotSecrets" is resolved
    Then the secret manager is built with the database "devConfigurationDb_B"
    And the stored secret manager row still states the database "${databases__devConfigurationDb}"

  Scenario: A secret manager whose database states a name nothing states is not built
    Given a stored secret manager "SlotSecrets" whose database is "${databases__devConfigurationDb}"
    When the secret manager "SlotSecrets" is resolved
    Then resolving fails and says "SlotSecrets"
    And resolving fails and says "databases__devConfigurationDb"
    And no secret manager is built
