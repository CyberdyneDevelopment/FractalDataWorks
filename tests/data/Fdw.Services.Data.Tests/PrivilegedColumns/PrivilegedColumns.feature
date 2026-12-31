@FDW-8718
Feature: A privileged column is returned only to a read that asks for it and is allowed to
  A column typed Privileged (the tenant) is more than metadata. A read that asks for metadata never returns it. A read returns it only when it returns the
  Privileged datum type or projects the column by name, and the data gateway admits that read only for the system context or a caller that holds the
  permission the gateway's PrivilegedReadPermission names. A gateway that names none refuses the read: there is no default permission.

  Background:
    Given an orders container whose TenantId is typed Privileged, CreatedBy Metadata and Notes Descriptive

  Scenario: A plain read returns neither the privileged, the metadata nor the descriptive column
    When a read asks for nothing extra
    Then the columns the read returns are "Id, Name"

  Scenario: Asking for metadata does not return the privileged column
    When a read asks for metadata
    Then the columns the read returns are "Id, Name, CreatedBy"

  Scenario: Asking for everything but privileged does not return the privileged column
    When a read asks for metadata, descriptions and keys
    Then the columns the read returns are "Id, Name, CreatedBy, Notes"

  Scenario: Asking for the privileged columns returns them and no metadata
    When a read asks for the privileged columns
    Then the columns the read returns are "Id, Name, TenantId"

  Scenario: Returning datum types returns exactly those
    When a read returns the datum types "Metadata"
    Then the columns the read returns are "CreatedBy"

  Scenario: Leaving a datum type out only narrows the default
    When a read leaves out the datum types "Identifier"
    Then the columns the read returns are "Name"

  Scenario: Leaving out another datum type never returns the privileged column
    When a read leaves out the datum types "Descriptive, Metadata"
    Then the columns the read returns are "Id, Name"

  Scenario: Returning the privileged datum type among others needs the permission
    Given the gateway names "tenants:read-privileged" as the permission for a privileged read
    And the caller holds "orders:read"
    When the caller reads returning the datum types "Attribute, Privileged" through the gateway
    Then the read is refused with code "DATA-101030"
    And the read did not reach the connection

  Scenario: Leaving a datum type out needs no permission
    Given the gateway names "tenants:read-privileged" as the permission for a privileged read
    And the caller holds "orders:read"
    When the caller reads leaving out the datum types "Descriptive" through the gateway
    Then the read reached the connection

  Scenario: A read that states both lists is refused, for the system context too
    Given the caller is the system context
    When the caller reads returning "Attribute" and leaving out "Metadata" through the gateway
    Then the read is refused with code "DATUMREAD-20001"
    And the read did not reach the connection

  Scenario: A read that states a datum type that is not a datum type is refused, for the system context too
    Given the caller is the system context
    When the caller reads returning an invented datum type through the gateway
    Then the read is refused with code "DATUMREAD-21002"
    And the read did not reach the connection

  Scenario: A caller who holds the permission reads the privileged column
    Given the gateway names "tenants:read-privileged" as the permission for a privileged read
    And the caller holds "tenants:read-privileged"
    When the caller reads asking for the privileged columns through the gateway
    Then the read reached the connection

  Scenario: A caller who holds every action on the resource reads the privileged column
    Given the gateway names "tenants:read-privileged" as the permission for a privileged read
    And the caller holds "tenants:*"
    When the caller reads asking for the privileged columns through the gateway
    Then the read reached the connection

  Scenario: A caller who does not hold the permission is refused and the connection is not reached
    Given the gateway names "tenants:read-privileged" as the permission for a privileged read
    And the caller holds "orders:read"
    When the caller reads asking for the privileged columns through the gateway
    Then the read is refused with code "DATA-101030"
    And the read did not reach the connection

  Scenario: A projection that names the privileged column is a request for it
    Given the gateway names "tenants:read-privileged" as the permission for a privileged read
    And the caller holds "orders:read"
    When the caller reads projecting "TenantId" through the gateway
    Then the read is refused with code "DATA-101030"
    And the read did not reach the connection

  Scenario: A gateway that names no permission refuses the read
    Given the gateway names no permission for a privileged read
    And the caller holds "tenants:read-privileged"
    When the caller reads asking for the privileged columns through the gateway
    Then the read is refused with code "DATA-91030"
    And the read did not reach the connection

  Scenario: A read with no caller established is refused
    Given the gateway names "tenants:read-privileged" as the permission for a privileged read
    And no caller is established
    When the caller reads asking for the privileged columns through the gateway
    Then the read is refused with code "DATA-51030"

  Scenario: The system context reads the privileged column
    Given the gateway names no permission for a privileged read
    And the caller is the system context
    When the caller reads asking for the privileged columns through the gateway
    Then the read reached the connection

  Scenario: A filter on the privileged column needs no permission, since it selects nothing
    Given the gateway names "tenants:read-privileged" as the permission for a privileged read
    And the caller holds "orders:read"
    When the caller reads filtering on "TenantId" through the gateway
    Then the read reached the connection

  Scenario: An order on the privileged column needs no permission, since it selects nothing
    Given the gateway names "tenants:read-privileged" as the permission for a privileged read
    And the caller holds "orders:read"
    When the caller reads ordered by "TenantId" through the gateway
    Then the read reached the connection

  Scenario: The privileged datum type is not returned by default
    Then no shipped datum type returns the privileged column by default

  Scenario: A read that asks for metadata needs no permission
    Given the gateway names "tenants:read-privileged" as the permission for a privileged read
    And the caller holds "orders:read"
    When the caller reads asking for metadata through the gateway
    Then the read reached the connection
