using System;
using System.IO;

namespace XrmToolBox.AppCode
{
    public static class PluginUpdateApplier
    {
        public static string ApplyStagedFile(string sourceFile, string destinationPath, string pluginsRootPath, string backupRootPath)
        {
            if (string.IsNullOrWhiteSpace(sourceFile))
            {
                throw new ArgumentException("Source file path must not be null or whitespace.", nameof(sourceFile));
            }

            if (string.IsNullOrWhiteSpace(destinationPath))
            {
                throw new ArgumentException("Destination path must not be null or whitespace.", nameof(destinationPath));
            }

            if (!File.Exists(sourceFile))
            {
                return null;
            }

            var sourceFull = Path.GetFullPath(sourceFile);
            var destinationFull = Path.GetFullPath(destinationPath);

            var destinationDirectory = Path.GetDirectoryName(destinationFull);
            if (!string.IsNullOrEmpty(destinationDirectory))
            {
                Directory.CreateDirectory(destinationDirectory);
            }

            string backupPath = null;

            if (File.Exists(destinationFull))
            {
                if (!string.IsNullOrWhiteSpace(backupRootPath))
                {
                    var relative = ComputeRelativePath(destinationFull, pluginsRootPath);
                    backupPath = Path.Combine(Path.GetFullPath(backupRootPath), relative);
                    var backupDirectory = Path.GetDirectoryName(backupPath);
                    if (!string.IsNullOrEmpty(backupDirectory))
                    {
                        Directory.CreateDirectory(backupDirectory);
                    }

                    File.Copy(destinationFull, backupPath, true);
                }

                File.Delete(destinationFull);
            }

            File.Move(sourceFull, destinationFull);

            return backupPath;
        }

        private static string ComputeRelativePath(string destinationFull, string pluginsRootPath)
        {
            if (string.IsNullOrWhiteSpace(pluginsRootPath))
            {
                return Path.GetFileName(destinationFull);
            }

            var baseFull = Path.GetFullPath(pluginsRootPath);
            if (!baseFull.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal))
            {
                baseFull += Path.DirectorySeparatorChar;
            }

            if (destinationFull.Length > baseFull.Length
                && destinationFull.StartsWith(baseFull, StringComparison.OrdinalIgnoreCase))
            {
                return destinationFull.Substring(baseFull.Length);
            }

            return Path.GetFileName(destinationFull);
        }
    }
}
