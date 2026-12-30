using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Commands.Data.Abstractions;
using Fdw.Configuration;
using Fdw.Data.Abstractions.Mappers.PocoMappers;
using Fdw.Results;
using Fdw.Services.Configuration.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Configuration;

/// <summary>
/// The save command of a configuration's child list, and the check that a configuration a domain attaches can be saved and read with every child
/// list it holds (FDW-8295, FDW-8308).
/// </summary>
/// <remarks>
/// Why a check: the configuration save and the read with children find each typed child list's table through the save command of the list's
/// type, for every list, empty or not (<see cref="ImplementationProviderBase{TConfiguration, TContract}"/>, <c>ChildSetLoader</c>). Both also
/// need the mapper of every type they walk. A list whose type has no command makes every save of its parent, and every read of it with its
/// children, fail with SERVICES-61001; FDW-6901 left the federation options of the Federated and Graph data sets without one, and the first save
/// on a host found it. The check finds both before a host starts, and never throws: each fault is a coded refusal.
/// </remarks>
public static class ConfigurationChildCommands
{
    /// <summary>The save command of a child configuration type: the <see cref="ConfigurationCommands"/> option whose type it is.</summary>
    /// <param name="childType">The child configuration type.</param>
    /// <returns>The command, or null when no option is of that type.</returns>
    internal static IConfigurationCommands? For(Type childType) => ConfigurationCommands.All().FirstOrDefault(command => command.ConfigType == childType);

    /// <summary>
    /// Walks a configuration type and its typed child lists, and theirs in turn, and checks that every type walked has a mapper and every list a
    /// save command. Name/value lists name their own table and take no command; a list of the owner's own type is a tree, saved on its own
    /// (<see cref="ConfigurationTrees"/>).
    /// </summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="configurationType">The configuration type the implementation provider saves and reads; null when the provider states none.</param>
    /// <param name="domain">The domain the provider is attached to, which a refusal states.</param>
    /// <param name="implementation">The implementation name the provider is attached under, which a refusal states.</param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <returns>
    /// Success with every list walked, as <c>Owner.List -&gt; ChildType</c>. Otherwise SERVICES-60006 when no type is stated, SERVICES-60007 stating
    /// every walked type with no mapper, or SERVICES-60005 stating every list with no command.
    /// </returns>
    [ReturnsResultCodeRange(60005, 60007)]
    public static Result<IReadOnlyList<string>> Check<TOwner>(Type? configurationType, string domain, string implementation, ILogger<TOwner> logger)
    {
        if (configurationType is null)
            return Failure.From(DefaultConfigurationProviderLog<TOwner>.ConfigurationTypeNotStated(logger, domain, implementation));

        var walked = new List<string>();
        var unmapped = new List<string>();
        var missing = new List<string>();
        Walk(configurationType, walked, unmapped, missing);

        if (unmapped.Count > 0)
            return Failure.From(DefaultConfigurationProviderLog<TOwner>.ConfigurationTypeNotMapped(logger, domain, implementation, string.Join("; ", unmapped)));

        if (missing.Count > 0)
            return Failure.From(DefaultConfigurationProviderLog<TOwner>.ChildCommandsMissing(logger, domain, implementation, missing.Count, string.Join("; ", missing)));

        DefaultConfigurationProviderLog<TOwner>.ChildListsWalked(logger, domain, implementation, configurationType.Name, walked.Count, string.Join("; ", walked));
        return Result<IReadOnlyList<string>>.Succeeded(walked);
    }

    // Walks the type and its typed child lists, and theirs in turn, each type once: every list walked, every type with no mapper, and every list
    // with no save command.
    private static void Walk(Type configurationType, List<string> walked, List<string> unmapped, List<string> missing)
    {
        var seen = new HashSet<Type>();
        var owners = new Queue<Type>([configurationType]);
        while (owners.Count > 0)
        {
            var owner = owners.Dequeue();
            if (!seen.Add(owner))
                continue;

            // Why ReferenceEquals before reading the children: the lookup answers NotFound for a type with no mapper, and NotFound has no children,
            // so reading them would walk nothing and pass a type that can neither be saved nor read.
            var mapper = PocoMapperCollection.ByName(owner.Name);
            if (ReferenceEquals(mapper, PocoMapperCollection.NotFound))
            {
                unmapped.Add(owner.ToString());
                continue;
            }

            foreach (var child in mapper.CascadeChildren.Where(child => !child.IsPropertyCollection && !ConfigurationTrees.IsTree(child, owner)))
            {
                var list = $"{owner.Name}.{child.BoundPropertyName} -> {child.ChildTypeName}";
                walked.Add(list);
                if (For(child.ChildType) is null)
                    missing.Add(list);

                owners.Enqueue(child.ChildType);
            }
        }
    }
}
