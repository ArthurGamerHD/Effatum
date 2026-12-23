using System;
using System.IO;

namespace Effatum.ShapeTests
{
    static class TestPaths
    {
        public static readonly string Project = FindProject();

        /// <summary>Images and the summary, rewritten every run (untracked).</summary>
        public static string Output => Path.Combine(Project, "out");

        /// <summary>The measurements each shape must not fall behind (tracked).</summary>
        public static string Baselines => Path.Combine(Project, "Baselines");

        /// <summary>Set EFFATUM_UPDATE_BASELINES=1 to accept this run's measurements as the new baselines.</summary>
        public static bool Updating => Environment.GetEnvironmentVariable("EFFATUM_UPDATE_BASELINES") == "1";

        static string FindProject()
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "Effatum.ShapeTests.csproj")))
                    return dir.FullName;
            throw new InvalidOperationException("Effatum.ShapeTests.csproj not found above " + AppContext.BaseDirectory);
        }
    }
}
