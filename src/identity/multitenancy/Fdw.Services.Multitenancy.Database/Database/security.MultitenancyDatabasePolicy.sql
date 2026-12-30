-- Why: row-level security of the tables this package owns, with the predicates ConfigurationDb states for them (FDW-6919).
CREATE SECURITY POLICY security.MultitenancyDatabasePolicy
    ADD FILTER PREDICATE security.fn_TenantFilter(TenantId, VisibilityGroupId) ON tenant.GlobalTenantConfiguration,
    ADD BLOCK PREDICATE security.fn_SharedWriteFilter(TenantId, VisibilityGroupId) ON tenant.GlobalTenantConfiguration AFTER INSERT,
    ADD BLOCK PREDICATE security.fn_SharedWriteFilter(TenantId, VisibilityGroupId) ON tenant.GlobalTenantConfiguration AFTER UPDATE,
    ADD BLOCK PREDICATE security.fn_SharedWriteFilter(TenantId, VisibilityGroupId) ON tenant.GlobalTenantConfiguration BEFORE UPDATE,
    ADD BLOCK PREDICATE security.fn_SharedWriteFilter(TenantId, VisibilityGroupId) ON tenant.GlobalTenantConfiguration BEFORE DELETE,
    ADD FILTER PREDICATE security.fn_TenantFilter(TenantId, VisibilityGroupId) ON tenant.NormalTenantConfiguration,
    ADD BLOCK PREDICATE security.fn_SharedWriteFilter(TenantId, VisibilityGroupId) ON tenant.NormalTenantConfiguration AFTER INSERT,
    ADD BLOCK PREDICATE security.fn_SharedWriteFilter(TenantId, VisibilityGroupId) ON tenant.NormalTenantConfiguration AFTER UPDATE,
    ADD BLOCK PREDICATE security.fn_SharedWriteFilter(TenantId, VisibilityGroupId) ON tenant.NormalTenantConfiguration BEFORE UPDATE,
    ADD BLOCK PREDICATE security.fn_SharedWriteFilter(TenantId, VisibilityGroupId) ON tenant.NormalTenantConfiguration BEFORE DELETE,
    ADD FILTER PREDICATE security.fn_TenantFilter(TenantId, VisibilityGroupId) ON tenant.SystemTenantConfiguration,
    ADD BLOCK PREDICATE security.fn_SharedWriteFilter(TenantId, VisibilityGroupId) ON tenant.SystemTenantConfiguration AFTER INSERT,
    ADD BLOCK PREDICATE security.fn_SharedWriteFilter(TenantId, VisibilityGroupId) ON tenant.SystemTenantConfiguration AFTER UPDATE,
    ADD BLOCK PREDICATE security.fn_SharedWriteFilter(TenantId, VisibilityGroupId) ON tenant.SystemTenantConfiguration BEFORE UPDATE,
    ADD BLOCK PREDICATE security.fn_SharedWriteFilter(TenantId, VisibilityGroupId) ON tenant.SystemTenantConfiguration BEFORE DELETE,
    ADD FILTER PREDICATE security.fn_TenantFilter(TenantId, VisibilityGroupId) ON tenant.Tenants,
    ADD BLOCK PREDICATE security.fn_SharedWriteFilter(TenantId, VisibilityGroupId) ON tenant.Tenants AFTER INSERT,
    ADD BLOCK PREDICATE security.fn_SharedWriteFilter(TenantId, VisibilityGroupId) ON tenant.Tenants AFTER UPDATE,
    ADD BLOCK PREDICATE security.fn_SharedWriteFilter(TenantId, VisibilityGroupId) ON tenant.Tenants BEFORE UPDATE,
    ADD BLOCK PREDICATE security.fn_SharedWriteFilter(TenantId, VisibilityGroupId) ON tenant.Tenants BEFORE DELETE
    WITH (STATE = ON);
GO
