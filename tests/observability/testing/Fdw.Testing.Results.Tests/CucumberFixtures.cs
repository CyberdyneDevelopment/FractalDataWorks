namespace Fdw.Testing.Results.Tests;

/// <summary>The Cucumber Messages fixtures (<c>Fixtures/Cucumber</c>, whose README says where each comes from), read by name (TC-1559).</summary>
internal static class CucumberFixtures
{
    /// <summary>A fixture's text, found by walking up from the test's output to the project's own Fixtures folder.</summary>
    /// <param name="name">The fixture's file name.</param>
    /// <returns>Its text.</returns>
    public static string Read(string name)
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            var file = Path.Combine(folder.FullName, "Fixtures", "Cucumber", name);
            if (File.Exists(file))
            {
                return File.ReadAllText(file);
            }
        }

        throw new FileNotFoundException($"No Fixtures/Cucumber/{name} above {AppContext.BaseDirectory}");
    }
}
