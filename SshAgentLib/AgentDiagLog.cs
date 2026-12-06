// SPDX-License-Identifier: MIT
// Diagnostic file log for troubleshooting agent endpoints (Windows OpenSSH pipe etc).

using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;

namespace dlech.SshAgentLib
{
    /// <summary>
    /// Very small thread-safe file logger.
    /// Default file: %APPDATA%\KeePass\KeeAgent-diag.log (rotated at 10 MiB, one .old copy).
    /// Override path with env var KEEAGENT_DIAG_LOG; set it to "off" to disable.
    /// </summary>
    public static class AgentDiagLog
    {
        private const long maxSize = 10 * 1024 * 1024;
        private static readonly object sync = new object();
        private static readonly string path;
        private static int writeFailures;

        static AgentDiagLog()
        {
            try
            {
                var env = Environment.GetEnvironmentVariable("KEEAGENT_DIAG_LOG");
                if (string.Equals(env, "off", StringComparison.OrdinalIgnoreCase))
                {
                    path = null;
                    return;
                }
                path = !string.IsNullOrWhiteSpace(env)
                    ? env
                    : Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                        "KeePass",
                        "KeeAgent-diag.log"
                    );
                Directory.CreateDirectory(Path.GetDirectoryName(path));
            }
            catch
            {
                path = null;
            }
        }

        public static string FilePath => path;

        public static void Write(string message)
        {
            var line = string.Format(
                "{0:yyyy-MM-dd HH:mm:ss.fff} [T{1,3}] {2}",
                DateTime.Now,
                Thread.CurrentThread.ManagedThreadId,
                message
            );
            Debug.WriteLine(line);

            if (path == null || writeFailures > 20)
            {
                return;
            }

            lock (sync)
            {
                try
                {
                    var fi = new FileInfo(path);
                    if (fi.Exists && fi.Length > maxSize)
                    {
                        var old = path + ".old";
                        if (File.Exists(old))
                        {
                            File.Delete(old);
                        }
                        File.Move(path, old);
                    }
                    File.AppendAllText(path, line + Environment.NewLine, Encoding.UTF8);
                }
                catch
                {
                    writeFailures++;
                }
            }
        }

        public static void Write(string message, Exception ex)
        {
            Write(message + " :: " + Describe(ex));
        }

        public static string Describe(Exception ex)
        {
            if (ex == null)
            {
                return "<null>";
            }
            var sb = new StringBuilder();
            var e = ex;
            var depth = 0;
            while (e != null && depth < 5)
            {
                if (depth > 0)
                {
                    sb.Append(" ---> ");
                }
                sb.AppendFormat(
                    "{0} (HResult=0x{1:X8}, Win32={2}): {3}",
                    e.GetType().FullName,
                    e.HResult,
                    e.HResult & 0xFFFF,
                    e.Message
                );
                e = e.InnerException;
                depth++;
            }
            sb.Append(Environment.NewLine).Append(ex.StackTrace);
            return sb.ToString();
        }
    }
}
