using System;
using System.Text;

namespace PhoenixPatcher.Core
{
    /// <summary>
    /// Rewrites the channel strings inside RT_VERSION so the operating system
    /// names the app correctly.
    ///
    /// A transplanted build is the other channel's executable renamed on disk,
    /// and Windows reads FileDescription from the PE, not the filename. Task
    /// Manager, the taskbar and Alt-Tab therefore keep calling a Stable client
    /// "Discord Development" until the resource is corrected.
    ///
    /// Each replacement is shorter than the original and keeps the slot size, so
    /// the resource directory, the string offsets and the file length are all
    /// untouched. Only entries whose value ends exactly at the match are
    /// rewritten, which leaves the "… Helper (Crash Handler).exe" values alone.
    /// </summary>
    internal static class VersionResourcePatcher
    {
        public static bool Rebrand(string exePath, string product, string exeName, IProgress<string> log)
        {
            using (PeImage image = PeImage.Open(exePath))
            {
                SectionInfo rsrc = image.FindSection(".rsrc");
                if (rsrc == null)
                {
                    log?.Report("warning: .rsrc section missing; identity unchanged");
                    return false;
                }

                long start = rsrc.RawPointer;
                int length = (int)Math.Min(rsrc.RawSize, rsrc.VirtualSize);

                bool changed = false;
                changed |= Replace(image, start, length, "Discord Development", product, log);
                changed |= Replace(image, start, length, "DiscordDevelopment.exe", exeName, log);
                changed |= Replace(image, start, length, "Discord Canary", product, log);
                changed |= Replace(image, start, length, "DiscordCanary.exe", exeName, log);
                changed |= Replace(image, start, length, "Discord PTB", product, log);
                changed |= Replace(image, start, length, "DiscordPTB.exe", exeName, log);

                if (!changed) log?.Report("identity already matches " + product);
                return changed;
            }
        }

        private static bool Replace(
            PeImage image, long start, int length, string from, string to, IProgress<string> log)
        {
            if (string.Equals(from, to, StringComparison.Ordinal)) return false;

            byte[] fromBytes = Encoding.Unicode.GetBytes(from);
            byte[] toBytes = Encoding.Unicode.GetBytes(to);
            if (toBytes.Length > fromBytes.Length)
            {
                log?.Report("warning: '" + to + "' does not fit in '" + from + "'; name kept");
                return false;
            }

            var slot = new byte[fromBytes.Length];
            Buffer.BlockCopy(toBytes, 0, slot, 0, toBytes.Length);

            bool changed = false;
            long end = start + length - fromBytes.Length - 2;
            for (long i = start; i <= end; i++)
            {
                bool match = true;
                for (int k = 0; k < fromBytes.Length; k++)
                {
                    if (image.Data[i + k] == fromBytes[k]) continue;
                    match = false;
                    break;
                }
                if (!match) continue;
                if (image.Data[i + fromBytes.Length] != 0 || image.Data[i + fromBytes.Length + 1] != 0)
                    continue;

                image.PatchAt(i, slot);
                changed = true;
                i += fromBytes.Length - 1;
            }

            if (changed) log?.Report("identity: \"" + from + "\" -> \"" + to + "\"");
            return changed;
        }
    }
}
