-- Why: row-level security of the tables this package owns, with the predicates ConfigurationDb states for them (FDW-6919).
CREATE SECURITY POLICY security.MultitenancyDatabasePolicy
    ADD FILTER PREDICATE security.fn_TenantFilter(TenantId, VisibilityGroupId) ON tenant.Tenants,
    ADD BLOCK PREDICATE security.fn_SharedWriteFilter(TenantId, VisibilityGroupId) ON tenant.Tenants AFTER INSERT,
    ADD BLOCK PREDICATE security.fn_SharedWriteFilter(TenantId, VisibilityGroupId) ON tenant.Tenants AFTER UPDATE,
    ADD BLOCK PREDICATE security.fn_SharedWriteFilter(TenantId, VisibilityGroupId) ON tenant.Tenants BEFORE UPDATE,
    ADD BLOCK PREDICATE security.fn_SharedWriteFilter(TenantId, VisibilityGroupId) ON tenant.Tenants BEFORE DELETE
    WITH (STATE = ON);
GO
