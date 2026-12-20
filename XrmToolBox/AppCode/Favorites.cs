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
    public class Favorite
    {
        public Guid ConnectionId { get; set; }
        public string ConnectionName { get; set; }
        public string ConnectionFileName { get; set; }
        public string PluginName { get; set; }
    }

    [XmlRoot(ElementName = "ArrayOfFavorite", Namespace = "")]
    [XmlInclude(typeof(Favorites))]
    public class Favorites
    {
        private static Favorites instance;

        private Favorites()
        {
        }

        public static Favorites Instance
        {
            get
            {
                if (instance == null)
                {
                    if (!Load(out instance, out var message))
                    {
                        // Corrupt file was backed up; continue with an empty instance
                        System.Diagnostics.Trace.TraceWarning("XrmToolBox.Favorites.xml could not be loaded, using empty list: " + message);
                    }
                }

                return instance;
            }
        }

        [XmlElement("Favorite")]
        public List<Favorite> Items { get; set; } = new List<Favorite>();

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

            var settingsFile = Path.Combine(Paths.SettingsPath, "XrmToolBox.Favorites.xml");

            SafeXmlSettingsStore.WriteAtomically(Items, settingsFile);
        }

        private static bool Load(out Favorites favorites, out string errorMessage)
        {
            errorMessage = string.Empty;

            if (!Directory.Exists(Paths.SettingsPath))
            {
                Directory.CreateDirectory(Paths.SettingsPath);
            }

            var settingsFile = Path.Combine(Paths.SettingsPath, "XrmToolBox.Favorites.xml");

            if (File.Exists(settingsFile))
            {
                if (SafeXmlSettingsStore.TryLoadOrBackupCorrupt(settingsFile,
                        xml => (Favorites)XmlSerializerHelper.Deserialize(xml, typeof(Favorites)),
                        out var loaded, out var backupPath, out var loadError))
                {
                    favorites = loaded;
                    return true;
                }

                errorMessage = (loadError?.Message ?? "File could not be loaded")
                               + (string.IsNullOrEmpty(backupPath) ? string.Empty : " (corrupt file backed up to " + backupPath + ")");
                favorites = new Favorites();
                return false;
            }

            favorites = new Favorites();
            return true;
        }
    }
}