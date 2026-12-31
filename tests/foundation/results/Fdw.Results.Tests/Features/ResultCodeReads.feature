@FDW-8212
Feature: A result union gives its failure code, failure messages and cancel code under the 1.x reader names
  FailureResultCode, CancelledResultCode, FailureMessages and FirstFailureMessage keep their 1.x names on the unions, so code moved to them
  reads a code as it did. Each case answers for itself: a failure gives its codes and messages, a cancel gives only its cancel code, and a
  success or a None gives none.

  Scenario: A failure gives its first failure code and its failure messages, skipping a progress message
    When a failure holding the messages 10003, 70001 and 70002 is read as a result with no value, a result of text and an unsuccessful result
    Then each read gives the failure code 70001, the failure messages 70001 and 70002, the first failure message 70001 and no cancel code

  Scenario: A cancel gives its cancel code and no failure code or message
    When a cancel is read as a result with no value, a result of text and an unsuccessful result
    Then each read gives the cancel code 10010, no failure code and no failure message

  Scenario: A success and a None give no code and no message
    When a success with the value "text", a success with no value and a None are read
    Then each read gives no failure code, no cancel code and no failure message

  Scenario: A dispatch reads a failure's failure code and a cancel's cancel code, and nothing for a success
    When the dispatch code of a failure holding the message 70001, a cancel and a success is read through each union that can hold them
    Then the failure gives 70001, the cancel gives 10010 and the success gives none

  Scenario: A failure's category is read from its message's number, and a cancel has none
    When the category of a failure holding the message 30001 and of a cancel is read through each union that can hold them
    Then the failure is in the Missing category and is missing, and the cancel has no category and is not missing
