using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace PhoenixPatcher.Core
{
    /// <summary>
    /// Unpacks the payload from a password-protected 7z archive.
    ///
    /// The password is compiled into the patcher, so the archive is not openable
    /// by hand. That is obfuscation, not secrecy: anyone who inspects the binary
    /// can recover it. What the archive actually buys is size — 676 MB of payload
    /// in 181 MB — and the fact that the contents are not one double-click away.
    /// </summary>
    internal static class PayloadArchive
    {
        private const string Extension = ".7z";
        private const int ExtractionTimeoutMs = 20 * 60 * 1000;

        // "Phx!2f8c1aQz#2026" xor 0x5B. Kept in step with tools\make-dist.ps1;
        // stored this way only so a strings dump of the exe does not print it.
        private static readonly byte[] PasswordCipher =
        {
            0x0B, 0x33, 0x23, 0x7A, 0x69, 0x3D, 0x63, 0x38,
            0x6A, 0x3A, 0x0A, 0x21, 0x78, 0x69, 0x6B, 0x69, 0x6D,
        };

        private const byte PasswordKey = 0x5B;

        public static string Password
        {
            get
            {
                var chars = new char[PasswordCipher.Length];
                for (int i = 0; i < chars.Length; i++)
                    chars[i] = (char)(PasswordCipher[i] ^ PasswordKey);
                return new string(chars);
            }
        }

        public static bool IsArchive(string path)
        {
            return !string.IsNullOrEmpty(path)
                && string.Equals(Path.GetExtension(path), Extension, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Pulls the version out of a name like Data-2.0.101497.7z so the picker
        /// can label an archive before anything is unpacked. Returns null when the
        /// name carries no version; the install then reads it from the unpacked
        /// executable, which is the only authoritative source.
        /// </summary>
        public static string VersionFromFileName(string path)
        {
            string name = Path.GetFileNameWithoutExtension(path);
            if (string.IsNullOrEmpty(name)) return null;
            int dash = name.LastIndexOf('-');
            if (dash < 0 || dash + 1 >= name.Length) return null;
            string candidate = name.Substring(dash + 1);
            return LooksLikeVersion(candidate) ? candidate : null;
        }

        private static bool LooksLikeVersion(string text)
        {
            bool dot = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '.')
                {
                    dot = true;
                    continue;
                }
                if (c < '0' || c > '9') return false;
            }
            return dot && text[0] != '.' && text[text.Length - 1] != '.';
        }

        /// <summary>
        /// Extracts every entry into <paramref name="target"/>. The archive is
        /// built from inside the payload folder, so entries are flat: the result
        /// is the build directory itself, not a Data\ folder inside it.
        /// </summary>
        public static void Extract(
            string archive, string target, IProgress<string> log, IProgress<int> progress)
        {
            string tool = FindTool();
            Directory.CreateDirectory(target);

            var info = new ProcessStartInfo(tool)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            info.Arguments = "x -y -bsp1 -bso0 -bse1"
                + " -o\"" + target + "\""
                + " -p\"" + Password + "\""
                + " \"" + archive + "\"";

            var errors = new StringBuilder();
            int lastPercent = -1;

            using (Process process = Process.Start(info))
            {
                if (process == null) throw new InvalidOperationException("could not start " + tool);

                process.OutputDataReceived += (sender, e) =>
                {
                    if (e.Data == null) return;
                    int percent = ParsePercent(e.Data);
                    if (percent < 0 || percent == lastPercent) return;
                    lastPercent = percent;
                    progress?.Report(percent);
                    if (percent % 10 == 0) log?.Report("unpacking " + percent + "%");
                };

                process.ErrorDataReceived += (sender, e) =>
                {
                    if (string.IsNullOrWhiteSpace(e.Data)) return;
                    lock (errors) errors.AppendLine(e.Data);
                };

                process.BeginOutputReadLine();
                process.BeginErrorReadLine();

                if (!process.WaitForExit(ExtractionTimeoutMs))
                {
                    try { process.Kill(); } catch (InvalidOperationException) { }
                    throw new TimeoutException("unpacking the payload took longer than 20 minutes");
                }

                // WaitForExit() without a timeout is what drains the async readers.
                process.WaitForExit();

                if (process.ExitCode != 0)
                {
                    string detail;
                    lock (errors) detail = errors.ToString().Trim();
                    throw new InvalidOperationException(
                        tool + " failed (exit " + process.ExitCode + ")"
                        + (detail.Length == 0 ? "" : ": " + Tail(detail, 400)));
                }
            }

            progress?.Report(100);
        }

        /// <summary>
        /// 7zr writes progress to stdout as "  42%" separated by carriage returns
        /// when the stream is redirected, so the percentage is the only token that
        /// carries the position.
        /// </summary>
        private static int ParsePercent(string line)
        {
            int sign = line.IndexOf('%');
            if (sign <= 0) return -1;
            int start = sign - 1;
            while (start >= 0 && line[start] >= '0' && line[start] <= '9') start--;
            if (start == sign - 1) return -1;
            int value;
            if (!int.TryParse(line.Substring(start + 1, sign - start - 1), out value)) return -1;
            return value >= 0 && value <= 100 ? value : -1;
        }

        private static string Tail(string text, int length)
        {
            return text.Length <= length ? text : text.Substring(text.Length - length);
        }

        /// <summary>
        /// 7zr.exe travels next to the patcher. The other names cover a folder
        /// where someone dropped a full 7-Zip instead, and the Program Files copy
        /// covers an exe that was run on its own without the rest of the bundle.
        /// </summary>
        private static string FindTool()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            foreach (string name in new[] { "7zr.exe", "7za.exe", "7z.exe" })
            {
                string path = Path.Combine(baseDir, name);
                if (File.Exists(path)) return path;
            }

            foreach (Environment.SpecialFolder folder in new[]
                     {
                         Environment.SpecialFolder.ProgramFiles,
                         Environment.SpecialFolder.ProgramFilesX86,
                     })
            {
                string root = Environment.GetFolderPath(folder);
                if (string.IsNullOrEmpty(root)) continue;
                string path = Path.Combine(Path.Combine(root, "7-Zip"), "7z.exe");
                if (File.Exists(path)) return path;
            }

            string pathVariable = Environment.GetEnvironmentVariable("PATH");
            if (!string.IsNullOrEmpty(pathVariable))
            {
                foreach (string entry in pathVariable.Split(Path.PathSeparator))
                {
                    if (string.IsNullOrWhiteSpace(entry)) continue;
                    string path;
                    try { path = Path.Combine(entry.Trim(), "7z.exe"); }
                    catch (ArgumentException) { continue; }
                    if (File.Exists(path)) return path;
                }
            }

            throw new FileNotFoundException(
                "7zr.exe is missing next to the patcher; unpack the bundle again");
        }
    }
}
