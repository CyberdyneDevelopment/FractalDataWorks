-- Why: RLS predicate function lives in its own schema to separate security
-- infrastructure from application schemas. This schema is owned by dbo.
CREATE SCHEMA [security]
    AUTHORIZATION [dbo];
GO
