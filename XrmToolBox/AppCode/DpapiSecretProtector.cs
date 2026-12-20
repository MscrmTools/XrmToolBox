using System;
using System.Security.Cryptography;
using System.Text;

namespace XrmToolBox.AppCode
{
    internal static class DpapiSecretProtector
    {
        public const string Prefix = "dpapi:";
        private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("XrmToolBox.ProxyPassword.v1");

        public static string Protect(string plaintext)
        {
            if (string.IsNullOrEmpty(plaintext))
            {
                return plaintext;
            }

            if (plaintext.StartsWith(Prefix, StringComparison.Ordinal))
            {
                return plaintext;
            }

            byte[] plainBytes = Encoding.UTF8.GetBytes(plaintext);
            byte[] cipherBytes = ProtectedData.Protect(plainBytes, Entropy, DataProtectionScope.CurrentUser);
            return Prefix + Convert.ToBase64String(cipherBytes);
        }

        public static string UnprotectOrPlaintext(string storedValue, out bool wasLegacyPlaintext)
        {
            if (string.IsNullOrEmpty(storedValue))
            {
                wasLegacyPlaintext = false;
                return storedValue;
            }

            if (!storedValue.StartsWith(Prefix, StringComparison.Ordinal))
            {
                wasLegacyPlaintext = true;
                return storedValue;
            }

            wasLegacyPlaintext = false;
            try
            {
                byte[] cipherBytes = Convert.FromBase64String(storedValue.Substring(Prefix.Length));
                byte[] plainBytes = ProtectedData.Unprotect(cipherBytes, Entropy, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(plainBytes);
            }
            catch (FormatException)
            {
                return string.Empty;
            }
            catch (CryptographicException)
            {
                return string.Empty;
            }
        }
    }
}
