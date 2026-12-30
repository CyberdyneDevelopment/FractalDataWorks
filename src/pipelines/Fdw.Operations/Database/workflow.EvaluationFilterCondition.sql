-- One condition of a rule's criteria (FDW-3936): the named value the subject reports, an operator from FilterOperators, and the value it is compared with. Value is text in the
-- invariant culture and DataType says how to read it back (Int64, Double, String, Boolean, TimeSpan, DateTimeOffset); an operator that takes no value (IsNull, IsNotNull) has NULL.
-- The conditions of one group are ordered by Ordinal (display order; the criteria do not depend on it).
CREATE TABLE workflow.EvaluationFilterCondition
    (
         RowId                       INT IDENTITY(1,1) NOT NULL
        ,Id                          UNIQUEIDENTIFIER   NOT NULL
        ,EvaluationFilterGroupRowId   INT                NOT NULL
        ,FieldName                   VARCHAR(100)       NOT NULL
        ,Operator                    VARCHAR(50)        NOT NULL
        ,Value                       VARCHAR(400)       NULL
        ,DataType                    VARCHAR(20)        NOT NULL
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
        ,CONSTRAINT FK_EvaluationFilterCondition_EvaluationFilterGroup FOREIGN KEY (EvaluationFilterGroupRowId) REFERENCES workflow.EvaluationFilterGroup(RowId)
        ,CONSTRAINT CK_EvaluationFilterCondition_DataType CHECK (DataType IN ('Int64', 'Double', 'String', 'Boolean', 'TimeSpan', 'DateTimeOffset'))
        ,CONSTRAINT CK_EvaluationFilterCondition_Ordinal CHECK (Ordinal >= 1)
        ,CONSTRAINT PK_EvaluationFilterCondition PRIMARY KEY CLUSTERED (RowId)
    );
GO

-- FDW-9487: a configuration write closes or deletes this table's rows by Id with a forced seek (WITH (FORCESEEK)); without an index a close can
-- seek on, the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_EvaluationFilterCondition_Id
    ON workflow.EvaluationFilterCondition(Id);
GO

CREATE INDEX IX_EvaluationFilterCondition_EvaluationFilterGroupRowId
    ON workflow.EvaluationFilterCondition(EvaluationFilterGroupRowId);
GO

CREATE INDEX IX_EvaluationFilterCondition_IsCurrent
    ON workflow.EvaluationFilterCondition(IsCurrent);
GO

CREATE INDEX IX_EvaluationFilterCondition_IsDeleted
    ON workflow.EvaluationFilterCondition(IsDeleted);
GO

CREATE UNIQUE INDEX UX_EvaluationFilterCondition_EvaluationFilterGroupRowId_Ordinal_Current
    ON workflow.EvaluationFilterCondition(EvaluationFilterGroupRowId, Ordinal)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO
