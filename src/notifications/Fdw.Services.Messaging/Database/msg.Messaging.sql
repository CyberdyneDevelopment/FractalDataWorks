-- The messaging domain header: one row per configured messaging service, naming the store and path
-- its messages actually live in. The messages themselves are not here — DataStoreName/PathName point
-- at them, normally OpsDb/msg, which holds Message, MessageRecipient and AccessRequest.
--
-- Why msg exists in ConfigurationDb as well as OpsDb: the same split sched already has. The
-- configuration of a domain lives beside every other domain header in ConfigurationDb; the rows the
-- domain produces at runtime live in OpsDb. Without this table the header had no home at all, and
-- every /api/v1/messages and /api/v1/access-requests call returned 500 with
-- "Path 'msg' not found in DataStore 'PlatformConfiguration'".
CREATE TABLE msg.Messaging
    (
         RowId                 INT IDENTITY(1,1) NOT NULL
        ,Id                    UNIQUEIDENTIFIER   NOT NULL
        ,[Name]                VARCHAR(100)      NOT NULL
        ,Domain                VARCHAR(100)      NOT NULL
        ,Implementation        VARCHAR(100)      NULL
        ,TenantId              UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId     UNIQUEIDENTIFIER   NULL
        ,IsCurrent             BIT                NOT NULL DEFAULT 1
        ,IsDeleted             BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate         DATETIMEOFFSET     NULL
        ,CreateDate            DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy              VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf      VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate            DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy              VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf      VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT PK_Messaging PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_Messaging_Id
    ON msg.Messaging(Id);
GO

CREATE INDEX IX_Messaging_IsCurrent
    ON msg.Messaging(IsCurrent);
GO

CREATE INDEX IX_Messaging_IsDeleted
    ON msg.Messaging(IsDeleted);
GO

CREATE UNIQUE INDEX UX_Messaging_Name_Current
    ON msg.Messaging([Name])
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE UNIQUE INDEX UX_Messaging_Id_Current
    ON msg.Messaging(Id)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

CREATE INDEX IX_Messaging_TenantId
    ON msg.Messaging(TenantId)
    WHERE TenantId IS NOT NULL AND IsCurrent = 1;
GO
