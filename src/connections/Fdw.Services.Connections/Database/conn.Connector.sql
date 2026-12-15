CREATE TABLE conn.Connector
    (
         RowId                INT IDENTITY(1,1) NOT NULL
        ,Id                   UNIQUEIDENTIFIER   NOT NULL
        ,Name                 VARCHAR(200)      NOT NULL
        ,Domain               VARCHAR(100)      NOT NULL
        ,Implementation       VARCHAR(100)      NOT NULL
        ,ConnectionId         UNIQUEIDENTIFIER   NOT NULL
        ,DataStoreId          UNIQUEIDENTIFIER   NULL
        ,ProtocolId           UNIQUEIDENTIFIER   NULL
        ,FormatId             UNIQUEIDENTIFIER   NULL
        ,MappingId            UNIQUEIDENTIFIER   NULL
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
        -- ConnectionId cites the Connection domain row's Id with no foreign key (FDW-8397): the row is versioned on write, so its Id repeats across versions (UX_Connection_Id_Current). Nothing writes this table yet (reserved, see below).
        -- Why: ProtocolId, FormatId, MappingId are nullable — reserved for 1.2.0 when those layers ship.
        ,CONSTRAINT PK_Connector PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_Connector_Id
    ON conn.Connector(Id);
GO

CREATE INDEX IX_Connector_ConnectionId
    ON conn.Connector(ConnectionId);
GO

CREATE INDEX IX_Connector_IsCurrent
    ON conn.Connector(IsCurrent);
GO

CREATE INDEX IX_Connector_IsDeleted
    ON conn.Connector(IsDeleted);
GO


CREATE UNIQUE INDEX UX_Connector_Id_Current
    ON conn.Connector(Id)
    WHERE IsCurrent = 1;
GO

CREATE UNIQUE INDEX UX_Connector_Name_Tenant_Current
    ON conn.Connector(Name, TenantId)
    WHERE TenantId IS NOT NULL AND IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_Connector_Name_Global_Current
    ON conn.Connector(Name)
    WHERE TenantId IS NULL AND IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_Connector_TenantId
    ON conn.Connector(TenantId);
GO
