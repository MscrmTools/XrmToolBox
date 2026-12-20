using System;
using System.IO;
using System.Text;
using System.Xml;
using System.Xml.Serialization;

namespace XrmToolBox.Extensibility
{
    /// <summary>
    /// Atomic XML settings writer and corrupt-file recovery helper.
    /// </summary>
    public static class SafeXmlSettingsStore
    {
        private static readonly object SyncRoot = new object();

        public static void WriteAtomically(object instance, string filePath)
        {
            if (instance == null)
                throw new ArgumentNullException(nameof(instance));
            if (string.IsNullOrWhiteSpace(filePath))
                throw new ArgumentException("filePath must not be null or whitespace.", nameof(filePath));

            lock (SyncRoot)
            {
                var fullPath = Path.GetFullPath(filePath);
                var directory = Path.GetDirectoryName(fullPath);
                if (!string.IsNullOrEmpty(directory))
                    Directory.CreateDirectory(directory);

                var tempPath = fullPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    var serializer = new XmlSerializer(instance.GetType());
                    using (var stream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
                    using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
                    {
                        serializer.Serialize(writer, instance);
                        writer.Flush();
                        stream.Flush(true);
                    }

                    if (File.Exists(fullPath))
                    {
                        try
                        {
                            // Atomic swap: readers never observe a truncated destination.
                            File.Replace(tempPath, fullPath, null);
                        }
                        catch (IOException)
                        {
                            File.Copy(tempPath, fullPath, true);
                        }
                    }
                    else
                    {
                        File.Copy(tempPath, fullPath, true);
                    }
                }
                finally
                {
                    try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
                }
            }
        }

        public static bool TryLoadOrBackupCorrupt<T>(string filePath, Func<string, T> deserializer, out T result, out string backupPath, out Exception loadError)
        {
            result = default(T);
            backupPath = null;
            loadError = null;

            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
                return false;

            lock (SyncRoot)
            {
                if (!File.Exists(filePath))
                    return false;

                Exception error = null;
                try
                {
                    var content = File.ReadAllText(filePath, Encoding.UTF8);
                    if (string.IsNullOrWhiteSpace(content))
                        throw new XmlException("The settings file is empty.");
                    if (content.IndexOf('\0') >= 0)
                        throw new XmlException("The settings file contains invalid characters.");

                    new XmlDocument().LoadXml(content.TrimStart('﻿'));

                    if (deserializer == null)
                        throw new InvalidOperationException("No deserializer supplied.");
                    var value = deserializer(content);
                    if (value == null)
                        throw new XmlException("The deserializer returned null.");

                    result = value;
                    return true;
                }
                catch (Exception ex)
                {
                    error = ex;
                }

                var bak = filePath + ".corrupt." + DateTime.UtcNow.ToString("yyyyMMddHHmmssfff") + ".bak";
                try
                {
                    File.Copy(filePath, bak, true);
                    File.Delete(filePath);
                }
                catch
                {
                    // Backup is best-effort; the original error is the meaningful signal.
                }

                result = default(T);
                backupPath = bak;
                loadError = error;
                return false;
            }
        }
    }
}
