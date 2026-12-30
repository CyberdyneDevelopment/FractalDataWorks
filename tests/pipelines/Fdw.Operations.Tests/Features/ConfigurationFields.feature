@FDW-9675 @FDW-9492 @P0 @ConfigurationFields
Feature: The types describe every member their configuration takes
  GET /evaluations/types and GET /policies/types answer each type's configuration fields, and the console builds each type's form from them. A field says how it is
  stated (its kind: Value, ValueList, ObjectList or Reference), what each object of an ObjectList holds, and what a Reference points at, so a form built from the
  description alone makes and reads back each type.

  Scenario Outline: A list of names is a ValueList, whatever type it is of
    Then the evaluation type "<type>" reports the field "<field>" as a "ValueList"

    Examples:
      | type                  | field    |
      | DateWindow            | Days     |
      | PipelineRun           | Outcomes |
      | QualityInReferenceSet | Values   |

  Scenario: Alert's levels are objects, and each level's recipients are objects too
    Then the policy type "Alert" reports the field "Levels" as a "ObjectList"
    And the policy type "Alert" lists under "Levels" the fields "Name, Level, DelayMinutes, NotificationChannel, Recipients, Template, Severity"
    And the policy type "Alert" reports the field "Levels.Recipients" as a "ObjectList"
    And the policy type "Alert" lists under "Levels.Recipients" the fields "Name, Recipient, RecipientType"

  Scenario: A member that is one of a collection's options says which
    Then the policy type "Alert" gives the choices of "Levels.Severity" as the names of the escalation severities
    And the policy type "Alert" gives the choices of "Levels.Recipients.RecipientType" as the names of the escalation recipient types

  Scenario: Notify's rules refer to notification rules by Id, in an order
    Then the policy type "Notify" reports the field "Rules" as a "ObjectList"
    And the policy type "Notify" lists under "Rules" the fields "NotificationRuleId, Ordinal"
    And the policy type "Notify" reports the field "Rules.NotificationRuleId" as a "Reference"
    And the policy type "Notify" has the field "Rules.NotificationRuleId" pointing at "NotificationRule" on "/notifications/rules" of the types ""

  Scenario Outline: A member that holds another item's Id says what it points at
    Then the <domain> type "<type>" has the field "<field>" pointing at "<target>" on "<route>" of the types "<types>"

    Examples:
      | domain     | type             | field              | target     | route        | types      |
      | evaluation | ExecutionMonitor | WindowEvaluationId | Evaluation | /evaluations | DateWindow |
      | policy     | Alert            | WorkflowId         | Pipeline   | /pipelines   |            |
      | policy     | Alert            | ScheduleId         | Schedule   | /schedules   |            |

  Scenario: Every member a type's configuration stores is a field of the type, or of the object that holds it
    Then every member the configuration of each evaluation type stores is declared
    And every member the configuration of each policy type stores is declared

  Scenario: Every field of every type says what its kind needs it to say
    Then no field of any evaluation or policy type disagrees with its kind

  Scenario Outline: A field that disagrees with its kind is refused, and the text says where
    Then a "<kind>" field "Place" stating <fields> fields and <reference> reference is refused as "<text>"

    Examples:
      | kind       | fields | reference | text                                              |
      | ObjectList | no     | no        | Place is of the kind ObjectList and lists no fields   |
      | Value      | one    | no        | Place is of the kind Value and lists fields           |
      | Reference  | no     | no        | Place is of the kind Reference and states no reference |
      | ValueList  | no     | a         | Place is of the kind ValueList and states a reference  |
