Feature: A read of a secret that leads back to the same secret manager is refused
  A secret manager may read its own secret through another one. When the references lead back to a secret manager whose secret is
  being read, the read would never end, so it is refused (FDW-8574).

  Scenario Outline: A read that leads back is refused where it does
    When a secret is read through the secret managers "<chain>"
    Then the read is refused at number <refused>

    Examples:
      | chain      | refused |
      | A, A       | 2       |
      | A, B, A    | 3       |
      | A, B, B    | 3       |
      | A, B, C, A | 4       |

  Scenario: A read that does not lead back goes to the end
    When a secret is read through the secret managers "A, B, C"
    Then the read goes to the end

  Scenario Outline: A secret manager can be read again after a read of it has ended
    When a read of the secret manager "A" <ends>, and it is read again
    Then both reads of it may go on

    Examples:
      | ends         |
      | succeeds     |
      | throws       |
      | is cancelled |

  Scenario: Reads that run side by side do not refuse each other
    When the secret manager "A" is read twice side by side
    Then both reads of it may go on

  Scenario: Parallel reads inside one read are each refused where they lead back, and only there
    When the secret manager "A" reads "A" and "B" side by side
    Then only the read of "A" is refused

  Scenario: A scope that is disposed twice does not remove a later mark
    When a scope of the secret manager "A" is disposed again after "A" was entered again
    Then "A" is still marked as being read
