using System;

namespace XrmToolBox.ToolLibrary.AppCode
{
    /// <summary>
    /// Coordinates a single tool install: the download runs on the calling (worker) thread,
    /// while progress updates and the installation step are marshaled to the UI thread.
    /// </summary>
    public static class ToolInstallCoordinator
    {
        public static bool ExecuteSingleToolInstall(
            Action<Action> marshalToUi,
            Action onDownloadStarted,
            Action download,
            Action onDownloadCompleted,
            Action onInstallStarted,
            Func<bool> install)
        {
            if (marshalToUi == null) throw new ArgumentNullException(nameof(marshalToUi));
            if (download == null) throw new ArgumentNullException(nameof(download));
            if (install == null) throw new ArgumentNullException(nameof(install));

            if (onDownloadStarted != null) marshalToUi(onDownloadStarted);

            // Runs on the worker thread, never inside marshalToUi.
            download();

            if (onDownloadCompleted != null) marshalToUi(onDownloadCompleted);

            var result = false;
            marshalToUi(() =>
            {
                onInstallStarted?.Invoke();
                result = install();
            });
            return result;
        }

        public static string GetVersionLookupErrorMessage(Exception workerError, int versionCount)
        {
            if (workerError != null)
            {
                return "Unable to retrieve version information for this tool: " + workerError.Message;
            }

            if (versionCount == 0)
            {
                return "No XrmToolBox dependency info have been found for this tool. Please contact the developer";
            }

            return null;
        }
    }
}
