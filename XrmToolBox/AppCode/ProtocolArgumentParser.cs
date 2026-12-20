using System;
using System.Collections.Generic;

namespace XrmToolBox.AppCode
{
    public sealed class ProtocolLaunchOptions
    {
        public bool IsProtocolInvocation { get; set; }
        public string PluginName { get; set; }
        public string ConnectionName { get; set; }
        public string Data { get; set; }
    }

    /// <summary>
    /// Parses command line and xrmtoolbox: protocol arguments without truncating at embedded colons.
    /// </summary>
    public static class ProtocolArgumentParser
    {
        private const string ProtocolPrefix = "xrmtoolbox:";

        public static bool TryParseArguments(string[] args, out ProtocolLaunchOptions options)
        {
            options = new ProtocolLaunchOptions();
            if (args == null || args.Length == 0)
            {
                return false;
            }

            foreach (var raw in args)
            {
                if (string.IsNullOrWhiteSpace(raw))
                {
                    continue;
                }

                var arg = raw.Trim();
                if (arg.Length >= 2 && arg[0] == '"' && arg[arg.Length - 1] == '"')
                {
                    arg = arg.Substring(1, arg.Length - 2).Trim();
                }

                var tokens = new List<string>();
                if (arg.StartsWith(ProtocolPrefix, StringComparison.OrdinalIgnoreCase))
                {
                    options.IsProtocolInvocation = true;
                    var payload = arg.Substring(arg.IndexOf(':') + 1);
                    if (payload.StartsWith("//", StringComparison.Ordinal))
                    {
                        payload = payload.Substring(2);
                    }
                    payload = Uri.UnescapeDataString(payload);
                    tokens.AddRange(Tokenize(payload));
                }
                else
                {
                    tokens.Add(arg);
                }

                foreach (var token in tokens)
                {
                    ApplySwitch(token, options);
                }
            }

            return options.IsProtocolInvocation
                || !string.IsNullOrEmpty(options.PluginName)
                || !string.IsNullOrEmpty(options.ConnectionName)
                || !string.IsNullOrEmpty(options.Data);
        }

        private static List<string> Tokenize(string text)
        {
            var result = new List<string>();
            var sb = new System.Text.StringBuilder();
            bool inQuote = false;
            foreach (var c in text)
            {
                if (c == '"')
                {
                    inQuote = !inQuote;
                    sb.Append(c);
                }
                else if (char.IsWhiteSpace(c) && !inQuote)
                {
                    if (sb.Length > 0)
                    {
                        result.Add(sb.ToString());
                        sb.Length = 0;
                    }
                }
                else
                {
                    sb.Append(c);
                }
            }
            if (sb.Length > 0)
            {
                result.Add(sb.ToString());
            }
            return result;
        }

        private static void ApplySwitch(string token, ProtocolLaunchOptions options)
        {
            if (token.EndsWith("\"/", StringComparison.Ordinal))
            {
                token = token.Substring(0, token.Length - 1);
            }

            int colon = token.IndexOf(':');
            if (colon < 0)
            {
                return;
            }

            var name = token.Substring(0, colon);
            var value = token.Substring(colon + 1);
            if (value.Length >= 2 && value[0] == '"' && value[value.Length - 1] == '"')
            {
                value = value.Substring(1, value.Length - 2);
            }

            if (name.Equals("/plugin", StringComparison.OrdinalIgnoreCase))
            {
                options.PluginName = value;
            }
            else if (name.Equals("/connection", StringComparison.OrdinalIgnoreCase))
            {
                options.ConnectionName = value;
            }
            else if (name.Equals("/data", StringComparison.OrdinalIgnoreCase))
            {
                options.Data = value;
            }
        }
    }
}
