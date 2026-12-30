@FDW-4891 @FDW-9493 @Escalation
Feature: The recipients of an Alert policy's level
  The type is each recipient's own and is stored on each recipient row: a level reads back every recipient with its own type, and a level with no
  recipients reads back an empty list. Neither throws.

  @P0
  Scenario: A level with no recipients reads back an empty list
    Given a stored level with no recipients
    When the level is read back
    Then it has no recipients

  @P0
  Scenario Outline: A level reads back each recipient with its own type
    Given a stored level with the recipients:
      | recipient | type  |
      | <first>   | <one> |
      | <second>  | <two> |
    When the level is read back
    Then its recipients are, in order:
      | recipient | type  |
      | <first>   | <one> |
      | <second>  | <two> |

    Examples:
      | first          | one   | second                       | two            |
      | a@example.test | Email | b@example.test               | Email          |
      | a@example.test | Email | https://hooks.example.test/x | Webhook        |
      | a@example.test | Email | key-1                        | IntegrationKey |
