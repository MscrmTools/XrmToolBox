using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Packaging;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Xml;
using XrmToolBox.Extensibility;
using XrmToolBox.Extensibility.Interfaces;
using XrmToolBox.Extensibility.Manifest;
using XrmToolBox.ToolLibrary.AppCode;
using XrmToolBox.ToolLibrary.Forms;

namespace XrmToolBox.ToolLibrary
{
    [Flags]
    public enum PackageInstallAction
    {
        None = 1,
        Install = 2,
        Update = 4,
        Unavailable = 8
    }

    public class ToolLibrary : IToolLibrary
    {
        #region variables

        public static readonly Version MinCompatibleVersion = new Version(1, 2015, 12, 20);
        private readonly PluginDeletions pendingDeletions;
        private readonly PluginUpdates pendingUpdates;
        private readonly IToolLibrarySettings settings;
        private readonly object nugetServiceIndexLock = new object();
        private Task<NugetServiceIndex> nugetServiceIndexTask;
        private PackageVersion connectionControlsPackage;
        private FileInfo[] plugins;
        public HttpClient HttpClient { get; private set; }

        #endregion variables

        public ToolLibrary(IToolLibrarySettings settings, Dictionary<string, string> repositories)
        {
            this.settings = settings;
            HttpClient = new HttpClient();
            Repositories = repositories;
            if (Repositories.Count == 0)
            {
                if (!string.IsNullOrEmpty(settings.RepositoryUrl))
                {
                    if (settings.RepositoryUrl == "https://www.xrmtoolbox.com/_odata/plugins")
                    {
                        settings.RepositoryUrl = "https://www.xrmtoolbox.com/_api/mctools_plugins?$expand=mctools_ContactId($select=mctools_ismvp)";
                    }

                    Repositories.Add("Default", settings.RepositoryUrl);
                }

                if (!string.IsNullOrEmpty(settings.AdditionalRepositories))
                {
                    foreach (var repository in settings.AdditionalRepositories.Split(Environment.NewLine.ToCharArray()))
                    {
                        var parts = repository.Split('|');
                        if (parts.Length != 2) continue;

                        Repositories.Add(parts[0], parts[1]);
                    }
                }
            }

            pendingUpdates = LoadPendingFile<PluginUpdates>("Update.xml") ?? new PluginUpdates();
            pendingUpdates.PreviousProcessId = Process.GetCurrentProcess().Id;

            pendingDeletions = LoadPendingFile<PluginDeletions>("Deletion.xml") ?? new PluginDeletions();
            pendingDeletions.PreviousProcessId = Process.GetCurrentProcess().Id;

            try
            {
                WebRequestHelper.MakeGet("https://www.xrmtoolbox.com/_api/mctools_categories");
            }
            catch
            {
                HasConnectivityToXrmToolBoxPortal = false;
            }
        }

        #region Event Handlers

        public event EventHandler OnToolsMetadataRefreshRequested;

        public event EventHandler PluginsUpdated;

        #endregion Event Handlers

        #region Properties

        public bool AllowConnectionControlPreRelease { get; set; }
        public List<string> Categories { get; set; }
        public bool HasConnectivityToXrmToolBoxPortal { get; set; } = true;
        public PluginDeletions PendingDeletions => pendingDeletions;
        public PluginUpdates PendingUpdates => pendingUpdates;
        public int PluginsCount => XrmToolBoxPlugins?.Plugins.Count ?? 0;
        public int PluginsUpdatesCount => XrmToolBoxPlugins?.Plugins.Count(p => p.Action == PackageInstallAction.Update) ?? 0;
        public Dictionary<string, string> Repositories { get; private set; }
        public IToolLibrarySettings ToolLibrarySettings => settings;
        public List<IXrmToolBoxLibraryTool> Tools => XrmToolBoxPlugins.Plugins.Select(p => (IXrmToolBoxLibraryTool)p).ToList();
        public XtbPlugins XrmToolBoxPlugins { get; set; }

        #endregion Properties

        #region Methods

