@FDW-9475
Feature: Workspace creates and deletes sent together each finish with their own answer and leave nothing of a deleted workspace live
  A workspace create saves the workspace's permissions (workspaces/{id}:view and :query) and their descriptions; a workspace delete removes them. In run scn5 a
  delete that retired a permission's description before its rows and a create that wrote a permission's rows before its description each held the table the
  other read next, and SQL Server ended the delete as a deadlock victim (1205): the workspace was gone and its permissions were left behind (90004). A delete
  now retires a member's own rows first, then what other domains keep about it, the order a save writes them in (FDW-9475).

  Background:
    Given a person who may promote items

  Scenario: Workspace creates and deletes sent together, round after round, each answer in time and leave no permission of a deleted workspace behind
    Given 5 workspaces to delete, each described by a word of its own, each found by that word and with its view and query permissions listed
    When the person sends 5 workspace creates and the 5 workspace deletes at once, for 3 rounds, each round deleting the workspaces the round before made
    Then every workspace create was answered 201 and every workspace delete 200 or 204, each before the 30 second command timeout
    And no deleted workspace is read, found by its description word, or has a view or query permission listed
