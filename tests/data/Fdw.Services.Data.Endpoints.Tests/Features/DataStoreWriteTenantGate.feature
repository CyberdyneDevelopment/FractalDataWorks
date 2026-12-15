@FDW-5598
Feature: A write of a data store answers nothing about it before the tenant gate
  A caller whose tenant may not change a data store is told that and nothing else: not whether a path, a container or a field is there, not the
  store's type, not its connection, not who owns an item. A store that cannot be read answers with the read's own code, never "not found".

  Scenario Outline: Another tenant's store is refused before anything is said about it
    Given a data store the caller's tenant may not change
    When a write of the data store <change>
    Then the write is answered 403 with the cross-tenant refusal
    And only the data store and its tenant gate were asked

    Examples:
      | change                                       |
      | updates it                                   |
      | deletes it                                   |
      | classifies items it does not have            |
      | types fields it does not have                |
      | sets the datum type of fields it lacks       |
      | adds a container under a path it lacks       |
      | sets the paging of its container             |
      | clears the paging of its container           |
      | discovers it without stating a choice        |
      | gives a path it lacks to a workspace         |
      | releases the owner of a path it lacks        |

  Scenario Outline: A data store that cannot be read answers with the read's own code
    Given a data store that cannot be read
    When a write of the data store <change>
    Then the write is answered with the read's own status and code

    Examples:
      | change                                       |
      | updates it                                   |
      | deletes it                                   |
      | classifies items it does not have            |
      | types fields it does not have                |
      | sets the datum type of fields it lacks       |
      | adds a container under a path it lacks       |
      | sets the paging of its container             |
      | clears the paging of its container           |
      | discovers it without stating a choice        |
      | gives a path it lacks to a workspace         |
      | releases the owner of a path it lacks        |

  Scenario Outline: A caller whose tenant may change the data store is told what is wrong with the request
    Given a data store the caller's tenant may change
    When a write of the data store <change>
    Then the write is answered with a code numbered <number>
    And only the data store and its tenant gate were asked

    Examples:
      | change                                       | number |
      | classifies items it does not have            | 31008  |
      | types fields it does not have                | 31008  |
      | sets the datum type of fields it lacks       | 31008  |
      | adds a container under a path it lacks       | 31003  |
      | gives a path it lacks to a workspace         | 31761  |
      | releases the owner of a path it lacks        | 31761  |
