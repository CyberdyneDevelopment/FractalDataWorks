@FDW-7507 @P1 @DataIntegrity
Feature: Builder result codes
  The builder result codes form a catalog: each code has its own name and its own event id, its code text is "BUILDER-" and its number, and three of its codes say what is wrong in a message.
  Converted from BuilderResultCodesTests (6 tests).

  Scenario: Every code in the catalog has its own name
    When all the result codes of the builder catalog are listed
    Then no two of them have the same name

  Scenario: Every code in the catalog has its own event id
    When all the result codes of the builder catalog are listed
    Then no two of them have the same event id

  Scenario: Every code in the catalog follows the catalog rule
    When all the result codes of the builder catalog are listed
    Then each code other than "NotFound" has the code "BUILDER-" followed by its number, an event id equal to its number and the domain "BUILDER"

  Scenario: The message of a data set without fields says it must have at least one field
    When the message of the result code "DatasetMissingFields" is formatted with these details:
      | detail      | value       |
      | DatasetName | TestDataset |
    Then the message is "Dataset 'TestDataset' must have at least one field"

  Scenario: The message of a data set with invalid key fields lists the key fields that are not in the field list
    When the message of the result code "DatasetInvalidKeyFields" is formatted with these details:
      | detail           | value           |
      | DatasetName      | TestDataset     |
      | InvalidKeyFields | Field1, Field2  |
    Then the message is "Dataset 'TestDataset' has key fields that don't exist in the field list: Field1, Field2"

  Scenario: The message of a parameter of the wrong type says which type it has and which was expected
    When the message of the result code "ParameterTypeMismatch" is formatted with these details:
      | detail        | value  |
      | ParameterName | id     |
      | ActualType    | String |
      | ExpectedType  | Int32  |
    Then the message is "Parameter 'id' has type 'String' but expected 'Int32'"
