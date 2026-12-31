using Fdw.Services.Abstractions.Creation;
using Fdw.Services.Configuration;
using Fdw.Services.Abstractions;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Fdw.Collections;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Documents.Records.Abstractions;
using Fdw.Services.Connections.Abstractions;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authorization;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Settings;
using Fdw.Services.Users;
using Fdw.Services.Workspaces.Abstractions;
using Fdw.Services.Workspaces.Logging;
using Fdw.Services.Workspaces.Promotions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.ServiceTypes;

namespace Fdw.Services.Workspaces;

/// <summary>
/// Registers the workspace configuration providers, the workspace permissions and the maker of a default workspace (FDW-4556).
/// </summary>
[ExcludeFromCodeCoverage]
[Implementation(typeof(WorkspaceServiceTypes), "Default")]
public sealed class DefaultWorkspaceServiceType : WorkspaceServiceTypeBase
{
    // The workspace endpoints' limits (FDW-7104), by the key a host states them under (Workspaces:Default): the lineage map's most nodes, deepest walk and
    // deepest path, its search page by default and at most, and the longest note (its column is varchar(MAX), so this is a product choice, made here as a
    // default). A host changes one with ServiceTypeDefaults.Override before Register.
    private static readonly IReadOnlyDictionary<string, object> Defaults = new Dictionary<string, object>(StringComparer.Ordinal)
    {
        [nameof(WorkspaceLimits.LineageMaxNodes)] = 500,
        [nameof(WorkspaceLimits.LineageMaxDepth)] = 5,
        [nameof(WorkspaceLimits.LineageMaxPathDepth)] = 8,
        [nameof(WorkspaceLimits.LineageSearchDefaultTake)] = 20,
        [nameof(WorkspaceLimits.LineageSearchMaxTake)] = 100,
        [nameof(WorkspaceLimits.NoteMaxBodyLength)] = 4000,
        // The names a workspace's documents are kept under and the size limit (FDW-8981): each name says which definition applies (the platform rows of databases-seed
        // DocumentRecordsDb carry the same ones), and 0 is no size limit. A host changes one with ServiceTypeDefaults.Override before Register.
        [nameof(WorkspaceDocumentSettings.DocumentType)] = "WorkspaceDocument",
        [nameof(WorkspaceDocumentSettings.DocumentState)] = "WorkspaceDocumentActive",
        [nameof(WorkspaceDocumentSettings.RemovedDocumentState)] = "WorkspaceDocumentRemoved",
        [nameof(WorkspaceDocumentSettings.WorkspaceLinkKind)] = "BelongsToWorkspace",
        [nameof(WorkspaceDocumentSettings.SubjectLinkKind)] = "AboutSubject",
        [nameof(WorkspaceDocumentSettings.DocumentFileType)] = "Original",
        [nameof(WorkspaceDocumentSettings.DocumentMaxBytes)] = 0L,

        // Whether a promotion is refused while an item in it has an unanswered question about it (FDW-8984): configuration, declared on.
        [PromotionSettings.RequiresQuestionsAnsweredKey] = true,
    };

    /// <inheritdoc />
    public override IReadOnlyDictionary<string, object> DeclaredDefaults => Defaults;

