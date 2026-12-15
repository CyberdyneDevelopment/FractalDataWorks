@FDW-4738 @FDW-9493 @Escalation
Feature: A refused write of an Alert policy's level or recipient is answered with the code of the rule that refused it
  Not with VALIDATION-20003. The choices are named, and a refusal of several rules names every one while keeping the coded rule's code.

  @P1
  Scenario Outline: A refused level or recipient is answered 400 with the code of its rule
    Given <thing>
    When it is checked and answered
    Then the answer is 400 with the code "<code>", saying "<words>"

    Examples:
      | thing                                    | code             | words                          |
      | a level "Level1" of the severity "Fatal" | OPERATIONS-21091 | Critical, Error, Info, Warning |
      | a level "Level1" of the severity "Fatal" | OPERATIONS-21091 | 'Fatal'                        |
      | a level "Level1" of the severity ""      | OPERATIONS-21090 |                                |
      | a recipient of the type "Channel"        | OPERATIONS-21093 | Email, IntegrationKey, Webhook |
      | a level "" of the severity "Fatal"       | OPERATIONS-21091 | Name: Name is required         |