        public void AnalyzePackage(XtbPlugin plugin, Version targetVersion = null)
        {
            if (targetVersion != null)
                targetVersion = targetVersion.Simplify();

            plugins = new DirectoryInfo(Paths.PluginsPath).GetFiles();
            var files = plugin.Files;

            bool install = false, update = false, otherFilesFound = false;

            Version version;

            if (string.IsNullOrEmpty(plugin.MinimalXrmToolBoxVersion) || !Version.TryParse(plugin.MinimalXrmToolBoxVersion, out version))
            {
                plugin.Compatibilty = CompatibleState.Other;
            }
            else
            {
                plugin.Compatibilty = IsPluginDependencyCompatible(version);
            }

            var currentVersion = new Version(int.MaxValue, int.MaxValue, int.MaxValue, int.MaxValue);
            var currentVersionFound = false;

            var manifest = ManifestLoader.LoadDefaultManifest();

            foreach (var file in files)
            {
                if (Path.GetFileName(file).Length == 0)
                    continue;

                var directoryName = Path.GetDirectoryName(file);
                if (directoryName == null)
                {
                    continue;
                }

                if (directoryName.ToLower().EndsWith("plugins"))
                {
                    // Only check version of files in the Plugins folder
                    var existingPluginFile = plugins.FirstOrDefault(p => file.ToLower().EndsWith(p.Name.ToLower()));
                    if (existingPluginFile == null)
                    {
                        install = true;
                    }
                    else
                    {
                        var pluginInfo = manifest.PluginMetadata
                            .FirstOrDefault(p => p.AssemblyFilename.ToLower() == existingPluginFile.FullName.ToLower());

                        // If a file is found, we check version only if the file
                        // contains classes that implement IXrmToolBoxPlugin
                        if (pluginInfo == null)
                        {
                            otherFilesFound = true;
                            continue;
                        }

                        var existingFileVersion = new Version(pluginInfo.Version);

                        if (existingFileVersion < currentVersion)
                        {
                            currentVersion = existingFileVersion;
                            currentVersionFound = true;
                        }

                        existingFileVersion = existingFileVersion.Simplify();

                        if (targetVersion == null && existingFileVersion < new Version(plugin.Version).Simplify()
                            || targetVersion != null && existingFileVersion < targetVersion.Simplify())
                        {
                            update = true;
                        }
                    }
                }
            }

            if (currentVersionFound)
            {
                plugin.CurrentVersion = currentVersion;
            }

            if (otherFilesFound || update)
            {
                plugin.RequiresXtbRestart = true;
            }

            if (plugin.Compatibilty != CompatibleState.Compatible)
            {
                plugin.Action = PackageInstallAction.Unavailable;
            }
            else if (update)
            {
                plugin.Action = PackageInstallAction.Update;
            }
            else if (install)
            {
                plugin.Action = PackageInstallAction.Install;
            }
            else
            {
                plugin.Action = PackageInstallAction.None;
            }
        }

        public void DownloadPackage(ToolOperationEventArgs e, PluginUpdates pus)
        {
            var cachePackagePath = Path.Combine(Paths.XrmToolBoxPath, "NugetPlugins", $"{e.Plugin.NugetId}.{e.Version}");

            string fullPath, destinationFile;
            if (!Directory.Exists(cachePackagePath))
            {
                Directory.CreateDirectory(cachePackagePath);

                try
                {
                    Uri pathUri = new Uri(e.Plugin.DownloadUrl);
                    byte[] packageBytes;
                    if (pathUri.Scheme == "http" || pathUri.Scheme == "https")
                    {
                        packageBytes = HttpClient.GetByteArrayAsync(e.DownloadUrl).GetAwaiter().GetResult();
                    }
                    else if (pathUri.Scheme == "file")
                    {
                        packageBytes = File.ReadAllBytes(e.DownloadUrl);
                    }
                    else
                    {
                        throw new Exception($"Unsupported file path scheme {pathUri.Scheme}");
                    }

                    using (var ms = new MemoryStream())
                    {
                        ms.Write(packageBytes, 0, packageBytes.Length);
                        var package = Package.Open(ms);

                        bool found = false;

                        foreach (var part in package.GetParts())
                        {
                            if (part.Uri.ToString().ToLower().IndexOf("/plugins/") < 0) continue;

                            found = true;

                            var fileName = part.Uri.ToString().Split(new string[] { "/Plugins/", "/plugins/" }, StringSplitOptions.RemoveEmptyEntries).Last();
                            fullPath = Path.Combine(cachePackagePath, fileName);
                            destinationFile = Path.Combine(Paths.PluginsPath, fileName);

                            var directory = Path.GetDirectoryName(fullPath);
                            if (!Directory.Exists(directory)) Directory.CreateDirectory(directory);

                            using (var partStream = part.GetStream())
                            {
                                using (var fileStream = File.Create(fullPath))
                                {
                                    partStream.Seek(0, SeekOrigin.Begin);
                                    partStream.CopyTo(fileStream);
                                }
                            }

                            // XrmToolBox restart is required when a plugin has to be
                            // updated or when a new plugin shares files with other
                            // plugin(s) already installed
                            if (e.Plugin.RequiresXtbRestart || e.Plugin.Action == PackageInstallAction.Install)
                            {
                                pus.Plugins.Add(new PluginUpdate
                                {
                                    Name = e.Plugin.Name,
                                    Source = fullPath,
                                    Destination = destinationFile,
                                    RequireRestart = e.Plugin.RequiresXtbRestart
                                });
                            }
                        }

                        if (!found)
                        {
                            throw new Exception("No plugin files found in package");
                        }
                    }
                }
                catch
                {
                    // Clean up partially extracted package folder on failure
                    if (Directory.Exists(cachePackagePath))
                    {
                        try
                        {
                            Directory.Delete(cachePackagePath, true);
                        }
                        catch
                        {
                            // Best effort cleanup - ignore errors during cleanup
                        }
                    }
                    throw;
                }
            }
            else
            {
                AddFilesToUpdate(cachePackagePath, string.Empty, pus, e.Plugin);
            }
        }