    /// <summary>Initializes a new instance of the <see cref="DefaultWorkspaceServiceType"/> class.</summary>
    public DefaultWorkspaceServiceType()
        : base(
            "Default",
            "Workspaces:Default",
            "Default Workspace Services",
            "The workspace providers, the workspace permissions and the maker of a tenant's or organization's default workspace")
    {
        // The domain providers this service type builds, built at start so a refused attach stops the host (FDW-8314).
        AttachesAtStart<WorkspaceConfigurationProvider>();
        AttachesAtStart<NoteConfigurationProvider>();
        AttachesAtStart<WorkspaceTemplateConfigurationProvider>();

        // The workspace provider writes each workspace's description with the descriptions writer, in the unit of the write (FDW-6208): a host without the Descriptions service
        // type is refused at Initialize with a coded message, never given a provider that fails on its first save.
        Requires<IDescriptionWriter>(WorkspaceRegistrationLog<ServiceRequirement>.DescriptionWriterNotRegistered);

        // A workspace's documents are saved through the organization's record store and its file store (FDW-8981): a host without the Connections service type is refused at
        // Initialize with a coded message, never given a service that fails on its first upload.
        Requires<IDocumentRecordStores>(WorkspaceRegistrationLog<ServiceRequirement>.DocumentRecordStoresNotRegistered);
        Requires<IDocumentStores>(WorkspaceRegistrationLog<ServiceRequirement>.DocumentStoresNotRegistered);

        // The item types a tenant lets its workspaces hold are an inherited setting: a host without the settings service type is refused at Initialize, never given a limit that
        // is silently none.
        Requires<IInheritedSettings>(WorkspaceRegistrationLog<ServiceRequirement>.InheritedSettingsNotRegistered);

        Initialization((host, loggerFactory) =>
        {
            // The workspace list searches the descriptions and reads each workspace's own in its one query (FDW-8146): a store that holds workspaces and declares no
            // descriptions is refused here, not at the first list. So is one whose workspace table, searched by display name and purpose, cannot be joined by its declared key (FDW-8168).
            var declared = host.Services.GetRequiredService<IDescriptionQueries>().DeclaredBeside(WorkspaceServiceTypes.ConfigurationConnection, "Workspace");
            if (!declared.IsSuccess)
                return declared.PassUp<IHost>();
            var joined = host.Services.GetRequiredService<WorkspaceConfigurationProvider>().ImplementationSearchesDeclared();
            if (!joined.IsSuccess)
                return joined.PassUp<IHost>();

            // A subject kind has one label source and every source labels a kind a note may be about (FDW-8978): a kind two sources state is refused here, never
            // answered by whichever registered first. The sources are scoped, so they are asked of a scope.
            using var scope = host.Services.CreateScope();
            var labelled = WorkspaceSubjectLabelSources.Check(
                scope.ServiceProvider.GetServices<IWorkspaceSubjectLabelSource>(),
                loggerFactory?.CreateLogger<DefaultWorkspaceServiceType>() ?? NullLogger<DefaultWorkspaceServiceType>.Instance);
            if (!labelled.IsSuccess)
                return labelled.PassUp<IHost>();

            // A kind that is held by another says how its links are found (FDW-8740): one whose holder cannot answer is refused here, never skipped at a delete.
            var held = WorkspaceItemTypeHolders.Check(
                [.. WorkspaceItemTypes.All()], loggerFactory?.CreateLogger<DefaultWorkspaceServiceType>() ?? NullLogger<DefaultWorkspaceServiceType>.Instance);
            if (!held.IsSuccess)
                return held.PassUp<IHost>();

            // A workspace lists the items of every type the host has: a type whose package registered no source, or two, is refused here, never answered with an empty list.
            var listed = WorkspaceItemSources.Check(
                [.. WorkspaceItemTypes.All()], [.. scope.ServiceProvider.GetServices<IWorkspaceItemSource>().Select(source => source.ItemType)],
                loggerFactory?.CreateLogger<DefaultWorkspaceServiceType>() ?? NullLogger<DefaultWorkspaceServiceType>.Instance);
            return !listed.IsSuccess ? listed.PassUp<IHost>() : Result<IHost>.Succeeded(host);
        });

        Registration((builder, loggerFactory) =>
        {
            var logger = loggerFactory?.CreateLogger<DefaultWorkspaceServiceType>() ?? NullLogger<DefaultWorkspaceServiceType>.Instance;
            var limits = LimitsOf(builder, logger);
            if (!limits.HasSucceeded(out var limitsValue) || limitsValue is null)
                return limits.PassUp<IHostApplicationBuilder>();

            builder.Services.TryAddSingleton(limitsValue);
            var documentSettings = DocumentSettingsOf(builder, logger);
            if (!documentSettings.HasSucceeded(out var documentSettingsValue) || documentSettingsValue is null)
                return documentSettings.PassUp<IHostApplicationBuilder>();
            builder.Services.TryAddSingleton(documentSettingsValue);

            var promotion = DeclaredSetting.ConfiguredFlag(builder, ConfigurationKey, this, PromotionSettings.RequiresQuestionsAnsweredKey, logger);
            if (!promotion.HasSucceeded(out var promotionValue))
                return promotion.PassUp<IHostApplicationBuilder>();

            builder.Services.TryAddSingleton(new PromotionSettings(promotionValue));

            builder.Services.TryAddSingleton<WorkspaceImplementationConfigurationProvider>(sp => new WorkspaceImplementationConfigurationProvider(
                sp.GetRequiredService<ILogger<WorkspaceImplementationConfigurationProvider>>(),
                sp.GetRequiredService<IConfigurationGatewayProvider>(),
                WorkspaceServiceTypes.ConfigurationConnection, "workspace", "WorkspaceConfiguration"));
            // The concrete type is registered as well as the interface, and the interface resolves to it, so both are one instance.
            builder.Services.TryAddSingleton<WorkspaceConfigurationProvider>(sp =>
            {
                var domain = new WorkspaceConfigurationProvider(
                    sp.GetRequiredService<ILogger<WorkspaceConfigurationProvider>>(),
                    sp.GetRequiredService<IConfigurationGatewayProvider>(),
                    WorkspaceServiceTypes.ConfigurationConnection, "workspace", "Workspace",
                    sp.GetRequiredService<IDescriptionWriter>(),
                    sp.GetRequiredService<IDescriptionQueries>());
                domain.Register(WorkspaceConfigurationProvider.ImplementationName, sp.GetRequiredService<WorkspaceImplementationConfigurationProvider>());
                return domain;
            });
            builder.Services.TryAddSingleton<IWorkspaceConfigurationProvider>(sp => sp.GetRequiredService<WorkspaceConfigurationProvider>());
            // A cited domain (FDW-8979): a document link names a workspace's durable id, and the link target check asks this provider whether it is current. One line per cited
            // domain, in the two-type form TryAddEnumerable needs; the factory hands out the one provider instance the rest of the host reads through.
            builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IDomainConfigurationProvider, WorkspaceConfigurationProvider>(sp => sp.GetRequiredService<WorkspaceConfigurationProvider>()));
            builder.Services.TryAddSingleton<ICitedConfigurations, CitedConfigurations>();
            WorkspaceRegistrationLog<DefaultWorkspaceServiceType>.Registered(logger, nameof(IWorkspaceConfigurationProvider));

            // Scoped: the providers are singletons, the work is per request (FDW-937).
            builder.Services.TryAddScoped<IWorkspacePermissions>(sp =>
                new WorkspacePermissions(
                    sp.GetRequiredService<IPermissionConfigurationProvider>(),
                    sp.GetRequiredService<IRolePermissionConfigurationProvider>(),
                    sp.GetService<ILogger<WorkspacePermissions>>()));
            WorkspaceRegistrationLog<DefaultWorkspaceServiceType>.Registered(logger, nameof(IWorkspacePermissions));

            // The notes raised in a workspace, which the readiness report, a promotion's open-question refusal and the discussion about a promoted thing read through (FDW-8984,
            // FDW-9122): the note providers were registered only by the reference workspace endpoints, so a host that serves none had no note provider to ask.
            builder.Services.TryAddSingleton<INoteImplementationConfigurationProvider>(sp => new NoteImplementationConfigurationProvider(
                sp.GetRequiredService<ILoggerFactory>().CreateLogger<NoteImplementationConfigurationProvider>(),
                sp.GetRequiredService<IConfigurationGatewayProvider>(),
                WorkspaceServiceTypes.ConfigurationConnection, "workspace", "NoteConfiguration"));
            builder.Services.TryAddSingleton<NoteConfigurationProvider>(sp =>
            {
                var domain = new NoteConfigurationProvider(
                    sp.GetRequiredService<ILogger<NoteConfigurationProvider>>(),
                    sp.GetRequiredService<IConfigurationGatewayProvider>(),
                    WorkspaceServiceTypes.ConfigurationConnection, "workspace", "Note");
                domain.Register("Note", sp.GetRequiredService<INoteImplementationConfigurationProvider>());
                return domain;
            });
            builder.Services.TryAddSingleton<INoteConfigurationProvider>(sp => sp.GetRequiredService<NoteConfigurationProvider>());
            WorkspaceRegistrationLog<DefaultWorkspaceServiceType>.Registered(logger, nameof(INoteConfigurationProvider));

            // The templates a workspace is made from: a domain of its own, whose rows a tenant may add to.
            builder.Services.TryAddSingleton<IWorkspaceTemplateImplementationConfigurationProvider>(sp => new WorkspaceTemplateImplementationConfigurationProvider(
                sp.GetRequiredService<ILoggerFactory>().CreateLogger<WorkspaceTemplateImplementationConfigurationProvider>(),
                sp.GetRequiredService<IConfigurationGatewayProvider>(),
                WorkspaceServiceTypes.ConfigurationConnection, "workspace", "WorkspaceTemplateConfiguration"));
            builder.Services.TryAddSingleton<WorkspaceTemplateConfigurationProvider>(sp =>
            {
                var domain = new WorkspaceTemplateConfigurationProvider(
                    sp.GetRequiredService<ILogger<WorkspaceTemplateConfigurationProvider>>(),
                    sp.GetRequiredService<IConfigurationGatewayProvider>(),
                    WorkspaceServiceTypes.ConfigurationConnection, "workspace", "WorkspaceTemplate");
                domain.Register(WorkspaceTemplateConfigurationProvider.ImplementationName, sp.GetRequiredService<IWorkspaceTemplateImplementationConfigurationProvider>());
                return domain;
            });
            builder.Services.TryAddSingleton<IWorkspaceTemplateConfigurationProvider>(sp => sp.GetRequiredService<WorkspaceTemplateConfigurationProvider>());
            WorkspaceRegistrationLog<DefaultWorkspaceServiceType>.Registered(logger, nameof(IWorkspaceTemplateConfigurationProvider));
            builder.Services.TryAddScoped<IWorkspaceTemplates, WorkspaceTemplates>();
            WorkspaceRegistrationLog<DefaultWorkspaceServiceType>.Registered(logger, nameof(IWorkspaceTemplates));

            // What a workspace holds, listed one type at a time. The documents are this package's own type with a source; another package adds its own the same way.
            builder.Services.TryAddEnumerable(ServiceDescriptor.Scoped<IWorkspaceItemSource, DocumentItemSource>());
            WorkspaceRegistrationLog<DefaultWorkspaceServiceType>.Registered(logger, nameof(DocumentItemSource));
            builder.Services.TryAddScoped<IWorkspaceItems, WorkspaceItems>();
            WorkspaceRegistrationLog<DefaultWorkspaceServiceType>.Registered(logger, nameof(IWorkspaceItems));
            builder.Services.TryAddScoped<IWorkspaceContents, WorkspaceContents>();
            WorkspaceRegistrationLog<DefaultWorkspaceServiceType>.Registered(logger, nameof(IWorkspaceContents));

            // Scoped, like the permissions: it reads the ambient authentication context. Nothing registered it before (FDW-6346), so a service that took it, such as the data
            // configuration rule service, would have failed the host build; the workspace endpoints take it too.
            builder.Services.TryAddScoped<IWorkspaceAccessPolicy, WorkspaceAccessPolicy>();
            WorkspaceRegistrationLog<DefaultWorkspaceServiceType>.Registered(logger, nameof(IWorkspaceAccessPolicy));

            // What a caller may read through workspaces, asked by every way of reading through one: the HTTP query route and a SQL Server connection alike (FDW-9122: it was
            // registered only by the reference workspace endpoints). Scoped like the policy it asks.
            builder.Services.TryAddScoped<IWorkspaceReadService>(sp =>
                new WorkspaceReadService(
                    sp.GetRequiredService<IWorkspaceConfigurationProvider>(),
                    sp.GetRequiredService<IWorkspaceAccessPolicy>(),
                    sp.GetRequiredService<IDataSetConfigurationProvider>(),
                    sp.GetRequiredService<IDataSetVariationConfigurationProvider>(),
                    sp.GetService<ILogger<WorkspaceReadService>>()));
            WorkspaceRegistrationLog<DefaultWorkspaceServiceType>.Registered(logger, nameof(IWorkspaceReadService));

            // Scoped, like the access policy (FDW-8981): the service judges nothing about the caller, but it reads the organization's stores, which resolve per request.
            builder.Services.TryAddScoped<IWorkspaceDocuments>(sp =>
                new WorkspaceDocuments(
                    sp.GetRequiredService<IDocumentRecordStores>(),
                    sp.GetRequiredService<IDocumentStores>(),
                    sp.GetRequiredService<WorkspaceDocumentSettings>(),
                    sp.GetRequiredService<TimeProvider>(),
                    sp.GetService<ILogger<WorkspaceDocuments>>()));
            WorkspaceRegistrationLog<DefaultWorkspaceServiceType>.Registered(logger, nameof(IWorkspaceDocuments));

            // Scoped, like the access policy: it records the caller as the one who made an owner, and raises a read of owners from the caller's context
            // (FDW-6967). The data package asks it who owns a path or a container of a shared store.
            builder.Services.TryAddScoped<IWorkspaceResourceOwners>(sp =>
                new WorkspaceResourceOwners(
                    sp.GetRequiredService<IConfigurationGatewayProvider>(),
                    sp.GetRequiredService<IWorkspaceConfigurationProvider>(),
                    sp.GetRequiredService<IAuthenticationContextAccessor>(),
                    WorkspaceServiceTypes.ConfigurationConnection,
                    "workspace",
                    sp.GetService<ILogger<WorkspaceResourceOwners>>()));
            WorkspaceRegistrationLog<DefaultWorkspaceServiceType>.Registered(logger, nameof(IWorkspaceResourceOwners));

            // Scoped, like the access policy it asks (FDW-8984): where a promoted thing came from, read from the promotion record, naming a source workspace only
            // to a caller who may view it. The data set, store and container reads, the workspace's resources, the discussion and the documents all ask it.
            builder.Services.TryAddScoped<IPromotionSources>(sp =>
                new PromotionSources(
                    sp.GetRequiredService<IWorkspacePromotionRecords>(),
                    sp.GetRequiredService<IWorkspaceConfigurationProvider>(),
                    sp.GetRequiredService<IWorkspaceAccessPolicy>(),
                    sp.GetRequiredService<IUserConfigurationProvider>(),
                    sp.GetService<ILogger<PromotionSources>>()));
            WorkspaceRegistrationLog<DefaultWorkspaceServiceType>.Registered(logger, nameof(IPromotionSources));

            // Scoped, beside the note provider they read through and the promotion sources they ask (FDW-8984, FDW-9122): the questions raised in a workspace that nobody has
            // answered, which the readiness report counts and a promotion refuses on, and the notes about one thing across the workspaces it was promoted out of.
            builder.Services.TryAddScoped<IWorkspaceOpenQuestions>(sp =>
                new WorkspaceOpenQuestions(
                    sp.GetRequiredService<INoteConfigurationProvider>(),
                    sp.GetService<ILogger<WorkspaceOpenQuestions>>()));
            WorkspaceRegistrationLog<DefaultWorkspaceServiceType>.Registered(logger, nameof(IWorkspaceOpenQuestions));

            builder.Services.TryAddScoped<IWorkspaceDiscussionReader>(sp =>
                new WorkspaceDiscussionReader(
                    sp.GetRequiredService<INoteConfigurationProvider>(),
                    sp.GetRequiredService<IPromotionSources>(),
                    sp.GetService<ILogger<WorkspaceDiscussionReader>>()));
            WorkspaceRegistrationLog<DefaultWorkspaceServiceType>.Registered(logger, nameof(IWorkspaceDiscussionReader));

            // Removes a member, a declared relationship or a resource by retiring its row (FDW-7024, FDW-7093): saving the workspace without it kept it current.
            builder.Services.TryAddScoped<IWorkspaceChildRetirement>(sp =>
                new WorkspaceChildRetirement(
                    sp.GetRequiredService<IConfigurationGatewayProvider>(),
                    WorkspaceServiceTypes.ConfigurationConnection,
                    "workspace",
                    sp.GetService<ILogger<WorkspaceChildRetirement>>()));
            WorkspaceRegistrationLog<DefaultWorkspaceServiceType>.Registered(logger, nameof(IWorkspaceChildRetirement));

            // What a note's subject is called, asked of the package that owns the subject's kind (FDW-8978). The workspace is this package's own subject, so its
            // source is added here; the other kinds' sources are added by the packages that own them, with TryAddEnumerable as the place sources are.
            builder.Services.TryAddEnumerable(ServiceDescriptor.Scoped<IWorkspaceSubjectLabelSource, WorkspaceSubjectLabelSource>());
            WorkspaceRegistrationLog<DefaultWorkspaceServiceType>.Registered(logger, nameof(WorkspaceSubjectLabelSource));
            builder.Services.TryAddScoped<IWorkspaceSubjectLabels, WorkspaceSubjectLabels>();
            WorkspaceRegistrationLog<DefaultWorkspaceServiceType>.Registered(logger, nameof(IWorkspaceSubjectLabels));

            // What a release of an owned item passes (FDW-8121). TryAdd: the package that owns the lent kinds registers its decision with Add, which
            // replaces this one whichever of the two registers first. This one refuses to release what no package decides.
            builder.Services.TryAddScoped<IWorkspaceOwnedItemGate>(sp =>
                new UndecidedWorkspaceOwnedItemGate(sp.GetService<ILogger<UndecidedWorkspaceOwnedItemGate>>()));
            WorkspaceRegistrationLog<DefaultWorkspaceServiceType>.Registered(logger, nameof(IWorkspaceOwnedItemGate));

            // FDW-8982: the movers each package registers for the kinds it owns, found by kind. Scoped, like the movers: they read as the caller. A kind that states it can
            // be promoted and has no mover registered is refused when a promotion asks for it, not skipped.
            builder.Services.TryAddScoped<IWorkspaceResourceMovers>(sp =>
                new WorkspaceResourceMovers(sp.GetServices<IWorkspaceResourceMover>(), sp.GetService<ILogger<WorkspaceResourceMovers>>()));
            WorkspaceRegistrationLog<DefaultWorkspaceServiceType>.Registered(logger, nameof(IWorkspaceResourceMovers));

            // FDW-8982: the records of promotions, read as the caller.
            builder.Services.TryAddScoped<IWorkspacePromotionRecords>(sp =>
                new WorkspacePromotionRecords(
                    sp.GetRequiredService<IConfigurationGatewayProvider>(), WorkspaceServiceTypes.ConfigurationConnection, "workspace",
                    sp.GetService<ILogger<WorkspacePromotionRecords>>()));
            WorkspaceRegistrationLog<DefaultWorkspaceServiceType>.Registered(logger, nameof(IWorkspacePromotionRecords));

            // FDW-8982: the promotion of items between workspaces: judged whole, written in one unit, recorded under the target.
            builder.Services.TryAddScoped<IWorkspacePromotion>(sp =>
                new WorkspacePromotion(
                    sp.GetRequiredService<IWorkspaceConfigurationProvider>(),
                    sp.GetRequiredService<IWorkspaceAccessPolicy>(),
                    sp.GetRequiredService<IWorkspaceOwnedItemGate>(),
                    sp.GetRequiredService<IWorkspaceResourceMovers>(),
                    sp.GetRequiredService<IAuthenticationContextAccessor>(),
                    sp.GetRequiredService<IWorkspacePromotionRecords>(),
                    sp,
                    WorkspaceServiceTypes.ConfigurationConnection,
                    "workspace",
                    sp.GetService<ILogger<WorkspacePromotion>>()));
            WorkspaceRegistrationLog<DefaultWorkspaceServiceType>.Registered(logger, nameof(IWorkspacePromotion));

            // AddScoped, not TryAdd, as the founding below: the data package registers an answer that knows only data views (FDW-5446), and the last registration wins, so this one
            // replaces it whichever of the two registers first. It adds a Scoped variation's owner: a caller who may change the workspace that owns it.
            builder.Services.AddScoped<IVariationChainAccess>(sp =>
                new VariationChainAccess(
                    sp.GetRequiredService<IWorkspaceConfigurationProvider>(),
                    sp.GetRequiredService<IWorkspaceAccessPolicy>(),
                    sp.GetRequiredService<IAuthenticationContextAccessor>()));
            WorkspaceRegistrationLog<DefaultWorkspaceServiceType>.Registered(logger, nameof(IVariationChainAccess));

            // The one way a workspace is made, with its permissions; the create endpoint and a new organization that asks for a default workspace both use it.
            builder.Services.TryAddEnumerable(ServiceDescriptor.Scoped<ICreatedWith<NewWorkspace>, PermissionsOfWorkspace>());
            builder.Services.TryAddScoped<IWorkspaceWriter, WorkspaceWriter>();
            WorkspaceRegistrationLog<DefaultWorkspaceServiceType>.Registered(logger, nameof(IWorkspaceWriter));
            builder.Services.TryAddEnumerable(ServiceDescriptor.Scoped<ICreatedWith<NewOrganization>, DefaultWorkspaceOfOrganization>());
            WorkspaceRegistrationLog<DefaultWorkspaceServiceType>.Registered(logger, nameof(DefaultWorkspaceOfOrganization));

            return Result<IHostApplicationBuilder>.Succeeded(builder);
        });
    }

    // The names and size limit a workspace's documents are kept under (FDW-8981): each the value the host's configuration states, else the host's override, else this
    // option's declared default; the size limit takes 0 as no limit.
    [ReturnsResultCodes(61033, 91010)]
    [ReturnsResultCodeRange(61048, 61051)]
    private Result<WorkspaceDocumentSettings> DocumentSettingsOf(IHostApplicationBuilder builder, ILogger<DefaultWorkspaceServiceType> logger)
    {
        var type = DeclaredSetting.ConfiguredName(builder, ConfigurationKey, this, nameof(WorkspaceDocumentSettings.DocumentType), logger);
        var state = DeclaredSetting.ConfiguredName(builder, ConfigurationKey, this, nameof(WorkspaceDocumentSettings.DocumentState), logger);
        var removed = DeclaredSetting.ConfiguredName(builder, ConfigurationKey, this, nameof(WorkspaceDocumentSettings.RemovedDocumentState), logger);
        var workspaceLink = DeclaredSetting.ConfiguredName(builder, ConfigurationKey, this, nameof(WorkspaceDocumentSettings.WorkspaceLinkKind), logger);
        var subjectLink = DeclaredSetting.ConfiguredName(builder, ConfigurationKey, this, nameof(WorkspaceDocumentSettings.SubjectLinkKind), logger);
        var fileType = DeclaredSetting.ConfiguredName(builder, ConfigurationKey, this, nameof(WorkspaceDocumentSettings.DocumentFileType), logger);
        var maxBytes = DeclaredSetting.ConfiguredLimit(builder, ConfigurationKey, this, nameof(WorkspaceDocumentSettings.DocumentMaxBytes), logger);
        // Why one check per result: each failure is passed up as it is. ConfiguredName answers the stated
        // or declared name, or a failure, never a None; the null test is the compiler's, since a None of a reference type would succeed with null.
        if (!type.HasSucceeded(out var typeValue) || typeValue is null)
            return type.PassUp<WorkspaceDocumentSettings>();
        if (!state.HasSucceeded(out var stateValue) || stateValue is null)
            return state.PassUp<WorkspaceDocumentSettings>();
        if (!removed.HasSucceeded(out var removedValue) || removedValue is null)
            return removed.PassUp<WorkspaceDocumentSettings>();
        if (!workspaceLink.HasSucceeded(out var workspaceLinkValue) || workspaceLinkValue is null)
            return workspaceLink.PassUp<WorkspaceDocumentSettings>();
        if (!subjectLink.HasSucceeded(out var subjectLinkValue) || subjectLinkValue is null)
            return subjectLink.PassUp<WorkspaceDocumentSettings>();
        if (!fileType.HasSucceeded(out var fileTypeValue) || fileTypeValue is null)
            return fileType.PassUp<WorkspaceDocumentSettings>();
        if (!maxBytes.HasSucceeded(out var maxBytesValue))
            return maxBytes.PassUp<WorkspaceDocumentSettings>();
        return Result<WorkspaceDocumentSettings>.Succeeded(
            new WorkspaceDocumentSettings(typeValue, stateValue, removedValue, workspaceLinkValue, subjectLinkValue, fileTypeValue, maxBytesValue));
    }

    // The limits that apply: each the value the host's configuration states, else the host's override, else this option's declared default.
    [ReturnsResultCodes(91010)]
    [ReturnsResultCodeRange(61033, 61034)]
    [ReturnsResultCodeRange(61036, 61037)]
    private Result<WorkspaceLimits> LimitsOf(IHostApplicationBuilder builder, ILogger<DefaultWorkspaceServiceType> logger)
    {
        var nodes = DeclaredSetting.ConfiguredCount(builder, ConfigurationKey, this, nameof(WorkspaceLimits.LineageMaxNodes), logger);
        var depth = DeclaredSetting.ConfiguredCount(builder, ConfigurationKey, this, nameof(WorkspaceLimits.LineageMaxDepth), logger);
        var pathDepth = DeclaredSetting.ConfiguredCount(builder, ConfigurationKey, this, nameof(WorkspaceLimits.LineageMaxPathDepth), logger);
        var searchDefault = DeclaredSetting.ConfiguredCount(builder, ConfigurationKey, this, nameof(WorkspaceLimits.LineageSearchDefaultTake), logger);
        var searchMax = DeclaredSetting.ConfiguredCount(builder, ConfigurationKey, this, nameof(WorkspaceLimits.LineageSearchMaxTake), logger);
        var note = DeclaredSetting.ConfiguredCount(builder, ConfigurationKey, this, nameof(WorkspaceLimits.NoteMaxBodyLength), logger);

        // Why one check per result: each failure is passed up as it is.
        if (!nodes.HasSucceeded(out var nodesValue))
            return nodes.PassUp<WorkspaceLimits>();

        if (!depth.HasSucceeded(out var depthValue))
            return depth.PassUp<WorkspaceLimits>();

        if (!pathDepth.HasSucceeded(out var pathDepthValue))
            return pathDepth.PassUp<WorkspaceLimits>();

        if (!searchDefault.HasSucceeded(out var searchDefaultValue))
            return searchDefault.PassUp<WorkspaceLimits>();

        if (!searchMax.HasSucceeded(out var searchMaxValue))
            return searchMax.PassUp<WorkspaceLimits>();

        if (!note.HasSucceeded(out var noteValue))
            return note.PassUp<WorkspaceLimits>();

        return Result<WorkspaceLimits>.Succeeded(new WorkspaceLimits(nodesValue, depthValue, pathDepthValue, searchDefaultValue, searchMaxValue, noteValue));
    }
}
