using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace XrmToolBox.ToolLibrary.AppCode
{
    public static class PluginDeletionHelper
    {
        public static string NormalizePluginRelativePath(string packageFile)
        {
            if (string.IsNullOrWhiteSpace(packageFile))
            {
                throw new ArgumentException("A plugin package file path is required.", "packageFile");
            }

            var normalizedInput = packageFile.Replace(Path.AltDirectorySeparatorChar, Path.DirectorySeparatorChar);
            var segments = normalizedInput.Split(new[] { Path.DirectorySeparatorChar }, StringSplitOptions.RemoveEmptyEntries);

            if (segments.Any(segment => segment == ".."))
            {
                throw new ArgumentException("Plugin package file paths cannot contain parent traversal.", "packageFile");
            }

            var pluginsIndex = -1;
            for (var index = 0; index < segments.Length; index++)
            {
                if (string.Equals(segments[index], "plugins", StringComparison.OrdinalIgnoreCase))
                {
                    pluginsIndex = index;
                }
            }

            if (pluginsIndex < 0)
            {
                return NormalizeSeparators(Path.GetFileName(normalizedInput));
            }

            if (pluginsIndex == segments.Length - 1)
            {
                throw new ArgumentException("Plugin package file path does not identify a file.", "packageFile");
            }

            return string.Join(Path.DirectorySeparatorChar.ToString(), segments.Skip(pluginsIndex + 1));
        }

        public static List<string> BuildDeletionFiles(IEnumerable<string> pluginFiles, IEnumerable<string> conflictedFiles)
        {
            if (pluginFiles == null)
            {
                throw new ArgumentNullException("pluginFiles");
            }

            var conflicts = new HashSet<string>(
                (conflictedFiles ?? Enumerable.Empty<string>()).Select(NormalizePluginRelativePath),
                StringComparer.OrdinalIgnoreCase);

            return pluginFiles
                .Select(NormalizePluginRelativePath)
                .Where(file => !conflicts.Contains(file))
                .ToList();
        }

        private static string NormalizeSeparators(string path)
        {
            return path.Replace(Path.AltDirectorySeparatorChar, Path.DirectorySeparatorChar);
        }
    }
}
