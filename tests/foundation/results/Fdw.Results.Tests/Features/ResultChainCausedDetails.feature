@FDW-8212
Feature: A result union is caused, chained and given details as a 1.x result was
  Caused, Chain and WithDetails are members of Result and Result<T>, so the move writes x.Caused(m), x.Chain(code) and x.WithDetails(d) in
  place of 1.x's static Caused, Chain and WithDetails. Each case answers for itself, and a None, which reaches a failure path
  wherever its value type cannot hold null, becomes the failure MissingValue rather than throwing.

  Scenario: A failure and a cancel are caused whole, with the caller's message last
    When a failure and a cancel are each caused with the message 70050, as a result with no value and as a result of text
    Then each is the same kind of result with the message 70050 last

  Scenario: A None caused is the failure MissingValue with the caller's message last, and a success throws
    When a None of a number is caused with the message 70050, and a success with no value and a success with the value "text" are caused
    Then the None gives a failure whose messages are 90002 and then 70050
    And each success throw says a success has nothing to carry

  Scenario: A code is put in front of a failure and a success, and a cancel stays a cancel
    When a failure, a cancel, a success holding the message 10003 and a None of a number are each chained with the code 70060
    Then the failure, the success and the None are failures whose code is 70060
    And the success's failure holds the code's message and then the success's message 10003
    And the cancel is still a cancel

  Scenario: Details are added to every case, which keeps its kind and its value
    When a success with the value "text", a None, a failure and a cancel are each given the detail "Where" of "here"
    Then each keeps its kind, the success keeps the value "text", and each holds the detail "Where" of "here"
