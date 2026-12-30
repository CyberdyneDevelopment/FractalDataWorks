@FDW-8590
Feature: A mapped property a read or a save must set and cannot is refused, never skipped
  A generated mapper cannot set an init-only property except by building the whole object. A read copies a domain row's list fields onto the
  implementation record, a page of the domain copies every property of its rows, and a save sets the list fields on a new row. A property the
  mapper cannot set is a coded failure, and a domain refuses an implementation whose types have one when it attaches it, so the host stops at
  start and no read or save loses a value without saying so.

  Scenario: The mapper answers a failure for an init-only property and sets nothing
    When the mapper of a type with an init-only property is asked to set that property
    Then the answer is a failure with the code "MAPPER-60310"
    And the property is not set

  Scenario: The mapper sets a property with a setter and ignores a column the type does not map
    When the mapper of a type with an init-only property is asked to set a property with a setter and a column it does not map
    Then both answers are success
    And the property with a setter is set

  Scenario: The mapper states the properties it cannot set
    When the mapper of a type with an init-only property is asked which properties it cannot set
    Then it states "Label"

  Scenario: A domain refuses an implementation whose list field is init-only
    Given a domain whose record lists a field that its implementation declares init-only
    When it attaches that implementation's provider
    Then the attachment fails with the code SERVICES-60011
    And the refusal states "Tier"

  Scenario: A domain refuses an implementation when its own record has an init-only property
    Given a domain whose record has an init-only property
    When it attaches that implementation's provider
    Then the attachment fails with the code SERVICES-60012
    And the refusal states "Label"
