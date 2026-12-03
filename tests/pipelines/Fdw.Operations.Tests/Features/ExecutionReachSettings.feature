@FDW-8429 @FDW-8194 @P0 @Security
Feature: How far a caller reaches among rows that carry a tenant
  The system tenant's rows are for the system context, as the database's tenant rule has them (FDW-8194). Three server settings widen what a
  caller reaches, each shipped off (FDW-8429): a global tenant token without the global claim reaches every tenant's execution items when its
  principal is a member of the global tenant; a run of the global tenant also reads the system tenant's execution items; a caller acting in the
  global tenant also reaches the system tenant's rows. A setting that cannot be read is a failure, never its shipped value.

  Background:
    Given the execution items
      | item      | tenant   |
      | own       | global   |
      | elsewhere | tenant B |
      | platform  | system   |

  Scenario Outline: With no setting stated, only the system context reads a system tenant item
    Given the caller is "<caller>"
    When the caller reads the item "platform"
    Then the item is not found

    Examples:
      | caller                                  |
      | a person with the global claim          |
      | a run of the global tenant              |
      | a global tenant token of a member       |
      | a global tenant token of no member      |
      | a caller acting in the system tenant    |
      | the relayed view of the system tenant   |
      | a run of tenant B                       |

  Scenario: The system context reads a system tenant item
    Given the caller is "the system"
    When the caller reads the item "platform"
    Then the item is read

  Scenario: A person with the global claim reads every other tenant's items
    Given the caller is "a person with the global claim"
    When the caller reads the item "elsewhere"
    Then the item is read

  Scenario: A list of a person with the global claim leaves the system tenant out
    Given the caller is "a person with the global claim"
    When the caller lists the executions
    Then the list holds the items "own, elsewhere"

  Scenario: A person with the global claim cannot cancel a system tenant item
    Given the caller is "a person with the global claim"
    When the caller cancels the item "platform"
    Then the cancel is refused as not found, unwritten

  Scenario Outline: A caller that is not the system context records nothing in the system tenant
    Given the caller is "<caller>"
    When the caller records a root item for the tenant "system"
    Then the record is refused with the code "OPERATIONS-21006"
    And nothing is recorded

    Examples:
      | caller                                |
      | a person with the global claim        |
      | a caller acting in the system tenant  |
      | the relayed view of the system tenant |

  Scenario Outline: GlobalCallerReachesSystemTenant on: a caller acting in the global tenant reaches the system tenant
    Given the server setting "GlobalCallerReachesSystemTenant" states "true"
    And the caller is "a person with the global claim"
    When the caller <does> the item "platform"
    Then <outcome>

    Examples:
      | does    | outcome                                      |
      | reads   | the item is read                             |
      | cancels | the cancel of the item "platform" is written |

  Scenario Outline: GlobalCallerReachesSystemTenant on widens no one else
    Given the server setting "GlobalCallerReachesSystemTenant" states "true"
    And the caller is "<caller>"
    When the caller reads the item "platform"
    Then the item is not found

    Examples:
      | caller                                |
      | a run of the global tenant            |
      | a global tenant token of a member     |
      | a global tenant token of no member    |
      | a caller acting in the system tenant  |
      | the relayed view of the system tenant |
      | a run of tenant B                     |

  Scenario Outline: GlobalRunReachesSystemTenant on: a run of the global tenant reads the system tenant
    Given the server setting "GlobalRunReachesSystemTenant" states "true"
    And the caller is "<caller>"
    When the caller reads the item "platform"
    Then the item is read

    Examples:
      | caller                                |
      | a run of the global tenant            |
      | the relayed view of the global tenant |

  Scenario: GlobalRunReachesSystemTenant on gives a run no change outside its own tenant
    Given the server setting "GlobalRunReachesSystemTenant" states "true"
    And the caller is "a run of the global tenant"
    When the caller cancels the item "platform"
    Then the cancel is refused as not found, unwritten

  Scenario Outline: GlobalRunReachesSystemTenant on widens no one else
    Given the server setting "GlobalRunReachesSystemTenant" states "true"
    And the caller is "<caller>"
    When the caller reads the item "platform"
    Then the item is not found

    Examples:
      | caller                                |
      | a person with the global claim        |
      | a global tenant token of a member     |
      | a run of tenant B                     |
      | the relayed view of the system tenant |

  Scenario Outline: With GlobalWorkloadReachesEveryTenant off, a member's global tenant token reaches only the global tenant
    Given the caller is "a global tenant token of a member"
    When the caller <does> the item "elsewhere"
    Then <outcome>

    Examples:
      | does    | outcome                                    |
      | reads   | the item is not found                      |
      | cancels | the cancel is refused as not found, unwritten |

  Scenario Outline: GlobalWorkloadReachesEveryTenant on: a member's global tenant token reads and changes every tenant's items
    Given the server setting "GlobalWorkloadReachesEveryTenant" states "true"
    And the caller is "a global tenant token of a member"
    When the caller <does> the item "elsewhere"
    Then <outcome>

    Examples:
      | does    | outcome                                       |
      | reads   | the item is read                              |
      | cancels | the cancel of the item "elsewhere" is written |

  Scenario: GlobalWorkloadReachesEveryTenant on gives a member's token the system tenant only with the third setting
    Given the server setting "GlobalWorkloadReachesEveryTenant" states "true"
    And the server setting "GlobalCallerReachesSystemTenant" states "true"
    And the caller is "a global tenant token of a member"
    When the caller reads the item "platform"
    Then the item is read

  Scenario: GlobalWorkloadReachesEveryTenant on alone leaves the system tenant out
    Given the server setting "GlobalWorkloadReachesEveryTenant" states "true"
    And the caller is "a global tenant token of a member"
    When the caller reads the item "platform"
    Then the item is not found

  Scenario Outline: GlobalWorkloadReachesEveryTenant on: a token that is not a member of the global tenant gains nothing
    Given the server setting "GlobalWorkloadReachesEveryTenant" states "true"
    And the caller is "<caller>"
    When the caller reads the item "<item>"
    Then the item is not found

    Examples:
      | caller                                     | item      |
      | a global tenant token of no member         | elsewhere |
      | a workload token stating the global tenant | elsewhere |
      | a run of tenant B                          | own       |
      | a token of tenant B of a global member     | own       |

  Scenario: A setting takes effect without a restart
    Given the caller is "a person with the global claim"
    When the caller reads the item "platform"
    Then the item is not found
    When the server setting "GlobalCallerReachesSystemTenant" states "true"
    And the caller reads the item "platform"
    Then the item is read

  Scenario: A row that is not active states nothing
    Given the server setting "GlobalCallerReachesSystemTenant" states "true" in a row that is not active
    And the caller is "a person with the global claim"
    When the caller reads the item "platform"
    Then the item is not found

  Scenario: With no row, the host's declared value applies
    Given the host declares "GlobalCallerReachesSystemTenant" as true
    And the caller is "a person with the global claim"
    When the caller reads the item "platform"
    Then the item is read

  Scenario: A row wins over the host's declared value
    Given the host declares "GlobalCallerReachesSystemTenant" as true
    And the server setting "GlobalCallerReachesSystemTenant" states "false"
    And the caller is "a person with the global claim"
    When the caller reads the item "platform"
    Then the item is not found

  Scenario Outline: A setting that cannot be read is a failure, never its shipped value
    Given every read of the server settings fails
    And the caller is "<caller>"
    When the caller <does> the item "own"
    Then the answer is the setting read's failure

    Examples:
      | caller                            | does    |
      | a person with the global claim    | reads   |
      | a person with the global claim    | cancels |
      | a global tenant token of a member | reads   |

  Scenario: A setting that states neither true nor false is a failure
    Given the server setting "GlobalCallerReachesSystemTenant" states "yes"
    And the caller is "a person with the global claim"
    When the caller reads the item "own"
    Then the read is refused with the code "OPERATIONS-61001"

  Scenario: A membership that cannot be read is a failure, never "not a member"
    Given the server setting "GlobalWorkloadReachesEveryTenant" states "true"
    And every read of the memberships fails
    And the caller is "a global tenant token of a member"
    When the caller reads the item "own"
    Then the answer is the membership read's failure

  Scenario: GlobalWorkloadReachesEveryTenant on in a host that reads no memberships is a failure
    Given the server setting "GlobalWorkloadReachesEveryTenant" states "true"
    And the host reads no memberships
    And the caller is "a global tenant token of a member"
    When the caller reads the item "own"
    Then the read is refused with the code "OPERATIONS-61002"

  Scenario Outline: A caller no setting can matter to reads no setting
    Given every read of the server settings fails
    And the caller is "<caller>"
    When the caller reads the item "<item>"
    Then the item is read
    And no server setting was read

    Examples:
      | caller            | item      |
      | the system        | platform  |
      | a run of tenant B | elsewhere |

  Scenario Outline: Rows that are not execution items follow only the third setting
    Given the server setting "GlobalWorkloadReachesEveryTenant" states "true"
    And the server setting "GlobalRunReachesSystemTenant" states "true"
    And the server setting "GlobalCallerReachesSystemTenant" states "<third>"
    And the caller is "<caller>"
    When the reach among other rows is asked
    Then the rows of the tenant "<tenant>" are <answer>

    Examples:
      | third | caller                               | tenant   | answer      |
      | false | a person with the global claim       | tenant B | reached     |
      | false | a person with the global claim       | system   | not reached |
      | true  | a person with the global claim       | system   | reached     |
      | true  | a run of the global tenant           | tenant B | not reached |
      | true  | a run of the global tenant           | system   | not reached |
      | true  | a global tenant token of a member    | tenant B | not reached |
      | true  | a caller acting in the system tenant | system   | not reached |
      | false | the system                           | system   | reached     |
      | false | a run of tenant B                    | tenant B | reached     |

  Scenario: At start, each setting that is on is written to the log
    Given the server setting "GlobalRunReachesSystemTenant" states "true"
    When the host reports its widened reach
    Then the report succeeds
    And the log says the setting "GlobalRunReachesSystemTenant" is on
    And the log does not say the setting "GlobalCallerReachesSystemTenant" is on

  Scenario: At start, the workload setting on in a host that reads no memberships is refused
    Given the server setting "GlobalWorkloadReachesEveryTenant" states "true"
    And the host reads no memberships
    When the host reports its widened reach
    Then the report is refused with the code "OPERATIONS-61002"

  Scenario: At start, a setting that cannot be read is a failure
    Given every read of the server settings fails
    When the host reports its widened reach
    Then the report answers the setting read's failure
