@FDW-8210
Feature: A result is a success, a failure or a cancel, and the compiler knows which
  Result and Result<T> are unions. A factory never throws for a bad argument: it answers a failure that says what was wrong.
  A failure or cancel passes up into a result of any type as it is.

  Scenario Outline: A factory answers a failure for what it refuses, and does not throw
    When a result is made from <what>
    Then the made result is a failure numbered <number>

    Examples:
      | what                                              | number |
      | a failure message numbered below 20000            | 91009  |
      | a failure code numbered below 20000               | 91009  |
      | a failure message with no text                    | 90001  |
      | no failure messages                               | 90001  |
      | the cancelled code as a success                   | 91007  |
      | a failure status as a success                     | 91006  |
      | a null value as a success                         | 90002  |
      | a success code whose severity is not a success    | 70003  |
      | the cancelled code as a None                      | 91007  |
      | a failure status as a None                        | 91006  |
      | a None code whose severity is not a success       | 70003  |

  Scenario: A cancel made from a domain's own cancelled code gives that code's text and keeps the cancelled code
    When a cancel is made from the domain code 10010 "TEST-10010"
    Then it is a cancel with the cancelled code, whose only message has the code "TEST-10010"

  Scenario: A cancel is not made from a code with another number
    When a cancel is made from the domain code 70001 "TEST-70001"
    Then the made cancel is the failure 91005

  Scenario: A success code whose severity is not a success keeps its code
    When a result is made from a success code whose severity is not a success
    Then the made failure has the code it was made from

  Scenario: A failure chained under a code keeps its messages and is the cause
    Given a failure numbered 70001
    When it is chained under the code 70002
    Then the chained failure has the number 70002, and its root cause has the number 70001
    And the chained failure has the code's message first and the first failure's message last

  Scenario: A cancel chained under a code stays a cancel, with the code's text last
    Given a cancel with its domain's own message
    When the cancel is chained under the code 70002
    Then it is still a cancel with the code 10010
    And its last message is "The text of TEST-70002"
    And that last message has no number

  Scenario: Neither a failure nor a cancel is chained under a code numbered below 20000
    Given a failure numbered 70001
    And a cancel with its domain's own message
    When each is chained under the code 10500
    Then each answers the failure 91009

  Scenario: The caller's message is added last, and the case keeps what classifies it
    Given a failure numbered 70001
    And a cancel with its domain's own message
    When the caller adds the message "Surfaced here" to each
    Then the last message of each is "Surfaced here"
    And the failure still has the number 70001 and the cancel is still a cancel

  Scenario: Chaining with a logger logs the code, and a refused code is not logged
    When a failure and a cancel are each chained with a logger under the codes 70002 and 10500
    Then the code 70002 was logged 2 times and the code 10500 was logged 0 times

  Scenario: Added details are kept beside the ones already held, and a key held already takes the new value
    Given a failure numbered 70001
    And a cancel with its domain's own message
    When the details "first" of 1, "second" of 2 and then "first" of 3 are added to each
    Then each has "first" of 3 and "second" of 2
    And the failure still has the number 70001 and the cancel is still a cancel

  Scenario: A None is neither a success nor a failure, and keeps its code and messages
    When a None is made from the code 10002
    Then it is a None, and not a success, a failure or a cancel
    And it has the same code object and the code's message

  Scenario: A None, a failure and a cancel pass up into a result of another type as they are
    When a method of another type passes up a None, a failure and a cancel
    Then each result holds the same object that was passed up

  Scenario: A result is given as one of an interface its value implements
    When a success with the value "text" is given as a result of IComparable
    Then the result carries the same value

  Scenario: A None is given as a result of an interface as it is
    When a None is given as a result of IComparable
    Then that result holds the same None

  Scenario Outline: A failure's number finds the option that the same result's number finds
    When the option for a failure numbered <number> is found by its Number and by the result's ResultCode
    Then both find the same option

    Examples:
      | number |
      | 20001  |
      | 30000  |
      | 70001  |
      | 91001  |

  Scenario: This project declares a union of its own beside the package's
    When this project returns a green signal of its own in a result
    Then it reads the signal as "green"
    And its signal and the package's shape are the same kind of union

  Scenario: A package compiled for netstandard2.0 uses a union of its own on this framework
    When that package makes, describes and returns a shape of its own
    Then it describes the circle as "circle" and the square as "square"
    And it finds that the shape is a union
    And this project reads the shape from the package's result
    And the union types come from the runtime
