@FDW-7493 @P1 @Etl
Feature: The execution message base
  A message built on the execution base carries the id, name, severity, text and code it was given, and it always originates in "Execution".
  Converted from ExecutionMessageTests.ConstructorSetsAllProperties (1 test).

  Scenario: A message on the execution base carries what it was given and originates in Execution
    When a message on the execution base is raised with the id 1, the name "TestMessage", the severity "Warning", the text "Test message text", the code "TEST_CODE" and the category "Test"
    Then the message has the id 1 and the name "TestMessage"
    And the message has the severity "Warning" and the code "TEST_CODE"
    And the message text is "Test message text"
    And the message originates in "Execution"
