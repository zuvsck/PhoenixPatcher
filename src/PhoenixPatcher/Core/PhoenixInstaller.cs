using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace PhoenixPatcher.Core
{
    internal sealed class ChannelDef
    {
        public string Token;
        public string Folder;
        public string Exe;
        public string Product;
    }

    internal sealed class PhoenixBuild
    {
        public string Directory;
        public string ArchivePath;
        public string Version;
        public string Channel;
        public string ExeName;
        public string ExePath;

        public bool IsArchive { get { return !string.IsNullOrEmpty(ArchivePath); } }

        /// <summary>
        /// What the installer reads: the build folder, or the 7z that unpacks
        /// into one.
        /// </summary>
        public string PayloadPath { get { return IsArchive ? ArchivePath : Directory; } }

        public override string ToString()
        {
            return Version + "  ·  " + Channel + "  ·  " + PayloadPath;
        }
    }

    internal sealed class DiscordInstall
    {
        public ChannelDef Def;
        public string Root;
        public string LauncherPath;
        public string Version;
        public string Distribution;
        public bool SupportsPhoenix;
        public List<PhoenixBuild> Builds = new List<PhoenixBuild>();

        public string DisplayName { get { return Def.Product; } }

        public PhoenixBuild ActiveBuild
        {
            get
            {
                if (!string.Equals(Distribution, "phoenix", StringComparison.OrdinalIgnoreCase))
                    return null;
                string pointer = Path.Combine(Root, "install-state", "phoenix.toml");
                if (!File.Exists(pointer)) return null;
                string next = ReadTomlValue(pointer, "next");
                if (string.IsNullOrEmpty(next)) return null;
                foreach (PhoenixBuild b in Builds)
                    if (string.Equals(b.Version, next, StringComparison.OrdinalIgnoreCase))
                        return b;
                return null;
            }
        }

        internal static string ReadTomlValue(string path, string key)
        {
            try
            {
                foreach (string line in File.ReadAllLines(path))
                {
                    string t = line.Trim();
                    if (!t.StartsWith(key, StringComparison.OrdinalIgnoreCase)) continue;
                    int eq = t.IndexOf('=');
                    if (eq < 0) continue;
                    return t.Substring(eq + 1).Trim().Trim('"');
                }
            }
            catch (IOException)
            {
            }
            return null;
        }
    }

    internal sealed class ApplyOptions
    {
        public string Channel;

        /// <summary>Build folder, or a payload .7z that unpacks into one.</summary>
        public string PayloadPath;

        public bool BypassGate = true;
        public bool FixIdentity = true;
        public bool Launch = true;
    }

    internal sealed class ApplyResult
    {
        public bool Ok;
        public string Message;
        public string TargetDirectory;
        public string TargetExe;
    }

    internal sealed class BackupManifest
    {
        public string Channel { get; set; }
        public string PhoenixVersion { get; set; }
        public string PayloadSource { get; set; }
        public string AppliedAt { get; set; }
        public bool LauncherSettingsExisted { get; set; }
        public bool PhoenixTomlExisted { get; set; }
        public string GateExe { get; set; }
        public long GateRva { get; set; }
        public string GateOriginalHex { get; set; }
    }

    internal sealed class PhoenixInstaller
    {
        public static readonly ChannelDef[] Channels =
        {
            new ChannelDef { Token = "stable",      Folder = "Discord",            Exe = "Discord.exe",            Product = "Discord" },
            new ChannelDef { Token = "ptb",         Folder = "DiscordPTB",         Exe = "DiscordPTB.exe",         Product = "Discord PTB" },
            new ChannelDef { Token = "canary",      Folder = "DiscordCanary",      Exe = "DiscordCanary.exe",      Product = "Discord Canary" },
            new ChannelDef { Token = "development", Folder = "DiscordDevelopment", Exe = "DiscordDevelopment.exe", Product = "Discord Development" },
        };

        private static string LocalAppData
        {
            get { return Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData); }
        }

        public static ChannelDef ResolveChannel(string token)
        {
            foreach (ChannelDef def in Channels)
                if (string.Equals(def.Token, token, StringComparison.OrdinalIgnoreCase))
                    return def;
            throw new ArgumentException("unknown channel: " + token);
        }

        public List<DiscordInstall> Detect(IProgress<string> log)
        {
            var found = new List<DiscordInstall>();
            foreach (ChannelDef def in Channels)
            {
                string root = Path.Combine(LocalAppData, def.Folder);
                string launcher = Path.Combine(root, def.Exe);
                if (!Directory.Exists(root) || !File.Exists(launcher)) continue;

                var install = new DiscordInstall
                {
                    Def = def,
                    Root = root,
                    LauncherPath = launcher,
                    Version = SafeFileVersion(launcher),
                    Distribution = ReadDistribution(root),
                    SupportsPhoenix = LauncherSupportsPhoenix(launcher),
                };

                try
                {
                    foreach (string dir in Directory.GetDirectories(root, "phoenix-*"))
                    {
                        // A half-unpacked archive is not a build.
                        if (Path.GetFileName(dir).StartsWith("phoenix-extracting-", StringComparison.OrdinalIgnoreCase))
                            continue;
                        PhoenixBuild build = ReadBuild(dir, log);
                        if (build != null) install.Builds.Add(build);
                    }
                    install.Builds.Sort((a, b) => string.CompareOrdinal(b.Version, a.Version));
                }
                catch (IOException ex)
                {
                    log?.Report("warning: " + def.Folder + ": " + ex.Message);
                }

                found.Add(install);
            }
            return found;
        }

        public static PhoenixBuild ReadBuild(string dir, IProgress<string> log)
        {
            string pkgPath = Path.Combine(dir, "discord-packaging.json");
            if (!File.Exists(pkgPath)) return null;
            try
            {
                PackagingManifest pkg = PackagingManifest.Load(pkgPath);
                string exeName = pkg.RuntimeExecutable;
                string exePath = string.IsNullOrEmpty(exeName) ? null : Path.Combine(dir, exeName);
                string version = exePath != null && File.Exists(exePath) ? SafeFileVersion(exePath) : null;
                if (string.IsNullOrEmpty(version))
                {
                    string leaf = Path.GetFileName(dir);
                    int dash = leaf.IndexOf('-');
                    version = dash >= 0 ? leaf.Substring(dash + 1) : leaf;
                }
                return new PhoenixBuild
                {
                    Directory = dir,
                    Version = version,
                    Channel = pkg.Channel,
                    ExeName = exeName,
                    ExePath = exePath,
                };
            }
            catch (Exception ex)
            {
                log?.Report("warning: unreadable build at " + dir + ": " + ex.Message);
                return null;
            }
        }

        /// <summary>
        /// Labels a payload archive for the picker without opening it. The 7z is
        /// solid and header-encrypted, so reading even one entry means
        /// decompressing everything up to that point; the file name carries the
        /// version instead, and the install re-reads it from the unpacked
        /// executable, which is what the folder name has to match.
        /// </summary>
        public static PhoenixBuild ReadBuildFromArchive(string path)
        {
            if (!File.Exists(path) || !PayloadArchive.IsArchive(path)) return null;
            string version = PayloadArchive.VersionFromFileName(path);
            return new PhoenixBuild
            {
                ArchivePath = path,
                Version = string.IsNullOrEmpty(version) ? "?" : version,
                Channel = "bundled",
            };
        }

        private static string SafeFileVersion(string path)
        {
            try { return FileVersionInfo.GetVersionInfo(path).FileVersion; }
            catch (Exception) { return null; }
        }

        private static string ReadDistribution(string root)
        {
            string path = Path.Combine(root, "launcher_settings.toml");
            if (!File.Exists(path)) return "app";
            return DiscordInstall.ReadTomlValue(path, "distribution") ?? "app";
        }

        /// <summary>
        /// Older launcher stubs predate the distribution switch and reject
        /// "phoenix" with an invalid-distribution error. The 677 KB stub answers
        /// this with a byte scan, no execution needed.
        /// </summary>
        private static bool LauncherSupportsPhoenix(string launcherPath)
        {
            try
            {
                string text = Encoding.ASCII.GetString(File.ReadAllBytes(launcherPath));
                return text.IndexOf("phoenix", StringComparison.OrdinalIgnoreCase) >= 0
                    && text.IndexOf("--distribution=", StringComparison.Ordinal) >= 0;
            }
            catch (IOException)
            {
                return false;
            }
        }

        public ApplyResult Apply(ApplyOptions options, IProgress<string> log, IProgress<int> progress)
        {
            ChannelDef def = ResolveChannel(options.Channel);
            string root = Path.Combine(LocalAppData, def.Folder);
            string launcher = Path.Combine(root, def.Exe);

            if (!Directory.Exists(root)) throw new DirectoryNotFoundException("installation not found: " + root);
            if (!File.Exists(launcher)) throw new FileNotFoundException("launcher not found", launcher);
            if (!File.Exists(Path.Combine(root, "Update.exe")))
                throw new InvalidOperationException("this does not look like a Discord install (Update.exe missing)");
            if (!LauncherSupportsPhoenix(launcher))
                throw new InvalidOperationException(
                    "this launcher does not support the phoenix distribution; update Discord first");

            string payloadPath = Path.GetFullPath(options.PayloadPath).TrimEnd('\\');
            bool fromArchive = PayloadArchive.IsArchive(payloadPath);
            if (fromArchive)
            {
                if (!File.Exists(payloadPath))
                    throw new FileNotFoundException("payload archive not found", payloadPath);
            }
            else if (!File.Exists(Path.Combine(payloadPath, "discord-packaging.json")))
            {
                throw new InvalidOperationException("payload has no discord-packaging.json");
            }

            log?.Report("source: " + payloadPath);

            CloseInstall(root, log);

            // An archive is unpacked straight into the channel root and then
            // renamed into place, so nothing is written twice. When the build it
            // carries is already there, that folder is used instead of unpacking
            // half a gigabyte again.
            string stagingDir = null;
            string payloadDir;
            if (fromArchive)
            {
                string named = PayloadArchive.VersionFromFileName(payloadPath);
                string existing = named == null ? null : Path.Combine(root, "phoenix-" + named);
                if (existing != null && File.Exists(Path.Combine(existing, "discord-packaging.json")))
                {
                    payloadDir = existing;
                }
                else
                {
                    RemoveStaleStaging(root, log);
                    stagingDir = Path.Combine(
                        root, "phoenix-extracting-" + Guid.NewGuid().ToString("n").Substring(0, 8));
                    log?.Report("unpacking " + Path.GetFileName(payloadPath)
                        + " (" + FileSizeMb(payloadPath) + " MB)");
                    try
                    {
                        PayloadArchive.Extract(payloadPath, stagingDir, log, progress);
                    }
                    catch
                    {
                        TryDeleteTree(stagingDir, log);
                        throw;
                    }
                    payloadDir = stagingDir;
                }
            }
            else
            {
                payloadDir = payloadPath;
            }

            string payloadPkg = Path.Combine(payloadDir, "discord-packaging.json");
            if (!File.Exists(payloadPkg))
            {
                TryDeleteTree(stagingDir, log);
                throw new InvalidOperationException("payload has no discord-packaging.json");
            }

            PackagingManifest source = PackagingManifest.Load(payloadPkg);
            string sourceExe = source.RuntimeExecutable;
            if (string.IsNullOrEmpty(sourceExe))
            {
                TryDeleteTree(stagingDir, log);
                throw new InvalidOperationException("payload has no runtime_executable");
            }

            string sourceExePath = Path.Combine(payloadDir, sourceExe);
            if (!File.Exists(sourceExePath))
            {
                TryDeleteTree(stagingDir, log);
                throw new InvalidOperationException("payload has no " + sourceExe);
            }

            string version = SafeFileVersion(sourceExePath);
            if (string.IsNullOrEmpty(version))
            {
                TryDeleteTree(stagingDir, log);
                throw new InvalidOperationException("could not read the payload version");
            }

            log?.Report("version: " + version + "  payload channel: " + source.Channel);

            string targetDir = Path.Combine(root, "phoenix-" + version);
            string targetExe = Path.Combine(targetDir, def.Exe);
            string targetHelper = Path.Combine(targetDir, def.Product + " Helper (Crash Handler).exe");
            string stateDir = Path.Combine(root, "install-state");
            string pointer = Path.Combine(stateDir, "phoenix.toml");
            string settings = Path.Combine(root, "launcher_settings.toml");
            string backupDir = Path.Combine(root, "phoenix-patch-backup");

            Directory.CreateDirectory(backupDir);
            bool hadSettings = File.Exists(settings);
            bool hadPointer = File.Exists(pointer);
            if (hadSettings) File.Copy(settings, Path.Combine(backupDir, "launcher_settings.toml"), true);
            if (hadPointer) File.Copy(pointer, Path.Combine(backupDir, "phoenix.toml"), true);

            var manifest = new BackupManifest
            {
                Channel = def.Token,
                PhoenixVersion = version,
                PayloadSource = payloadPath,
                AppliedAt = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture),
                LauncherSettingsExisted = hadSettings,
                PhoenixTomlExisted = hadPointer,
            };
            BackupManifest previous = ReadBackupManifest(backupDir);
            log?.Report("backup at " + backupDir);

            if (Directory.Exists(targetDir))
            {
                log?.Report("build already present; reusing " + targetDir);
                TryDeleteTree(stagingDir, log);
            }
            else if (stagingDir != null)
            {
                // A rename, not a copy: the unpacking already wrote the build,
                // and the staging folder sits on the same volume.
                Directory.Move(stagingDir, targetDir);
            }
            else
            {
                log?.Report("copying payload (~700 MB)");
                CopyTree(payloadDir, targetDir, progress);
            }
            log?.Report("build at " + targetDir);

            string copiedExe = Path.Combine(targetDir, sourceExe);
            if (!string.Equals(copiedExe, targetExe, StringComparison.OrdinalIgnoreCase) && File.Exists(copiedExe))
            {
                if (File.Exists(targetExe)) File.Delete(targetExe);
                File.Move(copiedExe, targetExe);
            }

            string sourceHelper = FindCrashHandler(source);
            if (sourceHelper != null)
            {
                string copiedHelper = Path.Combine(targetDir, sourceHelper);
                if (File.Exists(copiedHelper) &&
                    !string.Equals(copiedHelper, targetHelper, StringComparison.OrdinalIgnoreCase))
                {
                    if (File.Exists(targetHelper)) File.Delete(targetHelper);
                    File.Move(copiedHelper, targetHelper);
                }
            }

            string targetPkgPath = Path.Combine(targetDir, "discord-packaging.json");
            PackagingManifest target = PackagingManifest.Load(targetPkgPath);
            target.Channel = def.Token;
            target.RuntimeExecutable = def.Exe;
            target.Rebrand(def.Product + " Helper (Crash Handler).exe", def.Product);
            target.Save(targetPkgPath);
            log?.Report("manifest rewritten: channel " + def.Token + ", exe " + def.Exe);

            if (!File.Exists(targetExe))
                throw new InvalidOperationException("executable missing after the copy: " + targetExe);

            if (options.FixIdentity)
            {
                log?.Report("fixing the build identity...");
                VersionResourcePatcher.Rebrand(targetExe, def.Product, def.Exe, log);
            }

            if (options.BypassGate)
            {
                log?.Report("locating the gate decision function...");
                GatePatchResult gate = AccessGatePatcher.Inspect(targetExe, true);
                log?.Report(gate.Note);
                if (!gate.AlreadyPatched)
                {
                    manifest.GateExe = targetExe;
                    manifest.GateRva = gate.DecisionRva;
                    manifest.GateOriginalHex = ToHex(gate.OriginalBytes);
                }
                else if (previous != null
                         && !string.IsNullOrEmpty(previous.GateExe)
                         && string.Equals(previous.GateExe, targetExe, StringComparison.OrdinalIgnoreCase))
                {
                    // A re-apply must not erase the only record of the original
                    // bytes, or a later revert could never undo the patch.
                    manifest.GateExe = previous.GateExe;
                    manifest.GateRva = previous.GateRva;
                    manifest.GateOriginalHex = previous.GateOriginalHex;
                    log?.Report("previous bypass record preserved for revert");
                }
            }

            Directory.CreateDirectory(stateDir);
            File.WriteAllText(pointer, "next = \"" + version + "\"\n", new UTF8Encoding(false));
            File.WriteAllText(settings, "distribution = \"phoenix\"\n", new UTF8Encoding(false));
            log?.Report("distribution = phoenix, next = " + version);

            ClearHandoff(root, log);

            File.WriteAllText(
                Path.Combine(backupDir, "manifest.json"),
                new JavaScriptSerializer().Serialize(manifest),
                new UTF8Encoding(false));

            if (options.Launch)
            {
                log?.Report("starting " + def.Exe);
                Process.Start(new ProcessStartInfo(launcher) { UseShellExecute = true });
                string running = WaitForProcessUnder(targetDir, def.Exe, TimeSpan.FromSeconds(45));
                log?.Report(running != null
                    ? "running: " + running
                    : "no process under " + targetDir + " yet; check the logs");
            }

            return new ApplyResult
            {
                Ok = true,
                Message = "Phoenix " + version + " applied to " + def.Product,
                TargetDirectory = targetDir,
                TargetExe = targetExe,
            };
        }

        public GatePatchResult ApplyGateOnly(PhoenixBuild build, IProgress<string> log)
        {
            if (build == null) throw new ArgumentNullException(nameof(build));
            if (string.IsNullOrEmpty(build.ExePath) || !File.Exists(build.ExePath))
                throw new InvalidOperationException("build executable not found");
            CloseInstall(Path.GetDirectoryName(build.Directory).TrimEnd('\\'), log);
            GatePatchResult result = AccessGatePatcher.Inspect(build.ExePath, true);
            log?.Report(result.Note);
            return result;
        }

        public void Revert(string channel, IProgress<string> log, bool launch)
        {
            ChannelDef def = ResolveChannel(channel);
            string root = Path.Combine(LocalAppData, def.Folder);
            string launcher = Path.Combine(root, def.Exe);
            if (!Directory.Exists(root))
                throw new DirectoryNotFoundException("installation not found: " + root);

            CloseInstall(root, log);

            // Reverting means "back to the Electron client", so it never depends
            // on a backup existing. An install that was switched by hand has no
            // manifest, and it must still be revertable.
            string settings = Path.Combine(root, "launcher_settings.toml");
            File.WriteAllText(settings, "distribution = \"app\"\n", new UTF8Encoding(false));
            log?.Report("distribution = app");

            BackupManifest manifest = ReadBackupManifest(Path.Combine(root, "phoenix-patch-backup"));
            if (manifest != null
                && !string.IsNullOrEmpty(manifest.GateExe)
                && File.Exists(manifest.GateExe))
            {
                try
                {
                    AccessGatePatcher.Restore(
                        manifest.GateExe, manifest.GateRva, FromHex(manifest.GateOriginalHex));
                    log?.Report("original gate bytes restored");
                }
                catch (Exception ex)
                {
                    log?.Report("warning: gate not restored: " + ex.Message);
                }
            }

            ClearHandoff(root, log);
            log?.Report("reverted to the Electron client");

            if (launch) Process.Start(new ProcessStartInfo(launcher) { UseShellExecute = true });
        }

        private static string FindCrashHandler(PackagingManifest manifest)
        {
            return manifest.FindHelperPath("Crash Handler");
        }

        private static void TryDeleteTree(string dir, IProgress<string> log)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;
            try
            {
                Directory.Delete(dir, true);
            }
            catch (IOException ex)
            {
                log?.Report("warning: could not remove " + dir + ": " + ex.Message);
            }
            catch (UnauthorizedAccessException ex)
            {
                log?.Report("warning: could not remove " + dir + ": " + ex.Message);
            }
        }

        /// <summary>
        /// A kill or a crash while unpacking leaves a half-written build behind.
        /// Only folders this installer names are removed.
        /// </summary>
        private static void RemoveStaleStaging(string root, IProgress<string> log)
        {
            try
            {
                foreach (string dir in Directory.GetDirectories(root, "phoenix-extracting-*"))
                {
                    log?.Report("removing leftover " + Path.GetFileName(dir));
                    TryDeleteTree(dir, log);
                }
            }
            catch (IOException ex)
            {
                log?.Report("warning: could not scan for leftovers: " + ex.Message);
            }
        }

        private static string FileSizeMb(string path)
        {
            try
            {
                return (new FileInfo(path).Length / (1024 * 1024))
                    .ToString("N0", CultureInfo.InvariantCulture);
            }
            catch (IOException)
            {
                return "?";
            }
        }

        private static BackupManifest ReadBackupManifest(string backupDir)
        {
            string path = Path.Combine(backupDir, "manifest.json");
            if (!File.Exists(path)) return null;
            try
            {
                return new JavaScriptSerializer().Deserialize<BackupManifest>(File.ReadAllText(path));
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static void ClearHandoff(string root, IProgress<string> log)
        {
            string stateDir = Path.Combine(root, "install-state");
            string handoff = Path.Combine(stateDir, "handoff.toml");
            if (!File.Exists(handoff)) return;
            string bak = handoff + ".bak";
            try
            {
                if (File.Exists(bak)) File.Delete(bak);
                File.Move(handoff, bak);
                log?.Report("stale handoff archived (gate switch-back)");
            }
            catch (IOException ex)
            {
                log?.Report("warning: could not archive the handoff: " + ex.Message);
            }
        }

        private static void CloseInstall(string root, IProgress<string> log)
        {
            int killed = KillProcessesUnder(root);
            if (killed > 0)
            {
                log?.Report("closing " + killed + " Discord process(es)");
                Thread.Sleep(1200);
            }

            DateTime deadline = DateTime.UtcNow.AddSeconds(8);
            while (DateTime.UtcNow < deadline && AnyProcessUnder(root)) Thread.Sleep(350);

            if (AnyProcessUnder(root))
            {
                KillProcessesUnder(root);
                Thread.Sleep(800);
            }
        }

        private static int KillProcessesUnder(string root)
        {
            int killed = 0;
            string prefix = root + "\\";
            foreach (Process p in Process.GetProcesses())
            {
                try
                {
                    string path = p.MainModule.FileName;
                    if (path == null) continue;
                    if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                    p.Kill();
                    killed++;
                }
                catch (Exception)
                {
                }
            }
            return killed;
        }

        private static bool AnyProcessUnder(string root)
        {
            string prefix = root + "\\";
            foreach (Process p in Process.GetProcesses())
            {
                try
                {
                    string path = p.MainModule.FileName;
                    if (path != null && path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return true;
                }
                catch (Exception)
                {
                }
            }
            return false;
        }

        /// <summary>
        /// Waits for the launched client, not just anything in the directory.
        /// The build also ships short-lived helpers (video-codec-probe.exe and
        /// friends) that appear for a second and would otherwise be reported as
        /// the running client.
        /// </summary>
        private static string WaitForProcessUnder(string directory, string exeName, TimeSpan timeout)
        {
            string prefix = directory + "\\";
            DateTime deadline = DateTime.UtcNow + timeout;
            while (DateTime.UtcNow < deadline)
            {
                foreach (Process p in Process.GetProcesses())
                {
                    try
                    {
                        if (!string.Equals(p.ProcessName + ".exe", exeName, StringComparison.OrdinalIgnoreCase))
                            continue;
                        string path = p.MainModule.FileName;
                        if (path != null && path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                            return path;
                    }
                    catch (Exception)
                    {
                    }
                }
                Thread.Sleep(750);
            }
            return null;
        }

        private static void CopyTree(string source, string target, IProgress<int> progress)
        {
            string[] files = Directory.GetFiles(source, "*", SearchOption.AllDirectories);
            long total = 0;
            foreach (string file in files) total += new FileInfo(file).Length;

            long done = 0;
            int lastPercent = -1;
            byte[] buffer = new byte[1 << 20];

            Directory.CreateDirectory(target);
            foreach (string file in files)
            {
                string relative = file.Substring(source.Length).TrimStart('\\');
                string destination = Path.Combine(target, relative);
                string parent = Path.GetDirectoryName(destination);
                if (parent != null) Directory.CreateDirectory(parent);

                using (var input = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (var output = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    int read;
                    while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        output.Write(buffer, 0, read);
                        done += read;
                        if (total <= 0) continue;
                        int percent = (int)(done * 100 / total);
                        if (percent == lastPercent) continue;
                        lastPercent = percent;
                        progress?.Report(percent);
                    }
                }
            }
        }

        private static string ToHex(byte[] bytes)
        {
            var sb = new StringBuilder(bytes.Length * 2);
            foreach (byte b in bytes) sb.Append(b.ToString("x2"));
            return sb.ToString();
        }

        private static byte[] FromHex(string hex)
        {
            if (string.IsNullOrEmpty(hex)) return null;
            var bytes = new byte[hex.Length / 2];
            for (int i = 0; i < bytes.Length; i++)
                bytes[i] = byte.Parse(hex.Substring(i * 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            return bytes;
        }
    }
}
