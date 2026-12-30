CREATE TABLE auth.AuthenticationFlowStepConfiguration
    (
         RowId                       INT IDENTITY(1,1) NOT NULL
        ,Id                          UNIQUEIDENTIFIER   NOT NULL
        ,AuthenticationFlowConfigurationRowId INT       NOT NULL
        ,StepOrder                   INT                NOT NULL
        ,StepName                    VARCHAR(256)      NOT NULL
        ,Configuration               VARCHAR(MAX)     NULL
        ,IsCurrent                   BIT                NOT NULL DEFAULT 1
        ,IsDeleted                   BIT                NOT NULL DEFAULT 0
        ,CreateDate                  DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,CreateBy                    VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CreateOnBehalfOf            VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyDate                  DATETIMEOFFSET     NOT NULL DEFAULT (sysdatetimeoffset())
        ,ModifyBy                    VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,ModifyOnBehalfOf            VARCHAR(128)      NOT NULL DEFAULT (suser_sname())
        ,CONSTRAINT PK_AuthenticationFlowStepConfiguration PRIMARY KEY CLUSTERED (RowId)
        ,CONSTRAINT FK_AuthenticationFlowStepConfiguration_AuthenticationFlowConfiguration FOREIGN KEY (AuthenticationFlowConfigurationRowId)
             REFERENCES auth.AuthenticationFlowConfiguration(RowId)
        ,CONSTRAINT UQ_AuthenticationFlowStepConfiguration_Order UNIQUE (AuthenticationFlowConfigurationRowId, StepOrder)
    );
GO

CREATE INDEX IX_AuthenticationFlowStepConfiguration_Flow
    ON auth.AuthenticationFlowStepConfiguration(AuthenticationFlowConfigurationRowId, StepOrder)
    WHERE IsCurrent = 1 AND IsDeleted = 0;
GO

-- FDW-10108: a configuration write closes, deletes or claims this table's rows by Id with a forced seek that only the key is open to. An index filtered on
-- IsCurrent = 1 does not serve it; without this one the write fails (Msg 8622) (scripts/read-key-index-check.py, write keys).
CREATE INDEX IX_AuthenticationFlowStepConfiguration_Id
    ON auth.AuthenticationFlowStepConfiguration(Id);
GO

EXEC sp_addextendedproperty
     @name = N'MS_Description'
    ,@value = N'One step of a flow, and the settings that step reads. StepName is the name of a registered step — a name nothing registered fails when the flow loads, listing what is registered, because the usual cause is a package reference that was removed. StepOrder is unique per flow and is the order the runner walks: each step declares what it requires, so ordering one before its requirement is refused at startup rather than at a login. Configuration is that step''s own JSON — an OIDC provider''s issuer and audience, a token lifetime — which is why Entra and Auth0 are one step configured twice rather than two steps. It holds no secret: a client secret is named here and resolved from the secret manager, because a secret in a row is a secret in every backup and query result.'
    ,@level0type = N'SCHEMA', @level0name = N'auth'
    ,@level1type = N'TABLE',  @level1name = N'AuthenticationFlowStepConfiguration';
GO
