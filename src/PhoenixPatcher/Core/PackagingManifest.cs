using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace PhoenixPatcher.Core
{
    /// <summary>
    /// discord-packaging.json, round-tripped through a dictionary so unknown
    /// fields (preserved hashes, bundle id) survive the rewrite untouched.
    /// </summary>
    internal sealed class PackagingManifest
    {
        private readonly Dictionary<string, object> _root;
        private readonly JavaScriptSerializer _serializer = new JavaScriptSerializer();

        private PackagingManifest(Dictionary<string, object> root)
        {
            _root = root;
        }

        public static PackagingManifest Load(string path)
        {
            string text = File.ReadAllText(path, Encoding.UTF8);
            Dictionary<string, object> root =
                new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(text);
            if (root == null) throw new InvalidDataException("empty discord-packaging.json");
            return new PackagingManifest(root);
        }

        public string Channel
        {
            get { return GetString("channel"); }
            set { _root["channel"] = value; }
        }

        public string RuntimeExecutable
        {
            get { return GetString("runtime_executable"); }
            set { _root["runtime_executable"] = value; }
        }

        public string FindHelperPath(string fragment)
        {
            foreach (Dictionary<string, object> helper in Helpers())
            {
                string path = helper.TryGetValue("path", out object p) ? p as string : null;
                if (path != null && path.IndexOf(fragment, StringComparison.OrdinalIgnoreCase) >= 0)
                    return path;
            }
            return null;
        }

        private string GetString(string key)
        {
            return _root.TryGetValue(key, out object value) ? value as string : null;
        }

        private IEnumerable<Dictionary<string, object>> Helpers()
        {
            if (!_root.TryGetValue("helpers", out object value)) yield break;
            // JavaScriptSerializer hands back a plain list here, not object[];
            // treating it as a concrete array silently skipped every helper.
            if (value is string) yield break;
            if (!(value is IEnumerable items)) yield break;
            foreach (object item in items)
            {
                var helper = item as Dictionary<string, object>;
                if (helper != null) yield return helper;
            }
        }

        /// <summary>
        /// Renames the crash-handler helper and re-brands every helper's version
        /// resources for the target channel, matching what the installer expects
        /// when the files are renamed on disk.
        /// </summary>
        public void Rebrand(string crashHandlerName, string product)
        {
            foreach (Dictionary<string, object> helper in Helpers())
            {
                string path = helper.TryGetValue("path", out object p) ? p as string : null;
                if (path == null) continue;

                var resources = helper.TryGetValue("version_resources", out object r)
                    ? r as Dictionary<string, object>
                    : null;

                if (path.IndexOf("Crash Handler", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    helper["path"] = crashHandlerName;
                    if (resources != null)
                    {
                        resources["FileDescription"] = crashHandlerName;
                        resources["InternalName"] = crashHandlerName;
                        resources["OriginalFilename"] = crashHandlerName;
                        resources["ProductName"] = product;
                    }
                }
                else if (resources != null)
                {
                    resources["ProductName"] = product;
                    if (string.Equals(path, "discord_media.exe", StringComparison.OrdinalIgnoreCase))
                        resources["FileDescription"] = product + " Helper (Media Engine)";
                }
            }
        }

        public void Save(string path)
        {
            File.WriteAllText(path, _serializer.Serialize(_root), new UTF8Encoding(false));
        }
    }
}
