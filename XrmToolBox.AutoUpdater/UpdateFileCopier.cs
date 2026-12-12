using System;
using System.IO;

namespace XrmToolBox.AutoUpdater
{
    public static class UpdateFileCopier
    {
        public static void CopyDirectoryContent(string sourceDir, string destDir, Action<string> reportProgress,
            string actionLabel, string runningExePath = null)
        {
            if (sourceDir == null) throw new ArgumentNullException(nameof(sourceDir));
            if (destDir == null) throw new ArgumentNullException(nameof(destDir));

            var source = new DirectoryInfo(sourceDir);
            Directory.CreateDirectory(destDir);

            foreach (var file in source.GetFiles())
            {
                var destinationPath = Path.Combine(destDir, file.Name);
                if (file.Name.EndsWith(".command.xml", StringComparison.OrdinalIgnoreCase) &&
                    File.Exists(destinationPath))
                {
                    continue;
                }

                if (reportProgress != null)
                {
                    reportProgress(actionLabel + " " + file.Name);
                }

                if (PathsEqual(destinationPath, runningExePath))
                {
                    CopyRunningExecutable(file, destinationPath);
                }
                else
                {
                    file.CopyTo(destinationPath, true);
                }
            }

            foreach (var directory in source.GetDirectories())
            {
                CopyDirectoryContent(directory.FullName, Path.Combine(destDir, directory.Name), reportProgress,
                    actionLabel, runningExePath);
            }
        }

        public static void ApplyUpdateWithRollback(string extractedPackageDir, string installDir, string backupDir,
            Action<string> reportProgress, string runningExePath = null)
        {
            if (extractedPackageDir == null) throw new ArgumentNullException(nameof(extractedPackageDir));
            if (installDir == null) throw new ArgumentNullException(nameof(installDir));
            if (backupDir == null) throw new ArgumentNullException(nameof(backupDir));

            CopyDirectoryContent(installDir, backupDir, reportProgress, "Backing up");

            try
            {
                CopyDirectoryContent(extractedPackageDir, installDir, reportProgress, "Copying", runningExePath);
            }
            catch
            {
                try
                {
                    RestoreBackup(backupDir, installDir);
                }
                catch
                {
                    // The original copy exception is the useful failure. Restoration is best-effort.
                }

                throw;
            }
        }

        private static void CopyRunningExecutable(FileInfo sourceFile, string destinationPath)
        {
            var oldPath = destinationPath + ".old";
            try
            {
                if (File.Exists(oldPath))
                {
                    File.Delete(oldPath);
                }

                File.Move(destinationPath, oldPath);
            }
            catch (IOException)
            {
                sourceFile.CopyTo(destinationPath + ".new", true);
                return;
            }
            catch (UnauthorizedAccessException)
            {
                sourceFile.CopyTo(destinationPath + ".new", true);
                return;
            }

            try
            {
                sourceFile.CopyTo(destinationPath, true);
            }
            catch
            {
                try
                {
                    if (File.Exists(oldPath) && !File.Exists(destinationPath))
                    {
                        File.Move(oldPath, destinationPath);
                    }
                }
                catch
                {
                    // Preserve the original copy exception.
                }

                throw;
            }
        }

        private static bool PathsEqual(string left, string right)
        {
            if (string.IsNullOrEmpty(right)) return false;

            return string.Equals(Path.GetFullPath(left), Path.GetFullPath(right),
                StringComparison.OrdinalIgnoreCase);
        }

        private static void RestoreBackup(string backupDir, string installDir)
        {
            if (Directory.Exists(installDir))
            {
                foreach (var file in Directory.GetFiles(installDir, "*", SearchOption.AllDirectories))
                {
                    try
                    {
                        File.Delete(file);
                    }
                    catch
                    {
                        // The running updater or another locked file may remain; continue restoring the rest.
                    }
                }

                foreach (var directory in Directory.GetDirectories(installDir, "*", SearchOption.AllDirectories))
                {
                    Array.Reverse(directory.ToCharArray());
                    try
                    {
                        if (Directory.Exists(directory) && Directory.GetFileSystemEntries(directory).Length == 0)
                        {
                            Directory.Delete(directory);
                        }
                    }
                    catch
                    {
                    }
                }
            }

            CopyDirectoryContent(backupDir, installDir, null, "Restoring");
        }
    }
}
