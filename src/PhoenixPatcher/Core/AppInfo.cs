using System;
using System.Reflection;

namespace PhoenixPatcher.Core
{
    /// <summary>
    /// The version from the csproj, exactly as written ("0.1"), so the header,
    /// --version and the release archive name never disagree. Falls back to the
    /// assembly version when no informational version is stamped.
    /// </summary>
    internal static class AppInfo
    {
        public static string Version
        {
            get
            {
                var attribute = Assembly.GetExecutingAssembly()
                    .GetCustomAttribute<AssemblyInformationalVersionAttribute>();
                if (attribute != null && !string.IsNullOrEmpty(attribute.InformationalVersion))
                    return attribute.InformationalVersion;

                Version version = Assembly.GetExecutingAssembly().GetName().Version;
                if (version == null) return "0.0.0";
                return version.Major + "." + version.Minor + "." + version.Build;
            }
        }
    }
}
