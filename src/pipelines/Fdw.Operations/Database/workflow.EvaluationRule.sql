-- One rule of an evaluation (FDW-3936): a condition on the values the subject reports and the policy that acts when it holds. The rules of an evaluation are judged in the order of
-- Ordinal. The condition is the rule's filter groups and conditions (workflow.EvaluationFilterGroup, workflow.EvaluationFilterCondition); this row does not hold it.
-- PolicyId (FDW-9493) refers to a workflow.Policy by the Id every version of it keeps. It is no foreign key because a policy is re-versioned on write and its Id is unique only
-- among current rows; the rule is refused when it is saved with a policy that does not exist, and a policy a rule refers to cannot be deleted (PolicyInUse).
-- EvaluationId (FDW-9499) is the evaluation the rule belongs to, by the Id of its domain row: the rules are common to every evaluation type, so they hang from
-- workflow.Evaluation and not from a type's own table, and a new type never edits this table. Its filter groups hang from this row as before.
-- No column has a default: the code that saves a rule states every one.
CREATE TABLE workflow.EvaluationRule
    (
         RowId                           INT IDENTITY(1,1) NOT NULL
        ,Id                              UNIQUEIDENTIFIER   NOT NULL
        ,Ordinal                         INT                NOT NULL
        ,TenantId            UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId   UNIQUEIDENTIFIER   NULL
        ,IsCurrent           BIT                NOT NULL DEFAULT 1
        ,IsDeleted           BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate       DATETIMEOFFSET     NULL
        ,CreateDate          DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy            VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf    VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate          DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy            VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf    VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        -- PolicyId and EvaluationId are declared last, in the order scripts/migrations/FDW-9492-policies.sql and FDW-9492-evaluations.sql append them to the 1.8.0 table (ALTER TABLE ADD
        -- appends), so a database upgraded with those scripts has the column order of one built from this file and the in-place publish is a plain ALTER, not a table rebuild:
        -- a rebuild of this table is refused (SR0111: row level security, workflow.EvaluationPolicy).
        ,PolicyId                        UNIQUEIDENTIFIER   NOT NULL
        ,EvaluationId                    UNIQUEIDENTIFIER   NOT NULL
        ,CONSTRAINT FK_EvaluationRule_Evaluation FOREIGN KEY (EvaluationId) REFERENCES workflow.Evaluation(Id)
        ,CONSTRAINT PK_EvaluationRule PRIMARY KEY CLUSTERED (RowId)
        ,CONSTRAINT CK_EvaluationRule_Ordinal CHECK (Ordinal >= 1)
    );
GO

-- FDW-9487: the configuration providers read this table by Id under the row filter predicate, and a configuration write closes or deletes its rows by Id
-- with a forced seek (WITH (FORCESEEK)); without an index leading with Id every read scans the table and a close fails (Msg 8622)
-- (scripts/read-key-index-check.py, read and write keys).
CREATE INDEX IX_EvaluationRule_Id
    ON workflow.EvaluationRule(Id);
GO

CREATE INDEX IX_EvaluationRule_EvaluationId
    ON workflow.EvaluationRule(EvaluationId);
GO

CREATE INDEX IX_EvaluationRule_IsCurrent
    ON workflow.EvaluationRule(IsCurrent);
GO

CREATE INDEX IX_EvaluationRule_IsDeleted
    ON workflow.EvaluationRule(IsDeleted);
GO

CREATE INDEX IX_EvaluationRule_PolicyId
    ON workflow.EvaluationRule(PolicyId);
GO
