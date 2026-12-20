using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace XrmToolBox.ToolLibrary.AppCode
{
    public static class NugetNestedPackageHelper
    {
        private const string PluginsSegment = "/plugins/";

        public static bool TryGetPluginRelativePath(Uri partUri, out string relativePath)
        {
            relativePath = string.Empty;
            if (partUri == null)
            {
                return false;
            }

            var decoded = Uri.UnescapeDataString(partUri.OriginalString ?? string.Empty).Replace('\\', '/');
            var index = decoded.IndexOf(PluginsSegment, StringComparison.OrdinalIgnoreCase);
            if (index < 0)
            {
                return false;
            }

            var segments = decoded.Substring(index + PluginsSegment.Length)
                .Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries)
                .ToList();

            if (segments.Count == 0 || segments.Any(s => s == "." || s == ".."))
            {
                return false;
            }

            relativePath = string.Join(Path.DirectorySeparatorChar.ToString(), segments);
            return true;
        }

        public static List<KeyValuePair<string, string>> CollectCachedPluginFiles(string cacheRootPath, string pluginsRootPath)
        {
            var result = new List<KeyValuePair<string, string>>();
            if (string.IsNullOrWhiteSpace(cacheRootPath) || string.IsNullOrWhiteSpace(pluginsRootPath)
                || !Directory.Exists(cacheRootPath))
            {
                return result;
            }

            var cacheRoot = cacheRootPath.TrimEnd('\\', '/');
            var pluginsRoot = pluginsRootPath.TrimEnd('\\', '/');

            var files = Directory.GetFiles(cacheRoot, "*", SearchOption.AllDirectories).ToList();
            files.Sort(StringComparer.OrdinalIgnoreCase);

            foreach (var file in files)
            {
                var rel = file.Substring(cacheRoot.Length).TrimStart('\\', '/');
                result.Add(new KeyValuePair<string, string>(file, Path.Combine(pluginsRoot, rel)));
            }

            return result;
        }
    }
}
