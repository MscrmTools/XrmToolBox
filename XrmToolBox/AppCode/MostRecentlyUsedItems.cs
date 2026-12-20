using McTools.Xrm.Connection;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Xml;
using System.Xml.Serialization;
using XrmToolBox.Extensibility;

namespace XrmToolBox.AppCode
{
    public class MostRecentlyUsedItem
    {
        public string ConnectionFileName { get; set; }
        public Guid ConnectionId { get; set; }
        public string ConnectionName { get; set; }
        public DateTime Date { get; set; }
        public string PluginName { get; set; }
    }

    [XmlRoot(ElementName = "ArrayOfMostRecentlyUsedItem", Namespace = "")]
    [XmlInclude(typeof(MostRecentlyUsedItem))]
    public class MostRecentlyUsedItems
    {
        private static MostRecentlyUsedItems instance;

        private MostRecentlyUsedItems()
        {
        }

        public static MostRecentlyUsedItems Instance
        {
            get
            {
                if (instance == null)
                {
                    if (!Load(out instance, out var message))
                    {
                        // Corrupt file was backed up; continue with an empty instance
                        System.Diagnostics.Trace.TraceWarning("XrmToolBox.Mru.xml could not be loaded, using empty list: " + message);
                    }
                }

                return instance;
            }
        }

        [XmlElement("MostRecentlyUsedItem")]
        public List<MostRecentlyUsedItem> Items { get; set; } = new List<MostRecentlyUsedItem>();

        public void RemovePluginsWithNoConnection()
        {
            for (var i = Items.Count - 1; i >= 0; i--)
            {
                if (Items[i].ConnectionId == Guid.Empty)
                {
                    Items.Remove(Items[i]);
                }
            }
        }

        public void Save()
        {
            int count = Options.Instance.MruItemsToDisplay;

            if (Items.Count > count)
            {
                Items.RemoveRange(0, Items.Count - count);
            }

            if (!Directory.Exists(Paths.SettingsPath))
            {
                Directory.CreateDirectory(Paths.SettingsPath);
            }

            var settingsFile = Path.Combine(Paths.SettingsPath, "XrmToolBox.Mru.xml");

            SafeXmlSettingsStore.WriteAtomically(Items, settingsFile);
        }

        private static bool Load(out MostRecentlyUsedItems mrus, out string errorMessage)
        {
            errorMessage = string.Empty;

            if (!Directory.Exists(Paths.SettingsPath))
            {
                Directory.CreateDirectory(Paths.SettingsPath);
            }

            var settingsFile = Path.Combine(Paths.SettingsPath, "XrmToolBox.Mru.xml");

            if (File.Exists(settingsFile))
            {
                if (SafeXmlSettingsStore.TryLoadOrBackupCorrupt(settingsFile,
                        xml => (MostRecentlyUsedItems)XmlSerializerHelper.Deserialize(xml, typeof(MostRecentlyUsedItems)),
                        out var loaded, out var backupPath, out var loadError))
                {
                    mrus = loaded;
                    return true;
                }

                errorMessage = (loadError?.Message ?? "File could not be loaded")
                               + (string.IsNullOrEmpty(backupPath) ? string.Empty : " (corrupt file backed up to " + backupPath + ")");
                mrus = new MostRecentlyUsedItems();
                return false;
            }

            mrus = new MostRecentlyUsedItems();
            return true;
        }
    }
}