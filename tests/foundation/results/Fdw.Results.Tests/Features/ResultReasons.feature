@FDW-8212
Feature: A result union gives why it holds no value under the 1.x reader names
  FailureReason and NoValueReason keep their 1.x names on the unions, so code moved to them reads a reason as it did. Each case answers for
  itself: a failure and a cancel give their last message, a None states the missing value, and a success has no reason to give.

  Scenario: A failure and a cancel give their last message, read through every union that can hold them
    When the reasons of a failure and a cancel are read as a result with no value, a result of text and an unsuccessful result
    Then every reason of the failure is its last message, and every reason of the cancel is its last message

  Scenario: A cancel that holds no message gives its own cancel message
    When the reason of a cancel built from an empty message is read
    Then the reason is the message numbered 10010

  Scenario: A None gives the missing value as its reason, read either way
    When the failure reason and the no-value reason of a None of a result of a number are read
    Then each reason is the message numbered 90002, which names Int32

  Scenario: A success has no reason to give
    When the reasons of a success with the value "text" and a success with no value are read
    Then each read throws, saying a successful result has no failure reason
