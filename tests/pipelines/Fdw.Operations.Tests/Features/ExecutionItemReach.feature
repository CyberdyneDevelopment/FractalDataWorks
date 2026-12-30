@FDW-7989 @FDW-1073 @P0 @Security
Feature: Who reaches an execution item
  Every execution item belongs to one tenant. A run acting in the global tenant reads the items of every tenant but the system tenant, as the
  database's tenant rule lets such a run read rows, and changes only its own tenant's items. Every other caller reaches what it reached before.
  An item is never recorded with the empty tenant, and nothing new is recorded under one that was (FDW-7989).

  Background:
    Given the execution items
      | item       | tenant   |
      | own        | global   |
      | elsewhere  | tenant B |
      | unrecorded | empty    |
      | platform   | system   |

  Scenario Outline: A run acting in the global tenant reads an item of any tenant but the system tenant
    Given the caller is "<caller>"
    When the caller reads the item "<item>"
    Then the item is read

    Examples:
      | caller                               | item       |
      | a run of the global tenant           | own        |
      | a run of the global tenant           | elsewhere  |
      | a run of the global tenant           | unrecorded |
      | the relayed view of the global tenant | elsewhere  |
      | the relayed view of the global tenant | unrecorded |

  Scenario Outline: Every other read reaches no more than before
    Given the caller is "<caller>"
    When the caller reads the item "<item>"
    Then the item is not found

    Examples:
      | caller                                     | item       |
      | a run of the global tenant                 | platform   |
      | the relayed view of the global tenant      | platform   |
      | a run of tenant B                          | own        |
      | a run of tenant B                          | unrecorded |
      | a workload token stating the global tenant | elsewhere  |
      | a workload token stating the global tenant | unrecorded |

  Scenario Outline: A run acting in the global tenant changes only its own tenant's items
    Given the caller is "a run of the global tenant"
    When the caller cancels the item "<item>"
    Then the cancel is <answer>

    Examples:
      | item       | answer                       |
      | own        | written                      |
      | elsewhere  | refused as not found, unwritten |
      | unrecorded | refused as not found, unwritten |

  Scenario: The events of another tenant's item are read by a run of the global tenant
    Given the caller is "a run of the global tenant"
    When the caller reads the events of the item "elsewhere"
    Then the events of the item are read

  Scenario Outline: A list reaches the same items as a read
    Given the caller is "<caller>"
    When the caller lists the executions
    Then the list holds the items "<items>"

    Examples:
      | caller                     | items                       |
      | a run of the global tenant | own, elsewhere, unrecorded  |
      | a run of tenant B          | elsewhere                   |
      | the system                 | own, elsewhere, unrecorded, platform |

  Scenario: The children of an item are read across tenants by a run of the global tenant
    Given the caller is "a run of the global tenant"
    And the item "elsewhere" has a child "step" in tenant B
    When the caller lists the children of the item "elsewhere"
    Then the list holds the items "step"

  Scenario: An item is never recorded with the empty tenant
    Given the caller is "the system"
    When the caller records a root item for the tenant "empty"
    Then the record is refused with the code "OPERATIONS-21007"
    And nothing is recorded

  Scenario: Nothing new is recorded under an item that was recorded with the empty tenant
    Given the caller is "a run of the global tenant"
    When the caller records an item under the item "unrecorded" for the tenant "global"
    Then the record is refused with the code "OPERATIONS-91003"
    And nothing is recorded

  Scenario Outline: Each tenant refusal says whose mistake it is, so a route answers it with the right status
    Given the caller is "<caller>"
    When the caller records <record>
    Then the record is refused with the code "<code>"
    And the refusal is answered with the HTTP status <status>

    Examples: the caller's mistakes: the tenant comes from the request or the caller's token
      | caller                     | record                                                      | code             | status |
      | the system                 | a root item for the tenant "empty"                          | OPERATIONS-21007 | 400    |
      | the system                 | a root item stating no tenant                               | OPERATIONS-21004 | 400    |
      | a run of tenant B          | a root item for the tenant "global"                         | OPERATIONS-21006 | 400    |

    Examples: the host owner's: an item a host's trigger recorded without a tenant before 1.7.0
      | caller                     | record                                                      | code             | status |
      | a run of the global tenant | an item under the item "unrecorded" for the tenant "global" | OPERATIONS-91003 | 500    |

  Scenario: A run of the global tenant records nothing into another tenant's run
    Given the caller is "a run of the global tenant"
    When the caller records an item under the item "elsewhere" stating no tenant
    Then the record is refused with the code "OPERATIONS-21006"
    And nothing is recorded

  Scenario: A run of the global tenant records under its own item, in its own tenant
    Given the caller is "a run of the global tenant"
    When the caller records an item under the item "own" for the tenant "global"
    Then the item is recorded in the tenant "global" under the item "own"

  Scenario Outline: A read that fails is passed up, never answered as not found
    Given the caller is "a run of the global tenant"
    And every read of the store fails
    When the caller <does>
    Then the answer is the store's failure

    Examples:
      | does                                       |
      | cancels the item "own"                     |
      | reads the events of the item "own"         |
      | records an item under the item "own" for the tenant "global" |
      | completes the item "own"                   |
