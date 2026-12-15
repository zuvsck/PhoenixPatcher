using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PhoenixPatcher
{
    using PhoenixPatcher.Core;

    internal static class Cli
    {
        private const int AttachParentProcess = -1;

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool AttachConsole(int processId);

        public static int Run(string[] args)
        {
            AttachConsole(AttachParentProcess);
            try
            {
                var flags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 1; i < args.Length; i++)
                {
                    string a = args[i];
                    if (!a.StartsWith("--", StringComparison.Ordinal)) continue;
                    if (i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal)
                        && (a.Equals("--channel", StringComparison.OrdinalIgnoreCase)
                            || a.Equals("--payload", StringComparison.OrdinalIgnoreCase)
                            || a.Equals("--icon", StringComparison.OrdinalIgnoreCase)
                            || a.Equals("--mark", StringComparison.OrdinalIgnoreCase)
                            || a.Equals("--locate", StringComparison.OrdinalIgnoreCase)))
                    {
                        values[a] = args[++i];
                    }
                    else
                    {
                        flags.Add(a);
                    }
                }

                var installer = new PhoenixInstaller();
                var log = new SyncProgress();

                if (flags.Contains("--version"))
                {
                    Console.WriteLine("Phoenix Patcher " + AppInfo.Version);
                    return 0;
                }

                if (flags.Contains("--list"))
                {
                    foreach (DiscordInstall install in installer.Detect(log))
                    {
                        Console.WriteLine(install.DisplayName + "  " + install.Version
                            + "  distribution=" + install.Distribution
                            + "  launcher-ok=" + install.SupportsPhoenix);
                        foreach (PhoenixBuild build in install.Builds)
                            Console.WriteLine("    build " + build.Version + " (" + build.Channel + ") " + build.Directory);
                    }
                    return 0;
                }

                if (values.TryGetValue("--locate", out string locatePath))
                {
                    GatePatchResult gate = AccessGatePatcher.Inspect(locatePath, false);
                    Console.WriteLine("rva   : 0x" + gate.DecisionRva.ToString("x"));
                    Console.WriteLine("va    : 0x" + gate.DecisionVa.ToString("x"));
                    Console.WriteLine("state : " + gate.Note);
                    return 0;
                }

                if (values.TryGetValue("--icon", out string iconPath))
                {
                    Ui.IconWriter.Write(iconPath);
                    Console.WriteLine("icon written: " + iconPath);
                    return 0;
                }

                if (values.TryGetValue("--mark", out string markPath))
                {
                    Ui.IconWriter.WritePreview(markPath, 256);
                    Console.WriteLine("mark written: " + markPath);
                    return 0;
                }

                if (flags.Contains("--revert"))
                {
                    string channel = values.TryGetValue("--channel", out string c) ? c : "stable";
                    installer.Revert(channel, log, flags.Contains("--launch"));
                    return 0;
                }

                string target = values.TryGetValue("--channel", out string ch) ? ch : null;
                if (target == null)
                {
                    Console.Error.WriteLine("--channel is required");
                    return 2;
                }

                if (flags.Contains("--gate-only"))
                {
                    DiscordInstall install = installer.Detect(log)
                        .Find(x => string.Equals(x.Def.Token, target, StringComparison.OrdinalIgnoreCase));
                    if (install == null)
                    {
                        Console.Error.WriteLine("channel not installed: " + target);
                        return 1;
                    }
                    PhoenixBuild build = install.ActiveBuild ?? (install.Builds.Count > 0 ? install.Builds[0] : null);
                    if (build == null)
                    {
                        Console.Error.WriteLine("no Phoenix build in channel " + target);
                        return 1;
                    }
                    installer.ApplyGateOnly(build, log);
                    return 0;
                }

                string payload = values.TryGetValue("--payload", out string p) ? p : null;
                if (payload == null)
                {
                    Console.Error.WriteLine("--payload is required");
                    return 2;
                }

                var options = new ApplyOptions
                {
                    Channel = target,
                    PayloadPath = payload,
                    BypassGate = !flags.Contains("--no-bypass"),
                    FixIdentity = !flags.Contains("--no-identity"),
                    Launch = !flags.Contains("--no-launch"),
                };

                ApplyResult result = installer.Apply(options, log, new SyncProgress());
                Console.WriteLine("ok: " + result.Message);
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("error: " + ex.Message);
                return 1;
            }
        }

        private sealed class SyncProgress : IProgress<string>, IProgress<int>
        {
            public void Report(string value)
            {
                Console.WriteLine(value);
            }

            public void Report(int value)
            {
            }
        }
    }
}
