@FDW-9675 @FDW-9492
Feature: A form built only from the types routes makes each type
  GET /evaluations/types and GET /policies/types describe each type's configuration fields: how each is stated (a value, a list of values, a list of objects or
  a reference), the fields of the objects a list holds, and what a reference points at. These scenarios build a body from that description alone, make an item
  of the type with it, and read it back. They state over the description only what a sample cannot know. Every scenario removes what it made.

  Scenario: The types routes answer lists, objects and references
    When the types routes are read
    Then the evaluation type "DateWindow" answers its field "Days" as a "ValueList"
    And the evaluation type "DateWindow" answers its field "Days" with isList true
    And the evaluation type "DateWindow" answers its field "TimeZone" with isList false
    And the evaluation type "PipelineRun" answers its field "Outcomes" as a "ValueList"
    And the evaluation type "QualityInReferenceSet" answers its field "Values" as a "ValueList"
    And the policy type "Alert" answers its field "Levels" as a "ObjectList"
    And the policy type "Alert" answers its field "Levels.Recipients" as a "ObjectList"
    And the policy type "Notify" answers its field "Rules.NotificationRuleId" as a "Reference"
    And the evaluation type "ExecutionMonitor" answers its field "WindowEvaluationId" as pointing at "Evaluation" on "/evaluations" of the types "DateWindow"
    And the policy type "Notify" answers its field "Rules.NotificationRuleId" as pointing at "NotificationRule" on "/notifications/rules" of the types ""
    And the policy type "Alert" answers its field "ScheduleId" as pointing at "Schedule" on "/schedules" of the types ""

  Scenario Outline: A policy made from the fields its type reports reads back each member it was made with
    When a "<type>" policy "made" is made from the fields its type reports, with these members stated over them:
      """
      <stated>
      """
    Then the made "made" reads back with each member it was made with

    Examples:
      | type              | stated                                                                                    |
      | Alert             | {"Levels.NotificationChannel":"$channel","Levels.Recipients":[],"Levels.Severity":"Info"} |
      | Continue          | {}                                                                                        |
      | DisableConnection | {}                                                                                        |
      | DisablePipeline   | {}                                                                                        |
      | HoldNewRuns       | {"HoldKind":"UntilReleased"}                                                              |
      | PauseSchedule     | {"PauseKind":"UntilEnabled"}                                                              |
      | StopRun           | {}                                                                                        |

  Scenario Outline: An evaluation made from the fields its type reports reads back each member it was made with
    When a "<type>" evaluation "made" is made from the fields its type reports, with these members stated over them:
      """
      <stated>
      """
    Then the made "made" reads back with each member it was made with

    Examples:
      | type                  | stated                                                                                                                        |
      | Date                  | {"TimeZone":"Europe/London"}                                                                                                  |
      | DateWindow            | {"WindowKind":"Fixed","StartsAt":"2026-12-08T09:00:00+00:00","EndsAt":"2026-12-08T17:00:00+00:00","TimeZone":"Europe/London"} |
      | HclLcl                | {"MeasuredFact":"rowsOut","LimitSource":"Stated","HighLimit":10.5}                                                            |
      | PipelineRun           | {}                                                                                                                            |
      | QualityInReferenceSet | {}                                                                                                                            |

  Scenario: An item that holds the Id of another is made from the Id of the one the scenario made
    Given a "DateWindow" evaluation "window" is made from the fields its type reports, with these members stated over them:
      """
      {"WindowKind":"Fixed","StartsAt":"2026-12-08T09:00:00+00:00","EndsAt":"2026-12-08T17:00:00+00:00","TimeZone":"Europe/London"}
      """
    When a "ExecutionMonitor" evaluation "monitor" is made from the fields its type reports, with these members stated over them:
      """
      {"ExpectationSource":"Stated","StartWithinSeconds":60,"WindowEvaluationId":"@window"}
      """
    Then the made "monitor" reads back with each member it was made with