        public async Task<PackageVersion> GetPackageVersion(string packageName)
        {
            var versions = await GetNugetPackageVersionsAsync(packageName).ConfigureAwait(false);
            var allowPrerelease = AllowConnectionControlPreRelease && packageName == "MscrmTools.Xrm.Connection";
            var latestVersion = versions
                .Where(IsListed)
                .Where(version => allowPrerelease || !IsPrerelease(version))
                .OrderBy(version => version, NugetRegistrationVersionComparer.Instance)
                .LastOrDefault();

            if (latestVersion == null)
            {
                throw new InvalidOperationException($"No listed versions were found for NuGet package '{packageName}'.");
            }

            return await GetSpecificPackageVersion(packageName, latestVersion).ConfigureAwait(false);
        }

        public async Task<IReadOnlyCollection<JToken>> GetNugetPackageVersionsAsync(string packageName)
        {
            var searchResult = await GetNugetPackageSearchResultAsync(packageName).ConfigureAwait(false);
            var registrationUrl = await GetNugetPackageRegistrationUrlAsync(packageName, searchResult).ConfigureAwait(false);
            var response = await HttpClient.GetAsync(registrationUrl).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            var registration = JObject.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
            var versions = new List<JToken>();

            foreach (var page in registration["items"] as JArray ?? new JArray())
            {
                var pageItems = page["items"] as JArray;
                if (pageItems == null)
                {
                    var pageUrl = page["@id"]?.ToString();
                    if (string.IsNullOrWhiteSpace(pageUrl))
                    {
                        throw new InvalidOperationException($"The NuGet registration for '{packageName}' contains a page without items or a URL.");
                    }

                    var pageResponse = await HttpClient.GetAsync(pageUrl).ConfigureAwait(false);
                    pageResponse.EnsureSuccessStatusCode();
                    var pageData = JObject.Parse(await pageResponse.Content.ReadAsStringAsync().ConfigureAwait(false));
                    pageItems = pageData["items"] as JArray;
                }

                if (pageItems == null)
                {
                    throw new InvalidOperationException($"The NuGet registration page for '{packageName}' does not contain package versions.");
                }

                versions.AddRange(pageItems);
            }

            return versions;
        }

        public async Task<JObject> GetNugetPackageSearchResultAsync(string packageName)
        {
            var serviceIndex = await GetNugetServiceIndexAsync().ConfigureAwait(false);
            var searchUri = new UriBuilder(serviceIndex.SearchQueryService);
            var query = searchUri.Query.TrimStart('?');
            searchUri.Query = $"{(string.IsNullOrEmpty(query) ? string.Empty : query + "&")}q={Uri.EscapeDataString(packageName)}";

            var response = await HttpClient.GetAsync(searchUri.Uri).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            var result = JObject.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
            var package = (result["data"] as JArray)?.OfType<JObject>()
                .FirstOrDefault(item => string.Equals(item["id"]?.ToString(), packageName, StringComparison.OrdinalIgnoreCase));

            if (package == null)
            {
                throw new InvalidOperationException($"NuGet package '{packageName}' was not found in the configured source.");
            }

            return package;
        }

        public async Task<string> GetNugetPackageRegistrationUrlAsync(string packageName, JObject searchResult)
        {
            var serviceIndex = await GetNugetServiceIndexAsync().ConfigureAwait(false);
            if (!string.IsNullOrEmpty(serviceIndex.RegistrationsBaseUrl))
            {
                return new Uri(new Uri(serviceIndex.RegistrationsBaseUrl.TrimEnd('/') + "/"),
                    $"{Uri.EscapeDataString(packageName.ToLowerInvariant())}/index.json").AbsoluteUri;
            }

            var registrationUrl = searchResult["registration"]?.ToString();
            if (string.IsNullOrWhiteSpace(registrationUrl))
            {
                throw new InvalidOperationException($"The NuGet source did not provide registration metadata for package '{packageName}'.");
            }

            return registrationUrl;
        }

        private Task<NugetServiceIndex> GetNugetServiceIndexAsync()
        {
            lock (nugetServiceIndexLock)
            {
                if (nugetServiceIndexTask == null || nugetServiceIndexTask.IsFaulted || nugetServiceIndexTask.IsCanceled)
                {
                    nugetServiceIndexTask = LoadNugetServiceIndexAsync();
                }

                return nugetServiceIndexTask;
            }
        }

