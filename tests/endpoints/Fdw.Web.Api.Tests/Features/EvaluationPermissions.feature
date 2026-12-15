@FDW-9867 @P0 @Quality
Feature: Each evaluation type states the permissions its evaluations take
  A quality check is read, written and deleted with the quality rules' permissions, every other evaluation with the evaluations permissions. A route admits a
  caller that holds any one type's permission and then holds the call to the permission of the type it acts on.

  Scenario: Each type states its permissions
    Then the types state these permissions:
      | type             | read               | write               | delete               |
      | QualityNotNull   | quality/rules:read | quality/rules:write | quality/rules:delete |
      | HclLcl           | evaluations:read   | evaluations:write   | evaluations:write    |
      | ExecutionMonitor | evaluations:read   | evaluations:write   | evaluations:write    |

  Scenario: The policy of a route admits any one of the types' permissions
    Then the read policy over the types "QualityNotNull, HclLcl, ExecutionMonitor" is "evaluations:read|quality/rules:read"
    And the delete policy over the types "QualityNotNull" is "quality/rules:delete"

  Scenario Outline: A call is held to the permission of the evaluation's type
    Given a caller who holds "<held>"
    When the caller asks to <act> an evaluation of the type "<type>"
    Then the call is admitted: <admitted>

    Examples:
      | held                                    | act    | type           | admitted |
      | quality/rules:read, quality/rules:write | write  | QualityNotNull | true     |
      | quality/rules:read, quality/rules:write | write  | HclLcl         | false    |
      | quality/rules:read, quality/rules:write | delete | QualityNotNull | false    |
      | quality/rules:read                      | read   | QualityNotNull | true     |
      | quality/rules:read                      | write  | QualityNotNull | false    |
      | quality/rules:read                      | read   | HclLcl         | false    |
      | evaluations:read, evaluations:write     | write  | QualityNotNull | false    |
      | evaluations:read, evaluations:write     | delete | HclLcl         | true     |

  Scenario: A refusal states the permission the type needs
    Given a caller who holds "quality/rules:read"
    When the caller asks to write an evaluation of the type "QualityNotNull"
    Then the refusal states the permission "quality/rules:write" and is answered 403

  Scenario: A list keeps the types the caller may read
    Given a caller who holds "quality/rules:read"
    Then of the types "QualityNotNull, HclLcl" the caller reads "QualityNotNull"
