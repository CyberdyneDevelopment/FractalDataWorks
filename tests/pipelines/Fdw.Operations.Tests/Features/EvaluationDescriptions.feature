@FDW-7205 @FDW-9589 @FDW-9497 @FDW-9492 @P0 @Descriptions
Feature: An evaluation's description lives in the descriptions table, and goes with the evaluation together with the descriptions of its children
  An evaluation's description is not a column of its type's table: the evaluation provider describes the evaluation in the unit of its save, declares the
  description a read takes with the evaluation and a list searches, and removes it with the evaluation. The text is kept under the Id of the domain row and the
  description type "Evaluation". An evaluation type can describe child rows of its own (an in-reference-set evaluation's allowed values, under
  "QualityInReferenceSetValue"); the provider declares those types from the types registered, and a delete removes them, owned by the evaluation, in every
  language.

  Scenario: The provider declares the write observer, the list search and the removal, so every path of the base calls them
    Then the evaluation provider observes writes, removes references and searches the field "Name" and the descriptions under "Evaluation"

  Scenario: The provider declares the children every evaluation type describes, and no other
    Then the evaluation provider's contained description types are those of the evaluation types that describe their children
    And they hold "QualityInReferenceSetValue"

  Scenario: A type's mapper has no description, so no read selects the column and no save writes it
    Then the mapper of the evaluation configuration "ScheduleFailsEvaluationConfiguration" has no property "Description"

  Scenario Outline: A saved evaluation is described under the type Evaluation with the text it carries, or none
    When the evaluation "ScheduleFailureLimit" is saved with the description <text>
    Then the evaluation is described under "Evaluation" with that text

    Examples:
      | text                                                       |
      | "Pauses a schedule when three of its fires in a row failed" |
      | none                                                       |
      | ""                                                         |

  Scenario: A failed description fails the save, so its unit rolls back
    Given describing an evaluation fails with "language not stated"
    When the evaluation "ScheduleFailureLimit" is saved with the description "Pauses a schedule when three of its fires in a row failed"
    Then the evaluation save fails with "language not stated"

  Scenario: A read of one evaluation by its Id takes its own description
    Given the stored description of the evaluation "ScheduleFailureLimit" is "Pauses a schedule"
    When the evaluation "ScheduleFailureLimit" is read by its Id
    Then the evaluation read carries "Pauses a schedule"

  Scenario: A failed description read fails the read of one evaluation
    Given reading evaluation descriptions fails with "language not stated"
    When the evaluation "ScheduleFailureLimit" is read by its Id
    Then the evaluation read fails with "language not stated"

  Scenario: Deleting an evaluation removes its own descriptions and those of its children, in every language
    When the references of the evaluation "ScheduleFailureLimit" are removed
    Then the evaluation's descriptions under "Evaluation" are removed
    And the descriptions it owns under each contained description type are removed

  Scenario: A failed removal of its own descriptions stops the delete before its children's
    Given removing evaluation descriptions fails with "store unavailable"
    When the references of the evaluation "ScheduleFailureLimit" are removed
    Then the evaluation removal fails with "store unavailable"
    And no description it owns was removed
