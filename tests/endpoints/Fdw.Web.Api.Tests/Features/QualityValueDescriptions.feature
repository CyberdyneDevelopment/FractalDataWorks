@FDW-9497 @Quality
Feature: An InReferenceSet evaluation keeps a description for each allowed value and is found by it
  In 1.8.0 each reference value of a quality rule carried a description, and a search of the rules found a rule by one. Such a check is now an evaluation of
  the QualityInReferenceSet type. Its allowed values keep their descriptions, owned by the evaluation, and a search of the evaluations reaches them.
  The real evaluation provider writes, reads and removes the texts; they are kept in a SQLite descriptions table and searched by the real description search.

  Background:
    Given the stored data set "Teams"
    And the "QualityInReferenceSet" evaluation "Known conferences" on "Teams" with the settings "FieldName=Conference; Values=AFC,NFC"
    And the "QualityNotNull" evaluation "Teams have a name" on "Teams" with the settings "FieldName=Name"

  @P0
  Scenario: A value's description is kept as owned by the evaluation and read back onto the value
    When the evaluation "Known conferences" is saved with the value "AFC" described as "American Football Conference"
    Then the store holds these value descriptions owned by "Known conferences":
      | value | description                  |
      | AFC   | American Football Conference |
    When the evaluation "Known conferences" is read again from the store
    Then the value "AFC" of "Known conferences" reads "American Football Conference"
    And the value "NFC" of "Known conferences" reads no description

  @P0
  Scenario: A search of the evaluations by a value's description finds the evaluation that holds the value
    Given the evaluation "Known conferences" is saved with the value "AFC" described as "American Football Conference"
    And the evaluation "Teams have a name" is saved
    When the evaluations are searched for "Football"
    Then the search finds only "Known conferences"

  @P1
  Scenario: A change that keeps a value keeps its Id and description, and a value it drops loses its text
    Given the evaluation "Known conferences" is saved with the value "AFC" described as "American Football Conference"
    When the allowed values of "Known conferences" are changed to "AFC,XFL" and the evaluation is saved
    Then the value "AFC" of "Known conferences" kept its Id and reads "American Football Conference"
    And the value "XFL" of "Known conferences" reads no description
    And the store holds these value descriptions owned by "Known conferences":
      | value | description                  |
      | AFC   | American Football Conference |

  @P1
  Scenario: Removing the evaluation removes its own description and its values' descriptions
    Given the evaluation "Known conferences" is saved with the value "AFC" described as "American Football Conference"
    When the references of "Known conferences" are removed
    Then the store holds no description of "Known conferences" or of its values

  @P1
  Scenario: A read of an evaluation that holds no described child reads no owned description
    Given the evaluation "Teams have a name" is saved
    When the evaluation "Teams have a name" is read from the store
    Then no description owned by an evaluation was read

  @P1
  Scenario: A failed read of the values' descriptions fails the read of the evaluation
    Given the evaluation "Known conferences" is saved with the value "AFC" described as "American Football Conference"
    And the store refuses every read of descriptions
    When the evaluation "Known conferences" is read from the store
    Then the read fails with the store's refusal

  @P1
  Scenario: A value's description is kept in the descriptions table and in no column of its own table
    Then no column of the allowed values' table holds a description
