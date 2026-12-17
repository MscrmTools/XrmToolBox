using System;
using System.Collections.Generic;

namespace XrmToolBox.New
{
    public static class TabCloseCoordinator
    {
        public static bool CloseTab<T>(
            T tab,
            Func<T, bool, bool> closeWithReason,
            Action<T> onClosed,
            bool forceSilent,
            out bool cancelled)
        {
            if (!closeWithReason(tab, forceSilent))
            {
                cancelled = true;
                return false;
            }

            onClosed(tab);
            cancelled = false;
            return true;
        }

        public static bool CloseTabs<T>(
            IReadOnlyList<T> tabs,
            bool requireBatchConfirmation,
            Func<int, bool> confirmBatchClose,
            bool closeEachPluginSilently,
            Func<T, bool, bool> closeWithReason,
            Action<T> onClosed)
        {
            if (requireBatchConfirmation && !confirmBatchClose(tabs.Count))
            {
                return true;
            }

            for (var index = 0; index < tabs.Count; index++)
            {
                bool cancelled;
                if (!CloseTab(
                        tabs[index],
                        closeWithReason,
                        onClosed,
                        closeEachPluginSilently,
                        out cancelled)
                    && cancelled)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
