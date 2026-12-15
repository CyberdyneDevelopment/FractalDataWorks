@nonparallelizable
Feature: An identity is built with this copy's slot values
  A JWT assertion identity may state ${name} as the place its assertion is read from (FDW-8433). The identity provider fills
  it, on a copy, where the identity is built. The stored row keeps the text it states.

  Scenario: An identity is built with the token file of this copy
    Given the environment states "services__etl__assertion_file" as "/opt/spire/svids/reference-etl-internal-b.jwt"
    And a stored identity "etl-relay" whose assertion location is "${services__etl__assertion_file}"
    When the identity "etl-relay" is resolved
    Then the identity is built with the assertion location "/opt/spire/svids/reference-etl-internal-b.jwt"
    And the stored identity row still states the assertion location "${services__etl__assertion_file}"

  Scenario: An identity whose assertion location states a name nothing states is not built
    Given a stored identity "etl-relay" whose assertion location is "${services__etl__assertion_file}"
    When the identity "etl-relay" is resolved
    Then resolving fails and says "etl-relay"
    And resolving fails and says "services__etl__assertion_file"
    And no identity is built
