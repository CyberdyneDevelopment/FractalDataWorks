@FDW-6120 @FDW-6271 @FDW-9493 @FDW-9497 @Descriptions
Feature: The description types this package ships, and who reads a description of each

  # Each domain of FDW-6208 that moves its description into the descriptions table adds its own type here, in the commit that adds the type (FDW-6271).
  @P1
  Scenario: The shipped types are the ones the moved domains declare
    Then the description types are, in order:
      | type                       |
      | AuthenticationFlow         |
      | Calculation                |
      | CalculationVersion         |
      | CatalogCategory            |
      | Connection                 |
      | DataConfigurationRule      |
      | DataConfigurationRuleValue |
      | DataContainer              |
      | DataContainerField         |
      | DataContainerKey           |
      | DataPath                   |
      | DataSet                    |
      | DataSetAggregate           |
      | DataSetAnnotation          |
      | DataSetAnnotationField     |
      | DataSetField               |
      | DataSetJoin                |
      | DataSetSample              |
      | DataStore                  |
      | Evaluation                 |
      | Identity                   |
      | Messaging                  |
      | Notification               |
      | NotificationList           |
      | NotificationRule           |
      | OrchestrationNode          |
      | OrganizationRole           |
      | Permission                 |
      | Pipeline                   |
      | PipelineParameter          |
      | Policy                     |
      | QualityInReferenceSetValue |
      | Role                       |
      | Schedule                   |
      | SecretManager              |
      | ServerSetting              |
      | SqlScript                  |
      | Tag                        |
      | Theme                      |
      | TokenManager               |
      | Transformation             |
      | WebhookTrigger             |
      | Workspace                  |

  @P0
  Scenario Outline: A policy's and an evaluation's description is read by whoever reads evaluations, and has no owner
    Then a description of the type "<type>" is read with "<permission>" and has no owner

    Examples:
      | type       | permission       |
      | Policy     | evaluations:read |
      | Evaluation | evaluations:read |

  @P0
  Scenario: An allowed value's description of an InReferenceSet quality evaluation is read by whoever reads evaluations, and is owned by the evaluation
    Then a description of the type "QualityInReferenceSetValue" is read with "evaluations:read" and has an owner
