CREATE TABLE conn.PostgreSqlConnectionConfiguration
    (
    -- No value below has a DEFAULT (FDW-3580): a row states each one, and the store assumes none; a write that leaves one out fails.
         RowId               INT IDENTITY(1,1) NOT NULL
        ,ConnectionRowId     INT   NOT NULL
        ,Host                VARCHAR(200)      NOT NULL
        ,[Database]          VARCHAR(200)      NOT NULL
        ,Port                INT                NOT NULL
        ,SslMode             VARCHAR(50)       NOT NULL
        -- Why nullable, no DEFAULT (FDW-3284): null means "this connection states no command timeout", and the default its connection type declares
        -- gives it one (FDW-4904), which a host changes at registration. No number is assumed by the store.
        ,CommandTimeout      INT                NULL
        -- Why NOT NULL with no DEFAULT (FDW-1152): the most rows an insert runs serially before it takes the connection's bulk
        -- route (COPY) is stated in the connection's configuration, never assumed. A connection that leaves it at 0 is refused
        -- when it is created, naming it.
        ,MaxSerialInsert     INT                NOT NULL
        -- Why nullable, no DEFAULT (FDW-4267): the most parameters a statement of this connection carries for a key list before the key list goes to a temporary
        -- table the statement joins on. Null means "this connection states none": the default is declared on the connection type's service type option. No number
        -- is assumed by the store.
        ,MaxParametersBeforeTempTable INT          NULL
        -- Why nullable, no DEFAULT (FDW-3580): null means "this connection states no connect timeout", and the default its connection type declares
        -- gives it one (FDW-4904), which a host changes at registration. No number is assumed by the store.
        ,ConnectionTimeout   INT                NULL
        ,DefaultSchema       VARCHAR(128)      NOT NULL
        ,MaxPoolSize         INT                NOT NULL
        ,MinPoolSize         INT                NOT NULL
        ,ApplicationName     VARCHAR(128)      NULL
        ,AuthenticationType  VARCHAR(50)       NOT NULL
        -- Why nullable, no DEFAULT: null means "use the framework-shipped Default policy",
        -- resolved by the application (DefaultValuePolicy ?? "Default"). No PostgreSqlDefaults
        -- child collection exists yet -- this is the configuration slot for whenever one is added.
        ,DefaultValuePolicy  VARCHAR(100)      NULL
        ,TenantId              UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId    UNIQUEIDENTIFIER   NULL
        ,IsCurrent           BIT                NOT NULL DEFAULT 1
        ,IsDeleted           BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate       DATETIMEOFFSET     NULL
        ,CreateDate          DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy            VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf    VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate          DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy            VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf    VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        -- Why here, not on conn.Connection (FDW-805): a domain row carries identity only.
        -- IConnectionImplementationConfiguration reads these from the composed implementation, so the
        -- opt-in has to live where every connection type keeps its own payload, duplicated identically
        -- across all five typed bodies since the semantics are the same for each.
        ,SchemaDiscovery     VARCHAR(100)       NOT NULL
        ,HealthCheckEnabled  BIT                NOT NULL
        ,HealthCheckOnStartup BIT               NOT NULL
        ,HealthCheckIntervalSeconds INT         NULL
        ,CONSTRAINT FK_PostgreSqlConnectionConfiguration_Connection FOREIGN KEY (ConnectionRowId) REFERENCES conn.[Connection](RowId)
        ,CONSTRAINT PK_PostgreSqlConnectionConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_PostgreSqlConnectionConfiguration_IsCurrent
    ON conn.PostgreSqlConnectionConfiguration(IsCurrent);
GO

CREATE INDEX IX_PostgreSqlConnectionConfiguration_IsDeleted
    ON conn.PostgreSqlConnectionConfiguration(IsDeleted);
GO

CREATE UNIQUE INDEX UX_PostgreSqlConnectionConfiguration_ConnectionRowId_Current
    ON conn.PostgreSqlConnectionConfiguration(ConnectionRowId)
    WHERE IsCurrent = 1;
GO

-- Why: filtered on IsCurrent so version-on-write can retain the logical Id across versions —
-- an unfiltered UNIQUE(Id) makes the superseded row collide with its own replacement.
-- Why: unfiltered companion to UX_PostgreSqlConnectionConfiguration_Id_Current, mirroring conn.Connection's pair. The
-- filtered unique index covers only current rows, so point-in-time reads (GetAsOf) that look
-- up a logical Id across versions need this one.
CREATE INDEX IX_PostgreSqlConnectionConfiguration_TenantId
    ON conn.PostgreSqlConnectionConfiguration(TenantId);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by ConnectionRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_PostgreSqlConnectionConfiguration_ConnectionRowId
    ON conn.PostgreSqlConnectionConfiguration(ConnectionRowId);
GO
