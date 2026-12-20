using System;
using System.Collections.Generic;

namespace XrmToolBox.AppCode
{
    /// <summary>
    /// Pure helpers for connection identity and MRU matching (#1324, #1343).
    /// </summary>
    public static class ConnectionIdentityHelper
    {
        public static bool IsSameConnectionId(Guid? activeConnectionId, string activeConnectionName, Guid? requestedConnectionId, string requestedConnectionName)
        {
            if (!activeConnectionId.HasValue || !requestedConnectionId.HasValue)
            {
                return false;
            }

            if (activeConnectionId.Value != Guid.Empty || requestedConnectionId.Value != Guid.Empty)
            {
                return activeConnectionId.Value == requestedConnectionId.Value;
            }

            return !string.IsNullOrEmpty(activeConnectionName)
                && string.Equals(activeConnectionName, requestedConnectionName, StringComparison.Ordinal);
        }

        public static string FormatMruDisplayLabel(string connectionFileName, string connectionName)
        {
            string name = connectionName?.Trim() ?? string.Empty;
            if (name.Length == 0)
            {
                return string.Empty;
            }

            string file = connectionFileName?.Trim() ?? string.Empty;
            if (file.Length == 0 || file == "Default")
            {
                return name;
            }

            return file + " - " + name;
        }

        public static int FindMatchingMruIndex(IList<KeyValuePair<Guid, string>> existingItems, Guid incomingConnectionId, string incomingPluginName)
        {
            if (existingItems == null || string.IsNullOrWhiteSpace(incomingPluginName))
            {
                return -1;
            }

            for (int i = 0; i < existingItems.Count; i++)
            {
                if (existingItems[i].Key == incomingConnectionId
                    && string.Equals(existingItems[i].Value, incomingPluginName, StringComparison.OrdinalIgnoreCase))
                {
                    return i;
                }
            }

            return -1;
        }
    }
}
