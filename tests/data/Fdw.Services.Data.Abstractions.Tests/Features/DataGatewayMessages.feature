@FDW-7503 @P1 @DataIntegrity
Feature: Data gateway messages
  A data gateway message has an id and a code, which are public identifiers a client can match. A message that is given no code has none.
  Converted from ConnectionNotFoundMessageTests, ConnectionRetrievalFailedMessageTests and ContainerNotFoundMessageTests (5 tests each; the name, severity and wording rows were deleted on Mike's decision of 2026-11-24, ask cb413f54, because each restates a fixed value the message's own constructor declares, so 2 rows each remain) and DataGatewayMessageTests.ConstructorSetsCodeToNullWhenNotProvided (1 test).

  Scenario Outline: The message that a connection was not found carries its <property>
    When the message that a connection was not found is raised
    Then the message has the <property> "<value>"

    Examples:
      | property | value                      |
      | id       | 1001                       |
      | code     | CONN_NOT_FOUND             |

  Scenario Outline: The message that retrieving a connection failed carries its <property>
    When the message that retrieving a connection failed is raised
    Then the message has the <property> "<value>"

    Examples:
      | property | value                                |
      | id       | 1002                                 |
      | code     | DG_CONN_RETRIEVAL_FAILED             |

  Scenario Outline: The message that a container was not found in configuration carries its <property>
    When the message that a container was not found in configuration is raised
    Then the message has the <property> "<value>"

    Examples:
      | property | value                                      |
      | id       | 1002                                       |
      | code     | DG_CONTAINER_NOT_FOUND                     |

  Scenario: A message that is given no code has no code
    When a data gateway message is raised with the id 1001, the name "TestMessage", the severity "Error" and the text "Test message", and no code is given
    Then the message has no code
