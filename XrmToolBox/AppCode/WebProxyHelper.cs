using System;
using System.Net;
using XrmToolBox.Extensibility;

namespace XrmToolBox.AppCode
{
    internal class WebProxyHelper
    {
#if !XTB_PROXY_TESTS
        public static void ApplyProxy()
        {
            var o = Options.Instance;
            ApplyProxy(o.UseCustomProxy, o.ProxyAddress, o.ByPassProxyOnLocal, o.UseDefaultCredentials,
                o.UseInternetExplorerProxy, o.UserName, o.Password);
        }
#endif

        public static void ApplyProxy(bool useCustomProxy, string proxyAddress, bool bypassOnLocal,
            bool useDefaultCredentials, bool useInternetExplorerProxy, string userName, string password)
        {
            try
            {
                WebRequest.DefaultWebProxy = null;

                if (useCustomProxy)
                {
                    var address = ProxyHttpClientFactory.NormalizeProxyUri(proxyAddress);
                    if (address == null)
                    {
                        return;
                    }

                    var proxy = new WebProxy
                    {
                        Address = address,
                        BypassProxyOnLocal = bypassOnLocal,
                        UseDefaultCredentials = useDefaultCredentials,
                    };

                    if (useDefaultCredentials)
                    {
                        proxy.Credentials = CredentialCache.DefaultNetworkCredentials;
                    }
                    else
                    {
                        var credential = ProxyHttpClientFactory.ParseProxyCredentials(userName, password);
                        if (credential != null)
                        {
                            proxy.Credentials = credential;
                        }
                    }

                    WebRequest.DefaultWebProxy = proxy;
                }
                else if (useInternetExplorerProxy)
                {
                    var proxy = WebRequest.GetSystemWebProxy();
                    //Use default credentials if no proxy credentials
                    if (proxy.Credentials == null)
                        proxy.Credentials = CredentialCache.DefaultNetworkCredentials;
                    WebRequest.DefaultWebProxy = proxy;
                }
            }
            catch
            {
                // Ignore any error
            }
        }
    }
}