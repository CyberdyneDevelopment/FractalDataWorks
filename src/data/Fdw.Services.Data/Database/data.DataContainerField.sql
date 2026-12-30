-- data.DataContainerField: its description is not a column here (FDW-6589). It is a row of catalog.Description under the description type DataContainerField, owned by the data store,
-- in the language of the caller's tenant; the data store provider writes it on the store's save and fills it on every read that composes it.
CREATE TABLE data.DataContainerField
    (
         RowId                INT IDENTITY(1,1) NOT NULL
        ,Id                   UNIQUEIDENTIFIER   NOT NULL
        ,DataContainerRowId   INT   NOT NULL
        ,[Name]               VARCHAR(200)      NOT NULL
        ,DataType             VARCHAR(100)      NOT NULL
        -- The portable type the field normalizes to, one of the DataTypes options (Fdw.Data.Abstractions
        -- DataTypes: String, Int32, Decimal, DateTimeOffset, Guid ...), while DataType keeps the store's own
        -- native type name (nvarchar, bigint, JSON string ...). NULL means nobody has stated it yet: schema
        -- discovery records only what the store reports, and a person or the seed states the portable type
        -- (FDW-1103). Validated against the DataTypes collection by the API, never defaulted.
        ,FrameworkDataType    VARCHAR(50)       NULL
        ,IsNullable           BIT                NOT NULL DEFAULT 1
        ,IsSystemProvided     BIT                NOT NULL DEFAULT 0
        ,MaxLength            INT                NULL
        ,Precision            INT                NULL
        ,Scale                INT                NULL
        ,DefaultValue         VARCHAR(500)      NULL
        ,SourceDescription    VARCHAR(MAX)      NULL
        ,Ordinal              INT                NOT NULL
        -- 470168002 is NotYetClassified (Fdw.Data.Abstractions.NotYetClassifiedDataClassificationOption):
        -- the level everything carries until someone classifies it. Never NULL.
        ,ClassificationId     INT                NOT NULL DEFAULT (470168002)
        -- 1336224043 is NotYetTyped (Fdw.Schema.NotYetTypedDatumType): the datum type every column
        -- carries until someone says what its data is (FDW-988). Never NULL. It replaces VisibilityId:
        -- a physical RowId/{Parent}RowId column is DbKey, still declared so key metadata can name it
        -- for the in-DB join, and returned only to server-side reads that include keys.
        ,DatumTypeId          INT                NOT NULL DEFAULT (1336224043)
        ,TenantId             UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId    UNIQUEIDENTIFIER   NULL
        ,IsCurrent            BIT                NOT NULL DEFAULT 1
        ,IsDeleted            BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate        DATETIMEOFFSET     NULL
        ,CreateDate           DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy             VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf     VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate           DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy             VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf     VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_DataContainerField_DataContainer FOREIGN KEY (DataContainerRowId) REFERENCES data.DataContainer(RowId)
        ,CONSTRAINT PK_DataContainerField PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_DataContainerField_DataContainerRowId
    ON data.DataContainerField(DataContainerRowId);
GO

CREATE INDEX IX_DataContainerField_Id
    ON data.DataContainerField(Id);
GO

CREATE INDEX IX_DataContainerField_IsCurrent
    ON data.DataContainerField(IsCurrent);
GO

CREATE INDEX IX_DataContainerField_IsDeleted
    ON data.DataContainerField(IsDeleted);
GO

CREATE UNIQUE INDEX UX_DataContainerField_DataContainerId_Name_Current
    ON data.DataContainerField(DataContainerRowId, [Name])
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_DataContainerField_Id_Current
    ON data.DataContainerField(Id)
    WHERE IsCurrent = 1;
GO
