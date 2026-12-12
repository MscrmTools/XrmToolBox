using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace XrmToolBox.AppCode
{
    public static class PluginFileRemover
    {
        public static void DeletePluginFiles(string xrmToolBoxPath, string pluginsPath, IEnumerable<string> relativeFiles)
        {
            if (xrmToolBoxPath == null) throw new ArgumentNullException("xrmToolBoxPath");
            if (pluginsPath == null) throw new ArgumentNullException("pluginsPath");
            if (relativeFiles == null) throw new ArgumentNullException("relativeFiles");

            var rootPath = NormalizeDirectoryPath(xrmToolBoxPath);
            var pluginRootPath = NormalizeDirectoryPath(pluginsPath);
            var directories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var candidates = relativeFiles.Select(relativeFile => GetCandidates(rootPath, pluginRootPath, relativeFile)).ToList();

            foreach (var candidate in candidates)
            {
                var pathToDelete = File.Exists(candidate.Item1) ? candidate.Item1 :
                    File.Exists(candidate.Item2) ? candidate.Item2 : null;

                if (pathToDelete != null)
                {
                    File.Delete(pathToDelete);
                }

                var directory = Path.GetDirectoryName(candidate.Item2);
                while (directory != null && IsStrictlyWithin(directory, pluginRootPath))
                {
                    directories.Add(directory);
                    directory = Path.GetDirectoryName(directory);
                }
            }

            foreach (var directory in directories
                .OrderByDescending(PathDepth)
                .ThenBy(path => path, StringComparer.OrdinalIgnoreCase))
            {
                if (Directory.Exists(directory) && !Directory.EnumerateFileSystemEntries(directory).Any())
                {
                    Directory.Delete(directory);
                }
            }
        }

        private static Tuple<string, string> GetCandidates(string rootPath, string pluginRootPath, string relativeFile)
        {
            if (string.IsNullOrWhiteSpace(relativeFile))
            {
                throw new ArgumentException("Plugin file paths cannot be empty.", "relativeFiles");
            }

            if (Path.IsPathRooted(relativeFile))
            {
                throw new ArgumentException("Plugin file paths must be relative.", "relativeFiles");
            }

            return new Tuple<string, string>(
                GetSafePath(rootPath, relativeFile),
                GetSafePath(pluginRootPath, relativeFile));
        }

        private static string GetSafePath(string rootPath, string relativeFile)
        {
            var path = Path.GetFullPath(Path.Combine(rootPath, relativeFile));
            if (!IsWithin(path, rootPath))
            {
                throw new ArgumentException("Plugin file path escapes the allowed directory.", "relativeFiles");
            }

            return path;
        }

        private static string NormalizeDirectoryPath(string path)
        {
            var fullPath = Path.GetFullPath(path);
            var rootPath = Path.GetPathRoot(fullPath);
            return fullPath.Length == rootPath.Length
                ? fullPath
                : fullPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }

        private static bool IsWithin(string path, string rootPath)
        {
            return PathEquals(path, rootPath) || IsStrictlyWithin(path, rootPath);
        }

        private static bool IsStrictlyWithin(string path, string rootPath)
        {
            return path.StartsWith(rootPath + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        }

        private static bool PathEquals(string left, string right)
        {
            return string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
        }

        private static int PathDepth(string path)
        {
            return path.Split(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar },
                StringSplitOptions.RemoveEmptyEntries).Length;
        }
    }
}