        private async Task<NugetServiceIndex> LoadNugetServiceIndexAsync()
        {
            var source = settings.NugetSourceUrl?.Trim().TrimEnd('/');
            if (string.IsNullOrWhiteSpace(source))
            {
                throw new InvalidOperationException("The NuGet source URL is not configured.");
            }

            if (!source.EndsWith("/index.json", StringComparison.OrdinalIgnoreCase))
            {
                return new NugetServiceIndex
                {
                    SearchQueryService = source.EndsWith("/query", StringComparison.OrdinalIgnoreCase)
                        ? source
                        : source + "/query"
                };
            }

            var indexUri = new Uri(source, UriKind.Absolute);
            var response = await HttpClient.GetAsync(indexUri).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            var index = JObject.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
            var resources = index["resources"] as JArray;
            var searchService = FindNugetResource(resources, "SearchQueryService");
            if (searchService == null || string.IsNullOrWhiteSpace(searchService["@id"]?.ToString()))
            {
                throw new InvalidOperationException("The configured NuGet v3 service index does not contain a SearchQueryService.");
            }

            var registrationService = FindNugetResource(resources, "RegistrationsBaseUrl");
            var packageContentService = FindNugetResource(resources, "PackageBaseAddress");
            return new NugetServiceIndex
            {
                SearchQueryService = new Uri(indexUri, searchService["@id"].ToString()).AbsoluteUri,
                RegistrationsBaseUrl = registrationService == null || string.IsNullOrWhiteSpace(registrationService["@id"]?.ToString())
                    ? null
                    : new Uri(indexUri, registrationService["@id"].ToString()).AbsoluteUri,
                PackageBaseAddress = packageContentService == null || string.IsNullOrWhiteSpace(packageContentService["@id"]?.ToString())
                    ? null
                    : new Uri(indexUri, packageContentService["@id"].ToString()).AbsoluteUri
            };
        }

        private static JObject FindNugetResource(JArray resources, string resourceType)
        {
            return resources?.OfType<JObject>().FirstOrDefault(resource =>
            {
                var type = resource["@type"];
                var types = type as JArray;
                return types != null
                    ? types.Any(value => value.ToString().StartsWith(resourceType, StringComparison.OrdinalIgnoreCase))
                    : type != null && type.ToString().StartsWith(resourceType, StringComparison.OrdinalIgnoreCase);
            });
        }

        private static JObject GetCatalogEntry(JToken version)
        {
            var catalogEntry = version["catalogEntry"] as JObject;
            if (catalogEntry == null)
            {
                throw new InvalidOperationException("The NuGet registration version does not contain inline catalog metadata.");
            }

            return catalogEntry;
        }

        private static Version GetVersion(JToken version)
        {
            var fullVersion = GetCatalogEntry(version)["version"]?.ToString();
            Version parsedVersion;
            if (string.IsNullOrWhiteSpace(fullVersion) || !Version.TryParse(fullVersion.Split('-')[0], out parsedVersion))
            {
                throw new InvalidOperationException($"The NuGet registration contains an invalid package version '{fullVersion}'.");
            }

            return new Version(
                parsedVersion.Major,
                parsedVersion.Minor,
                Math.Max(parsedVersion.Build, 0),
                Math.Max(parsedVersion.Revision, 0));
        }

        private static bool IsListed(JToken version)
        {
            var listed = GetCatalogEntry(version)["listed"];
            return listed == null || listed.Value<bool>();
        }

        private static bool IsPrerelease(JToken version)
        {
            return GetCatalogEntry(version)["version"]?.ToString().IndexOf("-", StringComparison.Ordinal) >= 0;
        }

        private static string GetPrereleaseLabel(JToken version)
        {
            var fullVersion = GetCatalogEntry(version)["version"]?.ToString() ?? string.Empty;
            var separatorIndex = fullVersion.IndexOf("-", StringComparison.Ordinal);
            return separatorIndex < 0 ? string.Empty : fullVersion.Substring(separatorIndex + 1);
        }

        private sealed class NugetRegistrationVersionComparer : IComparer<JToken>
        {
            public static readonly NugetRegistrationVersionComparer Instance = new NugetRegistrationVersionComparer();

            public int Compare(JToken x, JToken y)
            {
                var versionComparison = GetVersion(x).CompareTo(GetVersion(y));
                if (versionComparison != 0)
                {
                    return versionComparison;
                }

                var xPrerelease = GetPrereleaseLabel(x);
                var yPrerelease = GetPrereleaseLabel(y);
                if (string.IsNullOrEmpty(xPrerelease))
                {
                    return string.IsNullOrEmpty(yPrerelease) ? 0 : 1;
                }

                if (string.IsNullOrEmpty(yPrerelease))
                {
                    return -1;
                }

                var xParts = xPrerelease.Split('.');
                var yParts = yPrerelease.Split('.');
                var count = Math.Min(xParts.Length, yParts.Length);
                for (var index = 0; index < count; index++)
                {
                    long xNumber;
                    long yNumber;
                    var xIsNumber = long.TryParse(xParts[index], out xNumber);
                    var yIsNumber = long.TryParse(yParts[index], out yNumber);
                    int comparison;

                    if (xIsNumber && yIsNumber)
                    {
                        comparison = xNumber.CompareTo(yNumber);
                    }
                    else if (xIsNumber)
                    {
                        comparison = -1;
                    }
                    else if (yIsNumber)
                    {
                        comparison = 1;
                    }
                    else
                    {
                        comparison = string.Compare(xParts[index], yParts[index], StringComparison.OrdinalIgnoreCase);
                    }

                    if (comparison != 0)
                    {
                        return comparison;
                    }
                }

                return xParts.Length.CompareTo(yParts.Length);
            }
        }

