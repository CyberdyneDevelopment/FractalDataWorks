@FDW-8212
Feature: Code moved to the unions reads a value and passes a result up as it did on 1.x
  The migration fix writes HasSucceeded, PassUp and WithoutValue in place of IsSuccess, Value, ToNewResult and an upcast. A None answers
  as a success holding null did on 1.x, so the caller's own handling of an absent value still runs, and it passes up as a None.

  Scenario: A success and a None have succeeded, and a failure and a cancel have not
    When a success with the value "text", a None, a failure and a cancel are each asked whether they have succeeded
    Then the success answers yes with "text" and the None answers yes with no value
    And the failure and the cancel answer no with no value

  Scenario: A None of a type that cannot hold null has not succeeded, and is passed up as it is
    When a None of a number is asked whether it has succeeded, and is passed up as a result of text
    Then it answers no, and the passed-up result holds the same None

  Scenario: A None, a failure and a cancel are passed up as they are
    When a None, a failure and a cancel of a result of text are each passed up as a result of a number
    Then each passed-up result holds the same object

  Scenario: A failure and a cancel of a result with no value are passed up as they are
    When a failure and a cancel of a result with no value are each passed up as a result of a number
    Then each passed-up result holds the same object

  Scenario: A success is not passed up, whether or not it has a value
    When a success with the value "text" and a success with no value are each passed up as a result of a number
    Then each passed-up result is the failure 91010, which says the success was passed up

  Scenario: A success and a None lose only their value, and a failure and a cancel stay as they are
    When a success with the value "text" and the code 10003, a None with the code 10002, a failure and a cancel are each given without a value
    Then the success and the None are successes with their own status, code and messages
    And the failure and the cancel are the same objects

  @FDW-8859
  Scenario: A None passed up from a method with no value is a failure, and a failure and a cancel stay as they are
    When a None with the message 10002, a failure and a cancel are each passed up from a method with no value
    Then the None is a failure that keeps its message and says that the value is missing
    And the failure and the cancel are the same objects

  @FDW-8859
  Scenario: A success is not passed up from a method with no value
    When a success with the value "text" is passed up from a method with no value
    Then it is the failure 91010
