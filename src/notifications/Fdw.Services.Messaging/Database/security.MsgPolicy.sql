-- Why: row-level security of the tables this package owns, with the predicates ConfigurationDb states for them (FDW-6919).
CREATE SECURITY POLICY security.MsgPolicy
    ADD FILTER PREDICATE security.fn_TenantFilter(TenantId, VisibilityGroupId) ON msg.Messaging,
    ADD BLOCK PREDICATE security.fn_TenantWriteFilter(TenantId, VisibilityGroupId) ON msg.Messaging AFTER INSERT,
    ADD BLOCK PREDICATE security.fn_TenantWriteFilter(TenantId, VisibilityGroupId) ON msg.Messaging AFTER UPDATE,
    ADD BLOCK PREDICATE security.fn_TenantWriteFilter(TenantId, VisibilityGroupId) ON msg.Messaging BEFORE UPDATE,
    ADD BLOCK PREDICATE security.fn_TenantWriteFilter(TenantId, VisibilityGroupId) ON msg.Messaging BEFORE DELETE,
    ADD FILTER PREDICATE security.fn_TenantFilter(TenantId, VisibilityGroupId) ON msg.MessagingConfiguration,
    ADD BLOCK PREDICATE security.fn_TenantWriteFilter(TenantId, VisibilityGroupId) ON msg.MessagingConfiguration AFTER INSERT,
    ADD BLOCK PREDICATE security.fn_TenantWriteFilter(TenantId, VisibilityGroupId) ON msg.MessagingConfiguration AFTER UPDATE,
    ADD BLOCK PREDICATE security.fn_TenantWriteFilter(TenantId, VisibilityGroupId) ON msg.MessagingConfiguration BEFORE UPDATE,
    ADD BLOCK PREDICATE security.fn_TenantWriteFilter(TenantId, VisibilityGroupId) ON msg.MessagingConfiguration BEFORE DELETE
    WITH (STATE = ON);
GO
