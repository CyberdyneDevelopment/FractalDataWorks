@FDW-9499 @Evaluations
Feature: The kinds of value an evaluation field holds, and the comparisons each accepts
  A field's comparisons come from its kind, an option of EvaluationValueKinds, and are names of FilterOperators options.
  A kind with an order is compared by order, a text by its content, and a value with no order only for equality.

  @P1
  Scenario: Every comparison a kind offers is a FilterOperators option
    Then every comparison of every value kind is a FilterOperators option

  @P1
  Scenario Outline: Each kind offers the comparisons of its value
    Then the value kind "<kind>" holds a "<type>" and offers "<comparisons>"

    Examples:
      | kind     | type           | comparisons                                                                   |
      | Count    | Int64          | Equal, NotEqual, GreaterThan, GreaterThanOrEqual, LessThan, LessThanOrEqual   |
      | Number   | Double         | Equal, NotEqual, GreaterThan, GreaterThanOrEqual, LessThan, LessThanOrEqual   |
      | Duration | TimeSpan       | Equal, NotEqual, GreaterThan, GreaterThanOrEqual, LessThan, LessThanOrEqual   |
      | Moment   | DateTimeOffset | Equal, NotEqual, GreaterThan, GreaterThanOrEqual, LessThan, LessThanOrEqual   |
      | Text     | String         | Equal, NotEqual, Contains, StartsWith, EndsWith                               |
      | Flag     | Boolean        | Equal, NotEqual                                                               |
      | Identity | Guid           | Equal, NotEqual                                                               |

  @P1
  Scenario Outline: A field reads its comparisons and its value type from its kind
    Given a field "<field>" of the value kind "<kind>"
    Then the field offers "<offered>" and not "<withheld>"
    And the field's value type is the kind's

    Examples:
      | field  | kind  | offered     | withheld    |
      | rowsIn | Count | GreaterThan | Contains    |
      | state  | Text  | Contains    | GreaterThan |
      | ok     | Flag  | Equal       | GreaterThan |