        private sealed class NugetServiceIndex
        {
            public string SearchQueryService { get; set; }
            public string RegistrationsBaseUrl { get; set; }
            public string PackageBaseAddress { get; set; }
        }

        public XtbPlugin GetPluginByFileName(string filename)
        {
            if (XrmToolBoxPlugins == null && HasConnectivityToXrmToolBoxPortal)
            {
                LoadTools().Wait();
            }

            return XrmToolBoxPlugins?.Plugins.FirstOrDefault(p => p.Files.Any(f => f.ToLower().IndexOf(filename.ToLower(), StringComparison.Ordinal) >= 0));
        }

        public string GetPluginProjectUrlByFileName(string fileName)
        {
            XtbPlugin plugin = GetPluginByFileName(fileName);
            return plugin?.ProjectUrl;
        }

        public IXrmToolBoxLibraryTool GetPluginUpdateByFile(string location)
        {
            var fi = new FileInfo(location);
            var plugin = XrmToolBoxPlugins.Plugins.FirstOrDefault(p => p.Files.Any(f => f.ToLower().Contains(fi.Name.ToLower())));
            if (plugin != null && plugin.Action == PackageInstallAction.Update)
            {
                return plugin;
            }

            return null;
        }

        public void InstallOneToolUpdate(IXrmToolBoxLibraryTool tool, bool onNextRestart, Form form)
        {
            DownloadPackage(new ToolOperationEventArgs(true, (XtbPlugin)tool, new Version(tool.Version), ((XtbPlugin)tool).DownloadUrl), pendingUpdates);

            XmlSerializerHelper.SerializeToFile(pendingUpdates, Path.Combine(Paths.XrmToolBoxPath, "Update.xml"));

            if (!onNextRestart)
            {
                if (DialogResult.Yes == MessageBox.Show(form,
                        @"This application needs to restart to install updated tools (or new tools that share some files with already installed tools). Click Yes to restart this application now",
                        @"Information", MessageBoxButtons.YesNo, MessageBoxIcon.Information))
                {
                    RestartScheduler.ScheduleRestart(form);
                }
            }
        }

        public async Task<IConnectionControlUpdateSettings> IsConnectionControlsUpdateAvailable(string currentStoredVersion)
        {
            var ca = typeof(McTools.Xrm.Connection.ConnectionDetail).Assembly;
            connectionControlsPackage = await GetPackageVersion("MscrmTools.Xrm.Connection");

            // initial run, curr stored version may be null
            var currStoredVer = currentStoredVersion != null ? new Version(currentStoredVersion.Split('-')[0]) : null;

            bool isNewVersion = ca.GetName().Version < connectionControlsPackage.Version
                   || ca.GetName().Version == connectionControlsPackage.Version &&
                   connectionControlsPackage.Version == currStoredVer &&
                   connectionControlsPackage.ToString() != currentStoredVersion
                   || connectionControlsPackage.ToString().IndexOf("-") > 0 && !AllowConnectionControlPreRelease
                   ;

            return new ConnectionControlsUpdateSettings
            {
                NewVersion = isNewVersion,
                Version = connectionControlsPackage.ToString(),
                ReleaseNotes = connectionControlsPackage.ReleaseNotes
            };
        }

        public T LoadPendingFile<T>(string fileName)
        {
            if (File.Exists(Path.Combine(Paths.XrmToolBoxPath, fileName)))
            {
                var doc = new XmlDocument();
                doc.Load(Path.Combine(Paths.XrmToolBoxPath, fileName));

                return (T)XmlSerializerHelper.Deserialize(doc.OuterXml, typeof(T));
            }

            var constructorInfo = typeof(T).GetConstructor(Type.EmptyTypes);
            if (constructorInfo != null)
            {
                return (T)constructorInfo.Invoke(null);
            }

            return default(T);
        }

