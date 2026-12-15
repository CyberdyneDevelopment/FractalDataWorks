@FDW-4046 @FDW-9493 @P1 @Etl
Feature: The validators of an evaluation's rules refuse a field left out and a name the collections do not hold
  A rule refers to its policy by Id and states nothing else about what it does; whether that policy can act on the evaluation's subject is checked where
  the evaluation is written, against the policy itself. (FDW-9589: the 1.8.0 evaluation and its parameters are gone; a typed evaluation's own members
  are checked by its type, EvaluationMapper.feature.)

  Scenario: A rule that refers to a policy passes
    Given a rule that refers to a policy
    When the rule is validated
    Then it passes

  Scenario: A rule that refers to no policy is refused, since none is assumed
    Given a rule that refers to no policy
    When the rule is validated
    Then it is refused for "PolicyId"

  Scenario Outline: A filter group needs All or Any, and a real parent
    Given a filter group whose operator is "<operator>" and whose parent is <parent>
    When the filter group is validated
    Then it <answer>

    Examples:
      | operator | parent       | answer                         |
      | All      | none         | passes                         |
      |          | none         | is refused for "Operator"      |
      | Some     | none         | is refused for "Operator"      |
      | All      | the empty Id | is refused for "ParentGroupId" |

  Scenario Outline: A condition without a field, a known operator, a data type and a readable value is refused
    Given a condition on "<field>" compared by "<operator>" with the value <value> of the data type "<data type>"
    When the condition is validated
    Then it <answer>

    Examples:
      | field               | operator           | value  | data type | answer                     |
      | consecutiveFailures | GreaterThanOrEqual | "3"    | Int64     | passes                     |
      |                     | GreaterThan        | "3"    | Int64     | is refused for "FieldName" |
      | rejected            |                    | "3"    | Int64     | is refused for "Operator"  |
      | rejected            | Nearly             | "3"    | Int64     | is refused for "Operator"  |
      | rejected            | In                 | "3"    | Int64     | is refused for "Operator"  |
      | rejected            | GreaterThan        | "3"    |           | is refused for "DataType"  |
      | rejected            | GreaterThan        | "3"    | Decimal   | is refused for "DataType"  |
      | rejected            | GreaterThan        | none   | Int64     | is refused for "Value"     |
      | rejected            | GreaterThan        | "many" | Int64     | is refused for "Value"     |
