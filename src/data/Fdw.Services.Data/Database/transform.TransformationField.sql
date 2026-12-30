CREATE TABLE transform.TransformationField
    (
         RowId              INT IDENTITY(1,1) NOT NULL
        ,Id                 UNIQUEIDENTIFIER   NOT NULL
        ,TransformationId   UNIQUEIDENTIFIER   NOT NULL
        ,FieldName          VARCHAR(256)      NOT NULL
        ,Direction          VARCHAR(10)       NOT NULL  -- Input or Output
        ,DataType           VARCHAR(100)      NULL
        ,IsRequired         BIT                NOT NULL DEFAULT 1
        ,Ordinal            INT                NOT NULL DEFAULT 0
        ,TenantId              UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId    UNIQUEIDENTIFIER   NULL
        ,IsCurrent          BIT                NOT NULL DEFAULT 1
        ,IsDeleted          BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate      DATETIMEOFFSET     NULL
        ,CreateDate         DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy           VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf   VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate         DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy           VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf   VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT PK_TransformationField PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_TransformationField_TransformationId
    ON transform.TransformationField(TransformationId);
GO

CREATE INDEX IX_TransformationField_Direction
    ON transform.TransformationField(Direction);
GO

CREATE INDEX IX_TransformationField_IsCurrent
    ON transform.TransformationField(IsCurrent);
GO

CREATE INDEX IX_TransformationField_IsDeleted
    ON transform.TransformationField(IsDeleted);
GO

CREATE UNIQUE INDEX UX_TransformationField_Id_Current
    ON transform.TransformationField(Id)
    WHERE IsCurrent = 1;
GO

CREATE UNIQUE INDEX UX_TransformationField_TransformationId_FieldName_Direction_Current
    ON transform.TransformationField(TransformationId, FieldName, Direction)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_TransformationField_TenantId
    ON transform.TransformationField(TenantId);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by Id with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_TransformationField_Id
    ON transform.TransformationField(Id);
GO
