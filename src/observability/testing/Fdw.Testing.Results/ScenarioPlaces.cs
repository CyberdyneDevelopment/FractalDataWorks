using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Fdw.Results;
using Fdw.Testing.Results.Abstractions;
using Fdw.Testing.Results.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Testing.Results;

/// <summary>
/// The stable place of each scenario of a run (FDW-9685, moved from TechCom's TC-1559 service): its feature file made repo-relative, its name
/// as the file writes it, and for an Outline row its Examples table and row ordinals, hashed into the key a store finds it by from run to run.
/// </summary>
/// <remarks>
/// <para>
/// Runners write a feature file's path as they see it, so the same scenario reaches a store as <c>Features/Add.feature</c> from Reqnroll,
/// <c>C:\build\fdw\public\tests\X\Features\Add.feature</c> from a Windows agent and <c>file:///builds/fdw/...</c> from another. Hashing those
/// as written gives one scenario three keys. So before hashing, <see cref="FeaturePath"/> makes every path repo-relative with forward slashes:
/// </para>
/// <list type="number">
/// <item>Backslashes become forward slashes.</item>
/// <item>A <c>file:</c> URI is unescaped to its path (<c>file:///C:/x</c> is <c>C:/x</c>, <c>file:///home/x</c> is <c>/home/x</c>). Any other
/// scheme (<c>classpath:</c>) has no place in the repository and refuses the run.</item>
/// <item>An absolute path (one that starts with <c>/</c> or a drive, <c>C:/</c>) must be under <see cref="FeaturePathRoots.CheckoutRoot"/>, and
/// becomes the rest of the path after it; a drive or share path is compared without case, as Windows compares it. With no root stated, or a
/// path outside it, the run is refused stating the path: it is never guessed which part of an absolute path is the repository.</item>
/// <item>A relative path loses any leading <c>./</c> and is put under <see cref="FeaturePathRoots.RelativeTo"/> (nothing when that is empty,
/// so a path that is already repo-relative stays as it is).</item>
/// <item>A path with a <c>..</c> segment is refused: where it lands is not resolved by a guess.</item>
/// </list>
/// <para>
/// A path a runner already writes repo-relative with forward slashes is unchanged, so its key is the key TechCom kept before the move.
/// </para>
/// </remarks>
public static class ScenarioPlaces
{
    private const string FileScheme = "file:";

    /// <summary>Places each scenario of a run: its feature file made repo-relative and its place hashed.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="reading">The run as its result file says it went.</param>
    /// <param name="format">The words of the format it was read in.</param>
    /// <param name="roots">What the runner's feature file paths are relative to.</param>
    /// <param name="logger">The logger for the messages.</param>
    /// <returns>The run with each scenario placed, or a failure stating the path that has no place or the two scenarios at one place.</returns>
    [ReturnsResultCodes(20005, 91010)]
    [ReturnsResultCodeRange(20011, 20014)]
    public static Result<ScenarioRun> Place<TOwner>(RunReading reading, string format, FeaturePathRoots roots, ILogger<TOwner> logger)
    {
        var paths = new Dictionary<string, string>(StringComparer.Ordinal);
        var keys = new HashSet<string>(StringComparer.Ordinal);
        var placed = new List<PlacedScenario>(reading.Scenarios.Count);
        foreach (var scenario in reading.Scenarios)
        {
            if (!paths.TryGetValue(scenario.FeatureUri, out var path))
            {
                var made = FeaturePath(scenario.FeatureUri, roots, logger);
                if (!made.HasSucceeded(out var madeValue))
                {
                    return made.PassUp<ScenarioRun>();
                }

                path = madeValue!;
                paths[scenario.FeatureUri] = path;
            }

            var key = Key(path, scenario.Scenario, scenario.ExamplesOrdinal, scenario.RowOrdinal);
            if (!keys.Add(key))
            {
                return Failure.From(TestResultsLog<TOwner>.ScenarioPlaceRepeated(logger, path, Words(scenario)));
            }

            placed.Add(new PlacedScenario { Reading = scenario, FeaturePath = path, PlaceKey = key });
        }

        TestResultsLog<TOwner>.RunPlaced(logger, placed.Count, format, paths.Values.Distinct(StringComparer.Ordinal).Count());
        return Result<ScenarioRun>.Succeeded(new ScenarioRun { Format = format, Reading = reading, Scenarios = placed });
    }

