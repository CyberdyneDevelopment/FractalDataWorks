@FDW-8053 @P0 @Configuration
Feature: A server's choice about case in joins run in memory
  Each server states with the setting InMemoryJoinIgnoresCase whether its joins in memory ignore case when they match text.
  A server that states nothing gets the declared value. A setting that cannot be read, or whose row is broken, refuses the join: no value is assumed.

  Scenario: A server that states false matches exact text
    Given the server states "false"
    When a join asks whether to ignore case
    Then the answer is no

  Scenario: A server that states true ignores case
    Given the server states "true"
    When a join asks whether to ignore case
    Then the answer is yes

  Scenario: A server that states nothing gets the declared value
    Given the server states nothing
    When a join asks whether to ignore case
    Then the answer is yes

  Scenario: A server that states nothing gets the value its host declared at registration
    Given the server states nothing
    And the host declares false at registration
    When a join asks whether to ignore case
    Then the answer is no

  Scenario: An inactive row states nothing
    Given the server's row states "false" and is inactive
    When a join asks whether to ignore case
    Then the answer is yes

  Scenario: A value that is neither true nor false refuses the join
    Given the server states "sometimes"
    When a join asks whether to ignore case
    Then the join is refused with "INMEMORYJOIN-22953"

  Scenario: An empty value refuses the join
    Given the server states ""
    When a join asks whether to ignore case
    Then the join is refused with "INMEMORYJOIN-22953"

  Scenario: A setting that cannot be read refuses the join
    Given the server's settings cannot be read
    When a join asks whether to ignore case
    Then the join is refused with "INMEMORYJOIN-22952"

  Scenario: A setting with a record and no value row refuses the join
    Given the setting has a record and no value row
    When a join asks whether to ignore case
    Then the join is refused with "INMEMORYJOIN-22956"