        public async Task LoadTools(bool fromStorePortal = true)
        {
            XrmToolBoxPlugins = new XtbPlugins();

            foreach (var repository in Repositories.Keys)
            {
                string url = Repositories[repository];
                bool isCustomRepo = !url.StartsWith("https://www.xrmtoolbox.com/") && !url.StartsWith("https://xrmtoolboxdev.microsoftcrmportals.com/");

                if (url == "https://www.xrmtoolbox.com/_odata/plugins")
                {
                    url = "https://www.xrmtoolbox.com/_api/mctools_plugins";
                }

                if (!url.EndsWith("?$expand=mctools_ContactId($select=mctools_ismvp)"))
                {
                    url += "?$expand=mctools_ContactId($select=mctools_ismvp)";
                }

                if (url.IndexOf("statuscode") < 0)
                {
                    url += $"{(url.IndexOf("?") > 0 ? "&" : "?")}$filter=statuscode eq 180000000";
                }

                Uri pathUri = new Uri(url);

                if (pathUri.Scheme == "http" || pathUri.Scheme == "https")
                {
                    await Task.Run(() =>
                    {
                        do
                        {
                            try
                            {
                                var tmpPlugins = GetContent<XtbPlugins>(url, true);
                                foreach (var plugin in tmpPlugins.Plugins)
                                {
                                    plugin.SourceRepositoryName = repository;
                                }
                                XrmToolBoxPlugins.Plugins.AddRange(tmpPlugins.Plugins);
                                url = tmpPlugins.NextLink;
                            }
                            catch (Exception error)
                            {
                                MessageBox.Show($"An error occured when loading tools:\n\n{error.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                                throw;
                            }
                        }
                        while (url != null);
                    });
                }
                else if (pathUri.Scheme == "file")
                {
                    var serializer = new DataContractJsonSerializer(typeof(XtbPlugins),
                                new DataContractJsonSerializerSettings
                                {
                                    UseSimpleDictionaryFormat = true,
                                    DateTimeFormat = new DateTimeFormat("yyyy-MM-dd'T'HH:mm:ss", new DateTimeFormatInfo { FullDateTimePattern = "yyyy-MM-dd'T'HH:mm:ss" })
                                });

                    using (StreamReader reader = new StreamReader(url))
                    {
                        var tmpPlugins = (XtbPlugins)serializer.ReadObject(reader.BaseStream);
                        foreach (var plugin in tmpPlugins.Plugins)
                        {
                            plugin.SourceRepositoryName = repository;
                        }
                        XrmToolBoxPlugins.Plugins.AddRange(tmpPlugins.Plugins);
                    }
                }
                else
                {
                    throw new Exception($"Unsupported file path scheme {pathUri.Scheme} for repository");
                }

                if (isCustomRepo)
                {
                    foreach (var plugin in XrmToolBoxPlugins.Plugins)
                    {
                        plugin.IsFromCustomRepo = true;
                    }
                }
            }

            var regex = new Regex("(^[^a-zA-Z]*)");
            foreach (var plugin in XrmToolBoxPlugins.Plugins)
            {
                plugin.CleanedName = regex.Replace(plugin.Name, "");
            }

            plugins = new DirectoryInfo(Paths.PluginsPath).GetFiles();

            Categories = XrmToolBoxPlugins.Plugins
               .Where(p => p.CategoriesList != null)
               .SelectMany(p => p.CategoriesList?.Split(','))
               .Distinct()
               .OrderByDescending(s => s)
               .ToList();

            OnToolsMetadataRefreshRequested?.Invoke(this, new EventArgs());

            Parallel.ForEach(XrmToolBoxPlugins.Plugins,
               plugin =>
               {
                   AnalyzePackage(plugin);
               });
        }

        public bool PerformInstallation(PluginUpdates updates, Form form)
        {
            for (int i = updates.Plugins.Count - 1; i >= 0; i--)
            {
                try
                {
                    var pu = updates.Plugins[i];

                    if (pu.RequireRestart) continue;

                    // Can install plugin directly
                    var destinationDirectory = Path.GetDirectoryName(pu.Destination);
                    if (destinationDirectory == null)
                    {
                        continue;
                    }

                    if (!Directory.Exists(destinationDirectory))
                    {
                        Directory.CreateDirectory(destinationDirectory);
                    }
                    File.Copy(pu.Source, pu.Destination, true);

                    updates.Plugins.RemoveAt(i);
                }
                catch (Exception error)
                {
                    throw new Exception("An error occured while copying files: " + error.Message);
                }
            }

            if (updates.Plugins.Any(p => p.RequireRestart))
            {
                XmlSerializerHelper.SerializeToFile(updates, Path.Combine(Paths.XrmToolBoxPath, "Update.xml"));

                if (form is ToolLibraryForm storeForm)
                {
                    form.Invoke(new Action(() =>
                    {
                        if (DialogResult.Yes == MessageBox.Show(form,
                                @"This application needs to restart to install updated tools (or new tools that share some files with already installed tools). Click Yes to restart this application now",
                                @"Information", MessageBoxButtons.YesNo, MessageBoxIcon.Information))
                        {
                            storeForm.AskForPluginsClosing();

                            RestartScheduler.ScheduleRestart(form);
                        }
                    }));
                }

                return false;
            }

            return true;
        }

        public void PerformUninstallation(PluginDeletions deletions, Form form = null)
        {
            string filePath = Path.Combine(Paths.XrmToolBoxPath, "Deletion.xml");

            XmlSerializerHelper.SerializeToFile(deletions, filePath);

            if (DialogResult.Yes == MessageBox.Show(
                "This application needs to restart to remove tools. Click Yes to restart this application now",
                "Information", MessageBoxButtons.YesNo, MessageBoxIcon.Information))
            {
                RestartScheduler.ScheduleRestart(form ?? Application.OpenForms.Cast<Form>().FirstOrDefault());
            }
        }

        public async Task<IConnectionControlUpdateSettings> PrepareConnectionControlsUpdate(Form form, bool restart)
        {
            var updates = new PluginUpdates { PreviousProcessId = Process.GetCurrentProcess().Id };
            await AddPackageToInstall(connectionControlsPackage, updates);
            await AddPackageToInstall(await GetPackageVersion("Microsoft.CrmSdk.XrmTooling.CoreAssembly"), updates);
            await AddPackageToInstall(await GetPackageVersion("Microsoft.CrmSdk.XrmTooling.WpfControls"), updates);

            XmlSerializerHelper.SerializeToFile(updates, Path.Combine(Paths.XrmToolBoxPath, "Update.xml"));

            bool returnedValue = false;
            form.Invoke(new Action(() =>
            {
                if (!restart && DialogResult.Yes == MessageBox.Show(form,
                        @"This application needs to restart to install new connection controls. Click Yes to restart this application now",
                        @"Information", MessageBoxButtons.YesNo, MessageBoxIcon.Information))
                {
                    returnedValue = true;
                }
            }));

            return new ConnectionControlsUpdateSettings
            {
                RestartNow = returnedValue,
                Version = connectionControlsPackage.ToString()
            };
        }

        public void PrepareUninstallPlugins(List<XtbPlugin> pluginsTodelete, PluginDeletions pds)
        {
            // Get list of files to delete
            foreach (var plugin in pluginsTodelete)
            {
                var pluginFiles = plugin.Files.Select(PluginDeletionHelper.NormalizePluginRelativePath).ToList();
                var conflicts = XrmToolBoxPlugins.Plugins.Where(p =>
                    p.Id != plugin.Id
                    && p.NugetId.ToLower() != plugin.NugetId.ToLower()
                    && (p.Action == PackageInstallAction.None || p.Action == PackageInstallAction.Update)
                    && pluginFiles.Any(ff => p.Files.Select(PluginDeletionHelper.NormalizePluginRelativePath)
                        .Contains(ff, StringComparer.OrdinalIgnoreCase))).ToList();

                if (conflicts.Any())
                {
                    var conflictedFiles = conflicts.SelectMany(c => c.Files);

                    pds.Plugins.Add(new PluginDeletion
                    {
                        Name = plugin.Name,
                        Conflict = true,
                        Files = PluginDeletionHelper.BuildDeletionFiles(plugin.Files, conflictedFiles)
                    });
                }
                else
                {
                    pds.Plugins.Add(new PluginDeletion
                    {
                        Name = plugin.Name,
                        Files = PluginDeletionHelper.BuildDeletionFiles(plugin.Files, null)
                    });
                }
            }
        }

        public void ScanInstalledTools()
        {
            OnToolsMetadataRefreshRequested?.Invoke(this, new EventArgs());
        }

        public void SendPluginsUpdatedEvent()
        {
            PluginsUpdated?.Invoke(this, new EventArgs());
        }

        public void UninstallByFileName(string fileName)
        {
            var plugin = GetPluginByFileName(fileName.ToLower());

            if (plugin != null)
            {
                PrepareUninstallPlugins(new List<XtbPlugin> { plugin }, pendingDeletions);
                PerformUninstallation(pendingDeletions);
            }
            else if (!HasConnectivityToXrmToolBoxPortal)
            {
                MessageBox.Show("Unable to connect to XrmToolBox portal to determine files to delete. Please delete this tool manually", "Warning", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void AddFilesToUpdate(string cacheRootPath, string relativePath, PluginUpdates pus, XtbPlugin tool)
        {
            var folderPath = Path.Combine(cacheRootPath, relativePath);
            foreach (var file in Directory.GetFiles(folderPath))
            {
                var fileName = new FileInfo(file).Name;
                var fullPath = Path.Combine(folderPath, fileName);
                var destinationFile = Path.Combine(Paths.PluginsPath, relativePath, fileName);

                // XrmToolBox restart is required when a plugin has to be
                // updated or when a new plugin shares files with other
                // plugin(s) already installed
                if (tool.RequiresXtbRestart || tool.Action == PackageInstallAction.Install)
                {
                    pus.Plugins.Add(new PluginUpdate
                    {
                        Name = tool.Name,
                        Source = fullPath,
                        Destination = destinationFile,
                        RequireRestart = tool.RequiresXtbRestart
                    });
                }
            }

            foreach (var directory in Directory.GetDirectories(folderPath))
            {
                AddFilesToUpdate(cacheRootPath, directory.Substring(cacheRootPath.Length + 1), pus, tool);
            }
        }

        private async Task AddPackageToInstall(PackageVersion pv, PluginUpdates updates)
        {
            var packageFolder = Path.Combine(Paths.XrmToolBoxPath, "NugetPlugins", $"{pv.PackageName}.{pv}");
            var currentLocation = Assembly.GetExecutingAssembly().Location;
            var folder = Path.GetDirectoryName(currentLocation);

            if (!Directory.Exists(packageFolder))
            {
                Directory.CreateDirectory(packageFolder);
            }

            using (var ms = new MemoryStream(pv.Content))
            using (var package = Package.Open(ms))
            {
                foreach (var part in package.GetParts())
                {
                    if (!part.Uri.ToString().EndsWith(".dll")) continue;

                    var fileName = Path.GetFileName(part.Uri.ToString());

                    using (var fileStream = File.OpenWrite(Path.Combine(packageFolder, fileName)))
                    using (var stream = part.GetStream())
                    {
                        await stream.CopyToAsync(fileStream);
                    }

                    updates.Plugins.Add(new PluginUpdate
                    {
                        Source = Path.Combine(packageFolder, fileName),
                        Destination = Path.Combine(folder, fileName),
                        RequireRestart = true
                    });
                }
            }
        }

        private T GetContent<T>(string url, bool fromStoreFromPortalForm) where T : new()
        {
            try
            {
                var request = WebRequest.CreateHttp(url);
                var response = request.GetResponse();
                using (Stream dataStream = response.GetResponseStream())
                {
                    if (dataStream != null)
                    {
                        var serializer = new DataContractJsonSerializer(typeof(T),
                            new DataContractJsonSerializerSettings
                            {
                                UseSimpleDictionaryFormat = true,
                                DateTimeFormat = new DateTimeFormat("yyyy-MM-dd'T'HH:mm:ssZ", new DateTimeFormatInfo { FullDateTimePattern = "yyyy-MM-dd'T'HH:mm:ss" })
                            });

                        return (T)serializer.ReadObject(dataStream);
                    }
                }
            }
            catch (WebException error)
            {
                if (fromStoreFromPortalForm &&
                    (error.Status == WebExceptionStatus.ConnectFailure
                    || error.Status == WebExceptionStatus.NameResolutionFailure
                    || error.Status == WebExceptionStatus.ProxyNameResolutionFailure))
                {
                    throw new Exception($"Unable to connect to {url}. Please check your network settings", error);
                }
            }
            return new T();
        }

        private async Task<PackageVersion> GetSpecificPackageVersion(string packageName, JToken jo)
        {
            var catalogEntry = GetCatalogEntry(jo);
            var fullVersion = catalogEntry["version"]?.ToString();
            if (string.IsNullOrWhiteSpace(fullVersion))
            {
                throw new InvalidOperationException($"The NuGet source did not provide a version for package '{packageName}'.");
            }

            var serviceIndex = await GetNugetServiceIndexAsync().ConfigureAwait(false);
            var packageContentUrl = jo["packageContent"]?.ToString();
            if (!string.IsNullOrEmpty(serviceIndex.PackageBaseAddress))
            {
                var packageId = packageName.ToLowerInvariant();
                var packageVersion = fullVersion.ToLowerInvariant();
                packageContentUrl = new Uri(new Uri(serviceIndex.PackageBaseAddress.TrimEnd('/') + "/"),
                    $"{packageId}/{packageVersion}/{packageId}.{packageVersion}.nupkg").AbsoluteUri;
            }

            if (string.IsNullOrWhiteSpace(packageContentUrl))
            {
                throw new InvalidOperationException($"The NuGet source did not provide package content for '{packageName} {fullVersion}'.");
            }

            var packageResponse = await HttpClient.GetAsync(packageContentUrl).ConfigureAwait(false);
            packageResponse.EnsureSuccessStatusCode();
            var content = await packageResponse.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
            var releaseNotes = catalogEntry["releaseNotes"]?.ToString() ?? string.Empty;

            return new PackageVersion(packageName, fullVersion, releaseNotes, content);
        }

        private CompatibleState IsPluginDependencyCompatible(Version xtbDependencyVersion)
        {
            if (xtbDependencyVersion >= MinCompatibleVersion
                && xtbDependencyVersion <= Assembly.GetEntryAssembly().GetName().Version)
            {
                return CompatibleState.Compatible;
            }

            if (xtbDependencyVersion < MinCompatibleVersion)
            {
                return CompatibleState.DoesntFitMinimumVersion;
            }

            if (xtbDependencyVersion > Assembly.GetEntryAssembly().GetName().Version)
            {
                return CompatibleState.RequireNewVersionOfXtb;
            }

            return CompatibleState.Other;
        }

        #endregion Methods
    }
}