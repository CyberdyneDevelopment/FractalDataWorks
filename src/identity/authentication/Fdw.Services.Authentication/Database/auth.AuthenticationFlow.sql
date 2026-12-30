CREATE TABLE auth.AuthenticationFlow
    (
         RowId                       INT IDENTITY(1,1) NOT NULL
        ,Id                          UNIQUEIDENTIFIER   NOT NULL
        ,[Name]                      VARCHAR(256)      NOT NULL
        ,Domain                      VARCHAR(100)      NOT NULL
        ,Implementation              VARCHAR(100)      NOT NULL
        -- Why NOT NULL, no default: how long a flow suspended mid-way (e.g. awaiting an OIDC
        -- redirect) stays resumable is a per-flow decision the deployment must make explicitly —
        -- AuthenticationRunner reads this off the flow rather than falling back to a hardcoded
        -- constant. .NET TimeSpan string format (e.g. '00:10:00'), matching AccessTokenLifetime's
        -- existing convention in this schema (auth.JwtTokenManagerConfiguration).
        ,TenantId                    UNIQUEIDENTIFIER   NOT NULL DEFAULT (COALESCE(CAST(SESSION_CONTEXT(N'TenantId') AS UNIQUEIDENTIFIER), 'EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE'))
        ,VisibilityGroupId           UNIQUEIDENTIFIER   NULL
        ,IsCurrent                   BIT                NOT NULL DEFAULT 1
        ,IsDeleted                   BIT                NOT NULL DEFAULT 0
        ,SrcCreateDate               DATETIMEOFFSET     NULL
        ,CreateDate                  DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                    VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf            VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate                  DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                    VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf            VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT PK_AuthenticationFlow PRIMARY KEY CLUSTERED (RowId)
    );
GO

CREATE INDEX IX_AuthenticationFlow_Id
    ON auth.AuthenticationFlow(Id);
GO

CREATE INDEX IX_AuthenticationFlow_Name
    ON auth.AuthenticationFlow([Name])
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

EXEC sp_addextendedproperty
     @name = N'MS_Description'
    ,@value = N'A named login: the ordered steps a caller passes through before a token is minted, and the terms that token is minted on. Name is what a caller selects — the button pressed picks the flow, which is how two identity providers are live at once without anything having to guess which one a request means. Audience is required because a token minted for no audience, or a wildcard one, is accepted by every resource server that receives it. MinimumAcr is the assurance the flow demands: the runner derives what was achieved from the steps that actually succeeded and refuses to issue below this, so raising it is a configuration change rather than a deployment. ExecutionLifetime is how long a flow suspended mid-way (e.g. awaiting an OIDC redirect) stays resumable — required per flow, never a hardcoded runner default.'
    ,@level0type = N'SCHEMA', @level0name = N'auth'
    ,@level1type = N'TABLE',  @level1name = N'AuthenticationFlow';
GO
