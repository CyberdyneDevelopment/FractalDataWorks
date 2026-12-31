@FDW-8934
Feature: A list read that finds nothing answers an empty list
  ask feefdc1b: a read that answers a list and finds nothing has found zero items, which is an answer, not an absent value.
  EmptyWhenNone answers a None of a list as an empty success. The data layer applies it where every list read leaves it, so a
  caller of a list read is never handed a None.

  Scenario Outline: A None of a list is an empty success that keeps the None's message
    Given a None of <shape> with the message "Nothing matched"
    Then EmptyWhenNone answers a success holding no items
    And the answer keeps the message "Nothing matched"

    Examples:
      | shape                       |
      | a string array              |
      | IEnumerable<string>         |
      | IReadOnlyList<string>       |
      | IReadOnlyCollection<string> |
      | ICollection<string>         |
      | IList<string>               |
      | a non-generic IEnumerable   |

  Scenario Outline: A None of a type that is not a list an array satisfies stays a None
    Given a None of <shape> with the message "Nothing matched"
    Then EmptyWhenNone answers the None as it is

    Examples:
      | shape                               |
      | a string                            |
      | an int                              |
      | List<string>                        |
      | IReadOnlyDictionary<string, string> |

  Scenario: A success, a failure and a cancel of a list are answered as they are
    Then EmptyWhenNone answers a success of a list with its own items, a failure as a failure and a cancel as a cancel
