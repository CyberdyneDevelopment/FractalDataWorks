-- A group of a rule's criteria (FDW-3936): Operator says whether every child must hold (All) or any one (Any). A rule's criteria are a tree of groups; its root group has no parent.
-- ParentGroupId cites the logical Id of the parent group, as catalog.Category.ParentCategoryId does, and is NULL for the root. It has no foreign key: the rule is re-versioned on write, so a
-- group's Id repeats across versions and is unique only among current rows. The API checks that a parent exists and that a move makes no cycle; the table refuses a group that is its own
-- parent. Children of a group are ordered by Ordinal (display order; the criteria do not depend on it).
CREATE TABLE workflow.EvaluationFilterGroup
    (
         RowId                       INT IDENTITY(1,1) NOT NULL
        ,Id                          UNIQUEIDENTIFIER   NOT NULL
        ,EvaluationRuleRowId          INT                NOT NULL
        ,ParentGroupId               UNIQUEIDENTIFIER   NULL
        ,Operator                    VARCHAR(10)        NOT NULL
        ,Ordinal                     INT                NOT NULL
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
        ,CONSTRAINT FK_EvaluationFilterGroup_EvaluationRule FOREIGN KEY (EvaluationRuleRowId) REFERENCES workflow.EvaluationRule(RowId)
        ,CONSTRAINT CK_EvaluationFilterGroup_Operator CHECK (Operator IN ('All', 'Any'))
        ,CONSTRAINT CK_EvaluationFilterGroup_NotOwnParent CHECK (ParentGroupId IS NULL OR ParentGroupId <> Id)
        ,CONSTRAINT CK_EvaluationFilterGroup_Ordinal CHECK (Ordinal >= 1)
        ,CONSTRAINT PK_EvaluationFilterGroup PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE UNIQUE INDEX UX_EvaluationFilterGroup_Id_Current
    ON workflow.EvaluationFilterGroup(Id)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_EvaluationFilterGroup_EvaluationRuleRowId
    ON workflow.EvaluationFilterGroup(EvaluationRuleRowId);
GO

CREATE INDEX IX_EvaluationFilterGroup_ParentGroupId
    ON workflow.EvaluationFilterGroup(ParentGroupId)
    WHERE ParentGroupId IS NOT NULL;
GO

CREATE INDEX IX_EvaluationFilterGroup_IsCurrent
    ON workflow.EvaluationFilterGroup(IsCurrent);
GO

CREATE INDEX IX_EvaluationFilterGroup_IsDeleted
    ON workflow.EvaluationFilterGroup(IsDeleted);
GO

-- Why: a rule has exactly one root group.
CREATE UNIQUE INDEX UX_EvaluationFilterGroup_EvaluationRuleRowId_Root_Current
    ON workflow.EvaluationFilterGroup(EvaluationRuleRowId)
    WHERE ParentGroupId IS NULL AND IsCurrent = 1 AND IsDeleted = 0;
GO

-- Why: the groups under one parent have their own places.
CREATE UNIQUE INDEX UX_EvaluationFilterGroup_ParentGroupId_Ordinal_Current
    ON workflow.EvaluationFilterGroup(ParentGroupId, Ordinal)
    WHERE ParentGroupId IS NOT NULL AND IsCurrent = 1 AND IsDeleted = 0;
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by Id with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_EvaluationFilterGroup_Id
    ON workflow.EvaluationFilterGroup(Id);
GO
