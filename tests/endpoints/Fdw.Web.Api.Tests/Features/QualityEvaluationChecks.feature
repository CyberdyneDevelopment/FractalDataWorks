@FDW-9497 @P0 @Quality
Feature: A Quality evaluation checks a read of a data set
  Each of the nine Quality evaluation types refuses a configuration it cannot check before anything is stored, and each type's evaluator gives one verdict over
  a read of a data set: passed, failed, or not judged with its reason. A check that could not judge the rows is never a pass.

  Scenario: The nine Quality types judge a read of a data set, attach only at a data set and state the settings each takes
    When the Quality evaluation types are read
    Then they are these, each judging "DataSetRead" and attaching only at "DataSet":
      | type                        | settings                           |
      | QualityCustomExpression     | Expression                         |
      | QualityDistinctCountInRange | FieldName, MinCount, MaxCount      |
      | QualityInRange              | FieldName, MinValue, MaxValue      |
      | QualityInReferenceSet       | FieldName, Values                  |
      | QualityMatchesPattern       | FieldName, Pattern, MatchTimeoutMs |
      | QualityNotNull              | FieldName                          |
      | QualityNullPercentageBelow  | FieldName, MaxPercentage           |
      | QualityRowCountInRange      | MinRows, MaxRows                   |
      | QualityUnique               | FieldName                          |
    And every one of them states the required setting "Severity", with the choices "Error, Info, Warning"

  Scenario Outline: Each type checks the rows read and counts the rows that break it
    Given a "<type>" evaluation with the settings "<settings>"
    When it checks the values "<values>" of the field "Value"
    Then the check is "<outcome>" with <passed> passed, <failed> failed and <skipped> skipped

    Examples:
      | type                        | settings                                | values                 | outcome | passed | failed | skipped |
      | QualityNotNull              | FieldName=Value                         | a, b, c                | Passed  | 3      | 0      | 0       |
      | QualityNotNull              | FieldName=Value                         | a, (null), (blank), d  | Failed  | 2      | 2      | 0       |
      | QualityUnique               | FieldName=Value                         | a, b, a, a             | Failed  | 2      | 2      | 0       |
      | QualityUnique               | FieldName=Value                         | a, (null), a, (null)   | Failed  | 3      | 1      | 0       |
      | QualityInRange              | FieldName=Value; MinValue=0; MaxValue=10 | 5, 11, -1, x, 10      | Failed  | 2      | 3      | 0       |
      | QualityMatchesPattern       | FieldName=Value; Pattern=^[A-Z]{3}$     | BUF, buf, MIAMI        | Failed  | 1      | 2      | 0       |
      | QualityInReferenceSet       | FieldName=Value; Values=AFC,NFC         | AFC, NFC, XFL          | Failed  | 2      | 1      | 0       |
      | QualityDistinctCountInRange | FieldName=Value; MinCount=2; MaxCount=3 | a, b, a                | Passed  | 3      | 0      | 0       |
      | QualityDistinctCountInRange | FieldName=Value; MaxCount=1             | a, b, a                | Failed  | 0      | 3      | 0       |
      | QualityRowCountInRange      | MinRows=1; MaxRows=2                    | a, b, c                | Failed  | 0      | 3      | 0       |
      | QualityNullPercentageBelow  | FieldName=Value; MaxPercentage=50       | a, (null), b, c        | Passed  | 4      | 0      | 0       |
      | QualityNullPercentageBelow  | FieldName=Value; MaxPercentage=20       | a, (null), b, c        | Failed  | 0      | 4      | 0       |

  Scenario Outline: A check over the whole read measures the value its rules compare
    Given a "<type>" evaluation with the settings "<settings>"
    When it checks the values "<values>" of the field "Value"
    Then it measured "<fact>" as <value> over <rows> rows

    Examples:
      | type                        | settings                          | values          | fact           | value | rows |
      | QualityDistinctCountInRange | FieldName=Value; MaxCount=5       | a, b, a, c      | distinctCount  | 3     | 4    |
      | QualityNullPercentageBelow  | FieldName=Value; MaxPercentage=50 | a, (null), b, c | nullPercentage | 25    | 4    |
      | QualityNotNull              | FieldName=Value                   | a, (blank), c   | violations     | 1     | 3    |

  Scenario Outline: A check that cannot judge the read says why and passes nothing
    Given a "<type>" evaluation with the settings "<settings>"
    When it checks the values "<values>" of the field "Value"
    Then the check is "NotJudged" with 0 passed, 0 failed and <skipped> skipped
    And it was not judged because "<reason>"

    Examples:
      | type                       | settings                          | values | reason                 | skipped |
      | QualityCustomExpression    | Expression=Value > 0              | 1, 2   | ExpressionNotSupported | 2       |
      | QualityNullPercentageBelow | FieldName=Value; MaxPercentage=50 | (none) | NoRowsToMeasure        | 0       |

  Scenario Outline: A configuration its type cannot check is refused before anything is stored
    Given a "<type>" evaluation of the severity "<severity>" with the settings "<settings>"
    When the evaluation is built
    Then it is refused with the code "<code>"

    Examples:
      | type                        | severity | settings                                      | code             |
      | QualityNotNull              | Fatal    | FieldName=Value                               | OPS-20020        |
      | QualityNotNull              | Warning  | (none)                                        | OPS-20020        |
      | QualityNotNull              | Warning  | FieldName=                                    | QUALITY-22002    |
      | QualityNotNull              | Warning  | FieldName=Value; Pattern=^a                   | OPS-20020        |
      | QualityInRange              | Warning  | FieldName=Value                               | QUALITY-22003    |
      | QualityInRange              | Warning  | FieldName=Value; MinValue=ten                 | QUALITY-22004    |
      | QualityInRange              | Warning  | FieldName=Value; MinValue=10; MaxValue=1      | QUALITY-22005    |
      | QualityMatchesPattern       | Warning  | FieldName=Value                               | OPS-20020        |
      | QualityMatchesPattern       | Warning  | FieldName=Value; Pattern=                     | QUALITY-22006    |
      | QualityMatchesPattern       | Warning  | FieldName=Value; Pattern=([a-z                | QUALITY-22007    |
      | QualityMatchesPattern       | Warning  | FieldName=Value; Pattern=^a; MatchTimeoutMs=0 | QUALITY-22012    |
      | QualityInReferenceSet       | Warning  | FieldName=Value                               | OPS-20020        |
      | QualityInReferenceSet       | Warning  | FieldName=Value; Values=                      | QUALITY-22008    |
      | QualityNullPercentageBelow  | Warning  | FieldName=Value; MaxPercentage=120            | QUALITY-22009    |
      | QualityNullPercentageBelow  | Warning  | FieldName=Value                               | OPS-20020        |
      | QualityCustomExpression     | Warning  | (none)                                        | OPS-20020        |
      | QualityCustomExpression     | Warning  | Expression=                                   | QUALITY-22010    |
      | QualityRowCountInRange      | Warning  | MinRows=-1                                    | QUALITY-22013    |
      | QualityRowCountInRange      | Warning  | MinRows=many                                  | OPS-20020        |
      | QualityRowCountInRange      | Warning  | (none)                                        | QUALITY-22003    |
      | QualityDistinctCountInRange | Warning  | FieldName=Value; MinCount=5; MaxCount=2       | QUALITY-22005    |
