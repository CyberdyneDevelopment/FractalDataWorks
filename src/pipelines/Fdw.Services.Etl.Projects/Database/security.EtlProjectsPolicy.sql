-- Why: row-level security of the tables this package owns, with the predicates ConfigurationDb states for them (FDW-6919).
CREATE SECURITY POLICY security.EtlProjectsPolicy
    ADD FILTER PREDICATE security.fn_TenantFilter(TenantId, VisibilityGroupId) ON pipe.OrchestrationNode,
    ADD BLOCK PREDICATE security.fn_TenantWriteFilter(TenantId, VisibilityGroupId) ON pipe.OrchestrationNode AFTER INSERT,
    ADD BLOCK PREDICATE security.fn_TenantWriteFilter(TenantId, VisibilityGroupId) ON pipe.OrchestrationNode AFTER UPDATE,
    ADD BLOCK PREDICATE security.fn_TenantWriteFilter(TenantId, VisibilityGroupId) ON pipe.OrchestrationNode BEFORE UPDATE,
    ADD BLOCK PREDICATE security.fn_TenantWriteFilter(TenantId, VisibilityGroupId) ON pipe.OrchestrationNode BEFORE DELETE,
    ADD FILTER PREDICATE security.fn_TenantFilter(TenantId, VisibilityGroupId) ON pipe.OrchestrationNodeConfiguration,
    ADD BLOCK PREDICATE security.fn_TenantWriteFilter(TenantId, VisibilityGroupId) ON pipe.OrchestrationNodeConfiguration AFTER INSERT,
    ADD BLOCK PREDICATE security.fn_TenantWriteFilter(TenantId, VisibilityGroupId) ON pipe.OrchestrationNodeConfiguration AFTER UPDATE,
    ADD BLOCK PREDICATE security.fn_TenantWriteFilter(TenantId, VisibilityGroupId) ON pipe.OrchestrationNodeConfiguration BEFORE UPDATE,
    ADD BLOCK PREDICATE security.fn_TenantWriteFilter(TenantId, VisibilityGroupId) ON pipe.OrchestrationNodeConfiguration BEFORE DELETE
    WITH (STATE = ON);
GO
