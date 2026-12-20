using System;
using System.Diagnostics;

namespace XrmToolBox.Extensibility
{
    /// <summary>
    /// Validates external URLs and opens only http/https addresses in the browser.
    /// </summary>
    public static class SafeUrlLauncher
    {
        public static bool TryValidateHttpUrl(string candidate, out Uri safeUri)
        {
            safeUri = null;

            if (string.IsNullOrWhiteSpace(candidate))
            {
                return false;
            }

            var trimmed = candidate.Trim();
            if (trimmed.IndexOf('\r') >= 0 || trimmed.IndexOf('\n') >= 0)
            {
                return false;
            }

            if (trimmed.StartsWith(@"\\"))
            {
                return false;
            }

            if (trimmed.Length > 1 && trimmed[1] == ':')
            {
                return false;
            }

            if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var parsed))
            {
                return false;
            }

            if (parsed.Scheme != Uri.UriSchemeHttp && parsed.Scheme != Uri.UriSchemeHttps)
            {
                return false;
            }

            if (string.IsNullOrWhiteSpace(parsed.Host))
            {
                return false;
            }

            safeUri = parsed;
            return true;
        }

        public static bool TryOpenInBrowser(string candidate, Action<ProcessStartInfo> processStarter = null)
        {
            if (!TryValidateHttpUrl(candidate, out var safeUri))
            {
                return false;
            }

            var psi = new ProcessStartInfo(safeUri.AbsoluteUri)
            {
                UseShellExecute = true
            };

            (processStarter ?? (psi2 => Process.Start(psi2)))(psi);

            return true;
        }
    }
}
