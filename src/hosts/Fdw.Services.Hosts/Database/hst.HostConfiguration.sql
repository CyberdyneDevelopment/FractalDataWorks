-- The Host implementation: what a host IS, beyond the four columns that identify it. Reached only
-- through its domain row -- HostRowId is the foreign key, HostId the domain's durable Id that reads
-- filter on.
--
-- Why Host has a single implementation and the support contact lives here: the contact describes the
-- host itself rather than any one feature it runs, and the features it runs (Cors, SecurityHeaders,
-- ApiReference, AuthChallenge) are each their OWN domain with their own domain/implementation pair.
-- That leaves Host a single-implementation domain, which takes the [Domain]Implementation name.
CREATE TABLE hst.HostConfiguration
    (
         RowId                     INT IDENTITY(1,1) NOT NULL
        ,HostId                    UNIQUEIDENTIFIER  NOT NULL
        ,HostRowId                 INT               NOT NULL
        ,Enabled                   BIT               NOT NULL DEFAULT 0
        ,ServesRealTimeHubs        BIT               NOT NULL DEFAULT 0
        ,Email                     VARCHAR(1000)     NOT NULL
        ,Phone                     VARCHAR(1000)     NULL
        ,PortalUrl                 VARCHAR(1000)     NULL
        ,ExpectedResponseTimeHours INT               NOT NULL DEFAULT 0
        ,Instructions              VARCHAR(1000)     NOT NULL
        ,TenantId                  UNIQUEIDENTIFIER  NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId         UNIQUEIDENTIFIER  NULL
        ,IsCurrent                 BIT               NOT NULL DEFAULT 1
        ,IsDeleted                 BIT               NOT NULL DEFAULT 0
        ,SrcCreateDate             DATETIMEOFFSET    NULL
        ,CreateDate                DATETIMEOFFSET    NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                  VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf          VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate                DATETIMEOFFSET    NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                  VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf          VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT FK_HostConfiguration_Host FOREIGN KEY (HostRowId) REFERENCES hst.Host(RowId)
        ,CONSTRAINT PK_HostConfiguration PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_HostConfiguration_HostId ON hst.HostConfiguration(HostId);
GO

CREATE INDEX IX_HostConfiguration_IsCurrent ON hst.HostConfiguration(IsCurrent) WHERE IsCurrent = 1;
GO

CREATE INDEX IX_HostConfiguration_IsDeleted ON hst.HostConfiguration(IsDeleted);
GO

CREATE INDEX IX_HostConfiguration_TenantId ON hst.HostConfiguration(TenantId);
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by HostRowId with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_HostConfiguration_HostRowId
    ON hst.HostConfiguration(HostRowId);
GO