    /// <summary>Makes a feature file's path, as a runner wrote it, repo-relative with forward slashes (the steps are in the remarks above).</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="featureUri">The path or URI the runner wrote.</param>
    /// <param name="roots">What the runner's paths are relative to.</param>
    /// <param name="logger">The logger for the messages.</param>
    /// <returns>The repo-relative path, or a failure saying why the path has no place in the repository.</returns>
    [ReturnsResultCodeRange(20011, 20014)]
    public static Result<string> FeaturePath<TOwner>(string featureUri, FeaturePathRoots roots, ILogger<TOwner> logger)
    {
        var path = featureUri.Replace('\\', '/');
        if (path.StartsWith(FileScheme, StringComparison.OrdinalIgnoreCase))
        {
            path = FromFileUri(path);
        }
        else if (Scheme(path) is { } scheme)
        {
            return Failure.From(TestResultsLog<TOwner>.SchemeNotPlaced(logger, featureUri, scheme));
        }

        var relative = Rooted(path) ? UnderCheckout(featureUri, path, roots, logger) : Result<string>.Succeeded(InFolder(path, roots.RelativeTo));
        if (!relative.HasSucceeded(out var relativeValue))
        {
            return relative;
        }

        return relativeValue!.Split('/').Any(segment => string.Equals(segment, "..", StringComparison.Ordinal))
            ? Failure.From(TestResultsLog<TOwner>.PathClimbsOut(logger, featureUri))
            : relative;
    }

    /// <summary>
    /// Hashes a scenario's place: SHA-256, lower-case hex, of the repo-relative feature path, the scenario's name as the file writes it, and its
    /// Examples table and row ordinals (empty for a plain scenario), joined by line feeds.
    /// </summary>
    /// <param name="featurePath">The feature file, repo-relative with forward slashes (<see cref="FeaturePath"/>).</param>
    /// <param name="scenario">The scenario's name as the feature file writes it, placeholders and all.</param>
    /// <param name="examplesOrdinal">Which Examples table of an Outline the row is in, from 1; none for a plain scenario.</param>
    /// <param name="rowOrdinal">Which row of that table, from 1; none for a plain scenario.</param>
    /// <returns>The place key.</returns>
    public static string Key(string featurePath, string scenario, int? examplesOrdinal, int? rowOrdinal)
        => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n',
            featurePath, scenario,
            examplesOrdinal?.ToString(CultureInfo.InvariantCulture) ?? string.Empty, rowOrdinal?.ToString(CultureInfo.InvariantCulture) ?? string.Empty))));

    /// <summary>Where a scenario stands in its feature file, in words: the scenario, and for an Outline row its Examples table and row.</summary>
    /// <param name="scenario">The scenario.</param>
    /// <returns>Its place, as a person reads it.</returns>
    internal static string Words(ScenarioReading scenario)
        => scenario.ExamplesOrdinal is { } examples
            ? string.Create(CultureInfo.InvariantCulture, $"{scenario.Scenario}, Examples {examples}, row {scenario.RowOrdinal}")
            : scenario.Scenario;

    // A file: URI's path, unescaped: file:///C:/x is C:/x, file:///home/x is /home/x, file://server/share/x is the share //server/share/x.
    private static string FromFileUri(string uri)
    {
        var rest = Uri.UnescapeDataString(uri[FileScheme.Length..]);
        rest = rest.StartsWith("///", StringComparison.Ordinal) ? rest[2..] : rest;
        return rest.Length > 1 && rest[0] == '/' && IsDrive(rest[1..]) ? rest[1..] : rest;
    }

    // The scheme of a URI that is not a file: one (classpath:features/x.feature). A drive (C:/) is one letter and no scheme.
    private static string? Scheme(string path)
    {
        var colon = path.IndexOf(':', StringComparison.Ordinal);
        return colon > 1 && path[..colon].All(c => char.IsAsciiLetterOrDigit(c) || c is '+' or '-' or '.') ? path[..(colon + 1)] : null;
    }

    private static bool Rooted(string path) => path.AsSpan().StartsWith('/') || IsDrive(path);

    private static bool IsDrive(string path) => path.Length >= 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] == '/';

    // An absolute path made relative to the checkout root it must be under.
    [ReturnsResultCodeRange(20011, 20012)]
    private static Result<string> UnderCheckout<TOwner>(string featureUri, string path, FeaturePathRoots roots, ILogger<TOwner> logger)
    {
        if (string.IsNullOrWhiteSpace(roots.CheckoutRoot))
        {
            return Failure.From(TestResultsLog<TOwner>.CheckoutRootNotStated(logger, featureUri));
        }

        var root = $"{roots.CheckoutRoot.Replace('\\', '/').TrimEnd('/')}/";
        var comparison = IsDrive(root) || root.StartsWith("//", StringComparison.Ordinal) ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return path.StartsWith(root, comparison)
            ? Result<string>.Succeeded(path[root.Length..])
            : Failure.From(TestResultsLog<TOwner>.OutsideCheckoutRoot(logger, featureUri, roots.CheckoutRoot));
    }

    // A relative path put under the repository folder it is relative to, any leading ./ taken off.
    private static string InFolder(string path, string relativeTo)
    {
        while (path.StartsWith("./", StringComparison.Ordinal))
        {
            path = path[2..];
        }

        var folder = relativeTo.Replace('\\', '/').Trim('/');
        return folder.Length == 0 ? path : $"{folder}/{path}";
    }
}
