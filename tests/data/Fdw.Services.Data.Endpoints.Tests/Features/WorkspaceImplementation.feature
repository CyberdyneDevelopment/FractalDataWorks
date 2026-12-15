@FDW-9443
Feature: A workspace's implementation is stated when it is made and never changed
  A workspace is a DataWorkspace or a DataDevelopmentWorkspace. An update may leave the implementation out, or state the one the workspace has, and changes nothing about it;
  stating another is refused and nothing is saved. A workspace whose row names no registered implementation is refused where it is read, never read as another type.

  Background:
    Given a workspace that owns a container of a shared data store

  Scenario Outline: An update that leaves the implementation alone is made
    Given the workspace names the implementation "<stored>"
    When a workspace member <update>
    Then the update is made and answers 200

    Examples:
      | stored                   | update                                                  |
      | DataDevelopmentWorkspace | changes it and leaves the implementation out            |
      | DataWorkspace            | changes it and leaves the implementation out            |
      | DataDevelopmentWorkspace | states the implementation "DataDevelopmentWorkspace"   |
      | DataWorkspace            | states the implementation "DataWorkspace"              |

  Scenario Outline: An update that states another implementation is refused and nothing is saved
    Given the workspace names the implementation "<stored>"
    When a workspace member states the implementation "<stated>"
    Then the implementation change is refused with 400

    Examples:
      | stored                   | stated                   |
      | DataDevelopmentWorkspace | DataWorkspace            |
      | DataWorkspace            | DataDevelopmentWorkspace |

  Scenario: An update that states a name that is not a workspace type is refused naming it
    When a workspace member states the implementation "Sandbox"
    Then the implementation is refused as unknown with 400

  Scenario: A workspace whose row names no implementation is refused, not read as another type
    Given the workspace names no implementation
    When a workspace member changes it and leaves the implementation out
    Then the workspace is refused as having no registered implementation with 500

  Scenario Outline: A workspace is created stating an implementation and is read back with it
    When a workspace is created stating the implementation "<implementation>"
    Then the workspace is made and read back as a "<implementation>" workspace

    Examples:
      | implementation           |
      | DataDevelopmentWorkspace |
      | DataWorkspace            |

  Scenario Outline: A create that states a name that is not a workspace type is refused naming it and nothing is saved
    When a workspace is created stating the implementation "<implementation>"
    Then the create is refused as an unknown implementation with 400

    Examples:
      | implementation |
      | Sandbox        |
      | Permanent      |
      | Workspace      |

  Scenario: A create that states no implementation is refused as not stated and nothing is saved
    When a workspace is created stating no implementation
    Then the create is refused as not stating an implementation with 400

  Scenario: A list that asks for no implementation names every workspace
    Given a development workspace and a data workspace, both of which the caller may view
    When a workspace member lists the workspaces
    Then the list names only "Reporting, Sketch"

  Scenario Outline: A list that asks for an implementation names only that type
    Given a development workspace and a data workspace, both of which the caller may view
    When a workspace member lists the workspaces of the implementation "<implementation>"
    Then the list names only "<names>"

    Examples:
      | implementation           | names     |
      | DataDevelopmentWorkspace | Sketch    |
      | DataWorkspace            | Reporting |

  Scenario: A list that asks for a name that is not a workspace type is refused, not answered as empty
    Given a development workspace and a data workspace, both of which the caller may view
    When a workspace member lists the workspaces of the implementation "Sandbox"
    Then the list is refused as an unknown implementation with 400
