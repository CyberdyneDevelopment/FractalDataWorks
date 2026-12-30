@FDW-3948 @FDW-9493 @FDW-9495 @FDW-9546 @P0 @DataIntegrity
Feature: An evaluation payload is stored as filter group and condition rows, and read back as the same filter
  What the payload does not state is refused by name, a value the evaluation type reports as a whole number is stored as an Int64, and each rule refers to
  its policy by the policy's Id. The type reads its own members from the configuration object and writes them back as a create states them (FDW-9546).

  Scenario: An evaluation is stored as rows and read back as the same filter
    Given a "ComponentIo" evaluation whose rule fires the policy "page-the-team" when:
      """
      {"logic":"And","nodes":[{"field":"rowsOut","operator":"GreaterThanOrEqual","value":5}]}
      """
    When it is mapped to its rows
    Then it is stored as a "ComponentIo" evaluation of the domain "Evaluation"
    And its one rule, the first, refers to the policy "page-the-team"
    And the rule's one group is a root "All" group holding "rowsOut" "GreaterThanOrEqual" "5" as an "Int64"
    When the rows are read back
    Then the payload is enabled and does not fire on entry
    And the rule refers to the policy "page-the-team"
    And the criteria are an "And" of "rowsOut" at 5

  Scenario: A condition that stands alone is wrapped in an All group
    Given a "ComponentIo" evaluation whose rule fires the policy "page-the-team" when:
      """
      {"field":"rowsOut","operator":"LessThan","value":2}
      """
    When it is mapped to its rows
    Then the rule's one group is a root "All" group holding "rowsOut" "LessThan" "2" as an "Int64"

  @P1
  Scenario: A nested group is a child of its parent and reads back nested
    Given a "ComponentIo" evaluation whose rule fires the policy "page-the-team" when:
      """
      {"logic":"Or","nodes":[{"field":"rowsOut","operator":"Equal","value":1},{"logic":"And","nodes":[{"field":"rowsOut","operator":"GreaterThan","value":9}]}]}
      """
    When it is mapped to its rows
    Then the rule's root group is "Any" and its one child group is "All"
    When the rows are read back
    Then the criteria's nodes are a condition on "rowsOut" and an "And" group

  Scenario Outline: A payload that leaves out what it must state is refused, saying what
    Given a "<type>" evaluation whose rule fires the policy "page-the-team" when:
      """
      <criteria>
      """
    And <change>
    When it is mapped to its rows
    Then it is refused, saying "<words>"

    Examples:
      | type          | criteria                                                                                    | change                    | words        |
      | ComponentIo   | {"logic":"And","nodes":[{"field":"rowsOut","operator":"GreaterThanOrEqual","value":5}]} | it states no isEnabled    | isEnabled    |
      | ComponentIo   | {"logic":"And","nodes":[{"field":"rowsOut","operator":"GreaterThanOrEqual","value":5}]} | it states no firesOnEntry | firesOnEntry |
      | NoSuchType    | {"logic":"And","nodes":[{"field":"rowsOut","operator":"GreaterThanOrEqual","value":5}]} | nothing else is changed   | NoSuchType   |
      | ComponentIo   | {"field":"waitingRuns","operator":"LessThan","value":2}                                     | nothing else is changed   | waitingRuns  |

  Scenario Outline: A comparison the field does not take is refused, saying what it takes
    Given a "ComponentIo" evaluation whose rule fires the policy "page-the-team" when:
      """
      {"field":"rowsOut","operator":"<comparison>","value":2}
      """
    When it is mapped to its rows
    Then it is refused, saying "<comparison>"
    And it is refused, saying "GreaterThanOrEqual"

    Examples:
      | comparison |
      | Contains   |
      | IsNull     |
      | In         |

  Scenario Outline: Criteria that are not a filter are refused with the reason
    Given a "ComponentIo" evaluation whose rule fires the policy "page-the-team" when:
      """
      <criteria>
      """
    When it is mapped to its rows
    Then it is refused, saying "<reason>"

    Examples:
      | criteria                          | reason             |
      | []                                | filter object      |
      | {"logic":"Maybe","nodes":[]}      | neither And nor Or |
      | {"operator":"LessThan","value":2} | names no field     |
      | {"field":"rowsOut","value":2} | names no operator  |

  Scenario: A type's own members are read from the configuration and read back as a create states them
    Given a "PipelineRun" evaluation whose rule fires the policy "page-the-team" when:
      """
      {"field":"consecutiveFailures","operator":"GreaterThanOrEqual","value":3}
      """
    And its configuration is:
      """
      {"outcomes":["Failed","TimedOut"]}
      """
    When it is mapped to its rows
    Then it is stored as a "PipelineRun" evaluation of the domain "Evaluation"
    And it counts the outcomes "Failed, TimedOut", each a row of its own
    When the rows are read back
    Then the configuration reads back as:
      """
      {"outcomes":["Failed","TimedOut"]}
      """

  Scenario Outline: A configuration its type cannot read is refused, saying which member and why
    Given a "PipelineRun" evaluation whose rule fires the policy "page-the-team" when:
      """
      {"field":"consecutiveFailures","operator":"GreaterThanOrEqual","value":3}
      """
    And its configuration is:
      """
      <configuration>
      """
    When it is mapped to its rows
    Then it is refused with the code "EvaluationConfigurationInvalid", saying "<words>"

    Examples:
      | configuration                          | words                                      |
      | {}                                     | 'Outcomes' is required                     |
      | {"outcomes":["Failed"],"window":3}     | 'window' is not one the type PipelineRun takes |
      | {"outcomes":"Failed"}                  | 'Outcomes' is not a list of texts          |
      | {"outcomes":["Sideways"]}              | states 'Sideways', which is not one of     |
      | ["Failed"]                             | 'configuration' is not an object           |

  @P1 @Logging
  Scenario: A request that states no isEnabled is refused, and the refusal is logged
    Given a "ComponentIo" evaluation whose rule fires the policy "page-the-team" when:
      """
      {"field":"rowsOut","operator":"LessThan","value":2}
      """
    And it states no isEnabled
    When it is mapped to its rows
    Then it is refused, and the line "EvaluationInvalid" is the only line written
