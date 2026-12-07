@FDW-8719
Feature: An update chooses its fields by column list, datum type list or all
  A read returns only the fields its datum types say, so a record read and written back holds defaults where the read withheld a field (FDW-8698).
  An update states which fields it writes: columns, datum types, or all, and says whether a null value on the record is written. The null handling
  has no default: a selection cannot be made without one.

  Background:
    Given a container whose updatable fields are:
      | field         | datum type  |
      | State         | NotYetTyped |
      | Priority      | NotYetTyped |
      | TenantId      | Metadata    |
      | ResultMessage | Descriptive |
      | Notes         | Descriptive |
    And a record read from it that carries every field, with these values:
      | field         | value   |
      | State         | Running |
      | Priority      | 3       |
      | TenantId      | tenant  |
      | ResultMessage | ok      |
      | Notes         | null    |

  Scenario: A datum type list writes all and only the columns of those types
    When an update selects the datum types "Descriptive" and writes a null value
    Then it writes the fields "ResultMessage, Notes"

  Scenario: A list of two datum types writes the columns of both
    When an update selects the datum types "Descriptive, Metadata" and writes a null value
    Then it writes the fields "TenantId, ResultMessage, Notes"

  Scenario: Columns and datum types together write the union
    When an update selects the columns "State" and the datum types "Metadata" and writes a null value
    Then it writes the fields "State, TenantId"

  Scenario: Skipping a null leaves the column whose value on the record is null unwritten
    When an update selects the datum types "Descriptive" and skips a null value
    Then it writes the fields "ResultMessage"

  Scenario: Writing a null writes the column whose value on the record is null
    When an update selects the columns "State, Notes" and writes a null value
    Then it writes the fields "State, Notes"

  Scenario: All writes every updatable column the record carries
    When an update selects all fields and writes a null value
    Then it writes the fields "State, Priority, TenantId, ResultMessage, Notes"

  Scenario: All is not refused for carrying fields a plain read withholds
    When an update selects all fields and skips a null value
    Then it is not refused
    And it writes the fields "State, Priority, TenantId, ResultMessage"

  Scenario: An update that states no selection is refused as before when its record carries a withheld field
    When an update states no fields
    Then it is refused saying "TenantId"

  Scenario: Columns stated the shipped way are unchanged
    When an update states the columns "State, Priority" the shipped way
    Then it writes the fields "State, Priority"

  Scenario: A datum type the platform does not have is refused
    When an update selects the datum types "Colourful" and writes a null value
    Then it is refused saying "Colourful"

  Scenario: A selection that leaves nothing to write is refused, never run as an empty update
    When an update selects the columns "Notes" and skips a null value
    Then it is refused saying "nothing"

  Scenario: Stating the columns the shipped way and a selection together is refused
    When an update states the columns "State" the shipped way and also selects all fields and writes a null value
    Then it is refused saying "one"

  Scenario: A connection that writes whole records refuses a stated selection
    When an update selects all fields and writes a null value
    Then a connection that writes whole records refuses it
