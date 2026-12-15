@FDW-8295 @FDW-8308 @FDW-8314
Feature: A domain that cannot attach an implementation stops the host at start
  The configuration save, and the read with children, walk every child list of an implementation's configuration through the list type's mapper
  and its save command, for every list, empty or not. A list whose type has no command makes every save of its parent fail with SERVICES-61001,
  which is how the federation options of the Federated and Graph data sets were found on a host (FDW-8295). A domain checks each implementation
  as it attaches it and refuses one it cannot save or read, with a coded message, and never throws. It records the refusal, so a later use of
  the implementation answers why it was refused. Each collection builds the domain providers it declares when the host starts and returns
  their refusals, so the host stops there instead of at the domain's first save or read.

  Scenario: The check walks every child list of the Federated data set, and the lists of those lists
    When the child lists of the Federated data set configuration are checked
    Then the check succeeds
    And the lists walked include "FederatedDataSetConfiguration.FederationOptions -> DataSetFederationOptionConfiguration"
    And the lists walked include "DataSetJoinConfiguration.Columns -> DataSetJoinColumnConfiguration"

  Scenario: A domain attaches implementations whose child lists all have a mapper and a save command
    Given a data set domain
    When it attaches the Federated and Graph data set providers
    Then every attachment succeeds

  Scenario: A domain refuses an implementation with a child list that has no save command, and answers the refusal when it is used
    Given a domain whose implementation has a child list with no save command
    When it attaches that implementation's provider
    Then the attachment fails with the code SERVICES-60005
    And the refusal states "OrphanListConfiguration.Orphans -> OrphanChildConfiguration"
    And a use of the implementation answers SERVICES-60005, not that nothing is registered

  Scenario: A domain refuses an implementation whose configuration type has no mapper
    Given a domain whose implementation's configuration type has no mapper
    When it attaches that implementation's provider
    Then the attachment fails with the code SERVICES-60007
    And the refusal states "TestUnmappedRootConfiguration"

  Scenario: A domain refuses a stand-in that states no configuration type, and does not throw
    Given a domain attaching a stand-in provider that states no configuration type
    When it attaches that implementation's provider
    Then the attachment fails with the code SERVICES-60006

  Scenario: The start check stops a host whose domain refused an attach
    Given a host whose domain provider attaches an implementation with a child list that has no save command
    When the host's declared domain providers are checked at start
    Then the start fails with the code SERVICES-60005

  Scenario: The start check states a domain provider that cannot be built, and does not throw
    Given a host whose domain provider needs a service the host does not register
    When the host's declared domain providers are checked at start
    Then the start fails with the code ABSTRACTIONS3-11067
    And the start refusal states "StartCheckDomainProvider"

  Scenario: The start check states a declared domain provider the host does not register
    Given a host that declares a domain provider it does not register
    When the host's declared domain providers are checked at start
    Then the start fails with the code ABSTRACTIONS3-11066

  Scenario: A host whose domain accepted every attach starts
    Given a host whose domain provider attaches the Federated data set provider
    When the host's declared domain providers are checked at start
    Then the start succeeds
