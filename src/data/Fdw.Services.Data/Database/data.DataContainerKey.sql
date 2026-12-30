-- data.DataContainerKey: its description is not a column here (FDW-6589). It is a row of catalog.Description under the description type DataContainerKey, owned by the data store,
-- in the language of the caller's tenant; the data store provider writes it on the store's save and fills it on every read that composes it.
CREATE TABLE data.DataContainerKey
    (
         RowId                  INT IDENTITY(1,1) NOT NULL
        ,Id                     UNIQUEIDENTIFIER   NOT NULL
        ,DataContainerRowId     INT   NOT NULL
        ,[Name]                 VARCHAR(256)      NOT NULL
        ,TypeId                 VARCHAR(100)      NOT NULL
        ,ReferencedKeyId        UNIQUEIDENTIFIER   NULL
        ,TenantId               UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId      UNIQUEIDENTIFIER   NULL
        ,IsCurrent              BIT                NOT NULL DEFAULT 1
        ,IsDeleted              BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate          DATETIMEOFFSET     NULL
        ,CreateDate             DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy               VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf       VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate             DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy               VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf       VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_DataContainerKey_DataContainer FOREIGN KEY (DataContainerRowId) REFERENCES data.DataContainer(RowId)
        ,CONSTRAINT PK_DataContainerKey PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_DataContainerKey_DataContainerRowId
    ON data.DataContainerKey(DataContainerRowId);
GO

CREATE INDEX IX_DataContainerKey_IsCurrent
    ON data.DataContainerKey(IsCurrent);
GO

CREATE INDEX IX_DataContainerKey_IsDeleted
    ON data.DataContainerKey(IsDeleted);
GO

CREATE UNIQUE INDEX UX_DataContainerKey_Container_Name_Current
    ON data.DataContainerKey(DataContainerRowId, [Name])
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_DataContainerKey_Id_Current
    ON data.DataContainerKey(Id)
    WHERE IsCurrent = 1;
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by Id with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_DataContainerKey_Id
    ON data.DataContainerKey(Id);
GO
