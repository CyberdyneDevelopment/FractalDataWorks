@FDW-4693 @FDW-9493 @Escalation
Feature: The severity of an Alert policy's level and the type of a level's recipient
  Every value of the collection passes, and a value left out or outside it is refused with the code of its own reason, naming the choices.

  @P1
  Scenario: The severities are Info, Warning, Error and Critical, and the recipient types Email, Webhook and IntegrationKey
    Then the severities are "Critical, Error, Info, Warning"
    And the recipient types are "Email, IntegrationKey, Webhook"

  @P1
  Scenario Outline: A level with a listed severity passes
    When a level of the severity "<severity>" is checked
    Then the level passes

    Examples:
      | severity |
      | Info     |
      | Warning  |
      | Error    |
      | Critical |

  @P1
  Scenario Outline: A level whose severity is left out or unlisted is refused with the code of its reason
    When a level of the severity "<severity>" is checked
    Then the one refusal is of "Severity" with the code "<code>", saying "<words>"

    Examples:
      | severity | code             | words                          |
      |          | OPERATIONS-21090 |                                |
      | Fatal    | OPERATIONS-21091 | Critical, Error, Info, Warning |
      | info     | OPERATIONS-21091 | 'info'                         |

  @P1
  Scenario: A level whose severity is only spaces is refused as left out
    When a level whose severity is 3 spaces is checked
    Then the one refusal is of "Severity" with the code "OPERATIONS-21090", saying ""

  @P1
  Scenario Outline: A recipient with a listed type passes
    When a recipient of the type "<type>" is checked
    Then the recipient passes

    Examples:
      | type           |
      | Email          |
      | Webhook        |
      | IntegrationKey |

  @P1
  Scenario Outline: A recipient whose type is left out or unlisted is refused with the code of its reason
    When a recipient of the type "<type>" is checked
    Then the one refusal is of "RecipientType" with the code "<code>", saying "<words>"

    Examples:
      | type    | code             | words                          |
      |         | OPERATIONS-21092 |                                |
      | Channel | OPERATIONS-21093 | Email, IntegrationKey, Webhook |
      | email   | OPERATIONS-21093 | 'email'                        |

  @P1
  Scenario: A recipient whose type is only spaces is refused as left out
    When a recipient whose type is 3 spaces is checked
    Then the one refusal is of "RecipientType" with the code "OPERATIONS-21092", saying ""
