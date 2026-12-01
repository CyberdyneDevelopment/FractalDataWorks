@FDW-7454 @FDW-6340 @P1 @CoreFramework
Feature: Rule paths
  A stored rule path names its levels from the root, down through the layers to a kind. It resolves to the kind, or it is refused with one numbered code for each reason.
  Levels are separated by a colon. Converted from RulePathTests (12 tests; the seven refusals are the examples of one Scenario Outline).

  Scenario: The path of the In kind resolves to the kind
    Given the rule path "DataConfigurationRules:Comparison:In"
    When the path is resolved for the method "To"
    Then the path resolves to the In comparison, called by the method "To"

  Scenario: Path names are matched without regard to case
    Given the rule path "dataconfigurationrules:comparison:in"
    When the path is resolved for the method "To"
    Then the path resolves

  Scenario: The comparison layer holds the nine kinds
    Then the comparison layer holds the kinds "In, NotIn, Equal, NotEqual, GreaterThan, GreaterThanOrEqual, LessThan, LessThanOrEqual, Between"

  Scenario Outline: Each kind states how many values it takes
    Given the rule path "DataConfigurationRules:Comparison:<kind>"
    When the path is resolved for the method "To"
    Then the kind takes from <minimum> to <maximum> values

    Examples:
      | kind               | minimum | maximum |
      | In                 | 1       | any     |
      | NotIn              | 1       | any     |
      | Equal              | 1       | 1       |
      | NotEqual           | 1       | 1       |
      | GreaterThan        | 1       | 1       |
      | GreaterThanOrEqual | 1       | 1       |
      | LessThan           | 1       | 1       |
      | LessThanOrEqual    | 1       | 1       |
      | Between            | 2       | 2       |

  Scenario: An empty path is refused at the first level
    Given an empty rule path
    When the path is resolved for the method "To"
    Then it is refused with the code "DataOptionPathLevelNotFound" numbered 30001

  Scenario Outline: A path that does not resolve is refused with the code of its reason
    Given the rule path "<path>"
    When the path is resolved for the method "<method>"
    Then it is refused with the code "<code>" numbered <number>

    Examples:
      | situation                                    | path                                        | method | code                            | number |
      | the path does not start at the root          | DataOptions:SelectList:Include              | To     | DataOptionPathLevelNotFound     | 30001  |
      | a level names nothing                        | DataConfigurationRules:NoSuchLayer:In       | To     | DataOptionPathLevelNotFound     | 30001  |
      | a kind names nothing                         | DataConfigurationRules:Comparison:Like      | To     | DataOptionPathLevelNotFound     | 30001  |
      | the path stops at a layer with layers below  | DataConfigurationRules:Comparison           | To     | DataOptionPathEndsBeforeKind    | 20002  |
      | the path stops at the root                   | DataConfigurationRules                      | To     | DataOptionPathEndsBeforeKind    | 20002  |
      | the path goes on below a kind                | DataConfigurationRules:Comparison:In:Extra  | To     | DataOptionPathContinuesPastKind | 20003  |
      | the kind does not have the method            | DataConfigurationRules:Comparison:In        | Add    | DataOptionMethodNotFound        | 30004  |
