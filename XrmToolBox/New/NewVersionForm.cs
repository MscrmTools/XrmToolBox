using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using WeifenLuo.WinFormsUI.Docking;

namespace XrmToolBox.New
{
    public partial class NewVersionForm : DockContent
    {
        private readonly Uri downloadUrl;
        private readonly string version;

        public NewVersionForm(string version, Uri downloadUrl)
        {
            InitializeComponent();

            this.version = version;
            this.downloadUrl = downloadUrl;
        }

        private void btnClose_Click(object sender, System.EventArgs e)
        {
            Close();
        }

        private void btnUpdate_Click(object sender, System.EventArgs e)
        {
            var currentAssemblyFolder = new FileInfo(Assembly.GetExecutingAssembly().FullName).DirectoryName;
            var updaterFile = Path.Combine(currentAssemblyFolder, "XrmToolBox.AutoUpdater.exe");
            if (!XrmToolBox.Extensibility.SafeUrlLauncher.TryValidateHttpUrl(downloadUrl?.ToString(), out var safeDownloadUri))
            {
                MessageBox.Show(this, "The download URL is not a valid http or https address.");
                return;
            }

            var urlIsZip = safeDownloadUri.AbsoluteUri.ToLowerInvariant().EndsWith(".zip");

            if (File.Exists(updaterFile) && urlIsZip)
            {
                var destinationFolder =
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                        "XrmToolBox");
                if (!Directory.Exists(destinationFolder))
                {
                    Directory.CreateDirectory(destinationFolder);
                }

                var destinationFile = Path.Combine(destinationFolder, "XrmToolBox.AutoUpdater.exe");

                if (!updaterFile.Equals(destinationFile, StringComparison.OrdinalIgnoreCase))
                {
                    File.Copy(updaterFile, destinationFile, true);
                }

                var args = Environment.GetCommandLineArgs().ToList();

                Process.Start(destinationFile, $"{safeDownloadUri.AbsoluteUri} {string.Join(" ", args)}");

                DialogResult = DialogResult.OK;
                Close();
            }
            else
            {
                if (urlIsZip)
                {
                    MessageBox.Show(this,
                        "Auto updater has not been found! The new version will be downloaded only. Please install it manually");
                }
                XrmToolBox.Extensibility.SafeUrlLauncher.TryOpenInBrowser(safeDownloadUri.AbsoluteUri);
            }
        }

        private void NewVersionForm_Load(object sender, System.EventArgs e)
        {
            webView21.Source = new Uri($"https://www.xrmtoolbox.com/new-version/?version={version}", UriKind.Absolute);
        }
    }
}