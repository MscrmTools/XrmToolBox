using System;
using System.Net;
using System.Net.Http;

namespace XrmToolBox.Extensibility
{
    public static class ProxyHttpClientFactory
    {
        public static Uri NormalizeProxyUri(string rawProxyAddress)
        {
            if (string.IsNullOrWhiteSpace(rawProxyAddress))
            {
                return null;
            }

            var address = rawProxyAddress.Trim();
            if (!address.Contains("://"))
            {
                address = "http://" + address;
            }

            return Uri.TryCreate(address, UriKind.Absolute, out var uri) ? uri : null;
        }

        public static NetworkCredential ParseProxyCredentials(string rawUserName, string password)
        {
            if (string.IsNullOrWhiteSpace(rawUserName))
            {
                return null;
            }

            var trimmed = rawUserName.Trim();
            var credential = new NetworkCredential();
            var separator = trimmed.IndexOf('\\');
            if (separator >= 0)
            {
                credential.Domain = trimmed.Substring(0, separator);
                credential.UserName = trimmed.Substring(separator + 1);
            }
            else
            {
                credential.UserName = trimmed;
            }

            credential.Password = password ?? string.Empty;
            return credential;
        }

        public static HttpClientHandler CreateHandler(IWebProxy proxy = null)
        {
            var effectiveProxy = proxy ?? WebRequest.DefaultWebProxy;
            var handler = new HttpClientHandler();

            if (effectiveProxy == null)
            {
                handler.UseProxy = false;
                return handler;
            }

            handler.UseProxy = true;
            handler.Proxy = effectiveProxy;
            handler.PreAuthenticate = true;

            var creds = effectiveProxy.Credentials;
            if (creds != null && (ReferenceEquals(creds, CredentialCache.DefaultCredentials)
                || ReferenceEquals(creds, CredentialCache.DefaultNetworkCredentials)))
            {
                handler.UseDefaultCredentials = true;
            }

            return handler;
        }

        public static HttpClient CreateClient(IWebProxy proxy = null)
        {
            return new HttpClient(CreateHandler(proxy), true);
        }
    }
}
