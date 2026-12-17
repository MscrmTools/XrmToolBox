using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

namespace XrmToolBox
{
    public static class PluginLoadErrorFormatter
    {
        public static Dictionary<string, string> CollectErrors(
            ReflectionTypeLoadException ex,
            IEnumerable<string> candidateAssemblyFiles = null,
            Func<string, string> probeAssemblyFailure = null)
        {
            if (ex == null)
            {
                throw new ArgumentNullException("ex");
            }

            var errors = new Dictionary<string, string>(StringComparer.Ordinal);
            var loaderExceptions = ex.LoaderExceptions ?? new Exception[0];
            var names = new List<string>();

            foreach (var type in ex.Types ?? new Type[0])
            {
                if (type?.Assembly?.FullName != null)
                {
                    names.Add(type.Assembly.FullName);
                }
            }

            if (names.Count == 0)
            {
                foreach (var loaderException in loaderExceptions)
                {
                    var name = GetLoaderExceptionAssemblyName(loaderException);
                    if (!string.IsNullOrWhiteSpace(name))
                    {
                        names.Add(name);
                    }
                }

                foreach (var candidate in candidateAssemblyFiles ?? new string[0])
                {
                    if (string.IsNullOrWhiteSpace(candidate))
                    {
                        continue;
                    }

                    var failure = ProbeAssemblyFailure(candidate, probeAssemblyFailure);
                    if (failure != null)
                    {
                        names.Add(Path.GetFileName(candidate));
                    }
                }
            }

            if (names.Count == 0)
            {
                names.Add("unknown");
            }

            foreach (var loaderException in loaderExceptions)
            {
                var message = loaderException?.Message ?? ex.Message;
                foreach (var name in names)
                {
                    AddError(errors, name, message);
                }
            }

            if (loaderExceptions.Length == 0)
            {
                foreach (var name in names)
                {
                    AddError(errors, name, ex.Message);
                }
            }

            return errors;
        }

        private static string ProbeAssemblyFailure(string candidate, Func<string, string> probeAssemblyFailure)
        {
            try
            {
                if (probeAssemblyFailure != null)
                {
                    return probeAssemblyFailure(candidate);
                }

                try
                {
                    Assembly.LoadFrom(candidate).GetTypes();
                    return null;
                }
                catch (ReflectionTypeLoadException ex)
                {
                    return ex.Message;
                }
                catch
                {
                    return null;
                }
            }
            catch
            {
                return null;
            }
        }

        private static string GetLoaderExceptionAssemblyName(Exception exception)
        {
            if (exception == null)
            {
                return null;
            }

            var fileNotFound = exception as FileNotFoundException;
            if (!string.IsNullOrWhiteSpace(fileNotFound?.FileName))
            {
                return fileNotFound.FileName;
            }

            var fileLoad = exception as FileLoadException;
            if (!string.IsNullOrWhiteSpace(fileLoad?.FileName))
            {
                return fileLoad.FileName;
            }

            var badImage = exception as BadImageFormatException;
            if (!string.IsNullOrWhiteSpace(badImage?.FileName))
            {
                return badImage.FileName;
            }

            return string.IsNullOrWhiteSpace(exception.Source) ? null : exception.Source;
        }

        private static void AddError(Dictionary<string, string> errors, string name, string message)
        {
            foreach (var error in errors)
            {
                if (error.Key == name && error.Value == message)
                {
                    return;
                }

                if (error.Key.Length > name.Length + 3 &&
                    error.Key.Substring(0, name.Length) == name &&
                    error.Key[name.Length] == ' ' &&
                    error.Key[name.Length + 1] == '(' &&
                    error.Value == message)
                {
                    return;
                }
            }

            var key = name;
            var index = 0;
            while (errors.ContainsKey(key))
            {
                key = name + " (" + ++index + ")";
            }

            errors.Add(key, message);
        }
    }
}
