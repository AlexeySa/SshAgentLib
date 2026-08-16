// SPDX-License-Identifier: MIT
// Copyright (c) 2012-2015,2022 David Lechner <david@lechnology.com>

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.IO.Pipes;
using System.Linq;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;
using SshAgentLib.Connection;

namespace dlech.SshAgentLib
{
    // Code based on http://stackoverflow.com/questions/128561/registering-a-custom-win32-window-class-from-c-sharp
    // and Putty source code http://www.chiark.greenend.org.uk/~sgtatham/putty/download.html

    /// <summary>
    /// Creates a window using Windows API calls so that we can register the class
    /// of the window. This is how putty "talks" to pageant. This window will not
    /// actually be shown, just used to receive messages from clients.
    /// </summary>
    public sealed class PageantAgent : Agent
    {
        #region /* constants */

        /* From WINAPI */

        private const int ERROR_CLASS_ALREADY_EXISTS = 1410;
        private const int WM_COPYDATA = 0x004A;
        private const int WSAECONNABORTED = 10053;
        private const int WSAECONNRESET = 10054;

        /* From PuTTY source code */

        private const string className = "Pageant";
        private const uint AGENT_COPYDATA_ID = 0x804e50ba;

        private static readonly IntPtr TRUE = new IntPtr(1);
        private static readonly IntPtr FALSE = IntPtr.Zero;

        #endregion


        #region /* instance variables */

        private bool disposed;
        private readonly WndProc customWndProc;
        private ApplicationContext appContext;
        private readonly object lockObject = new object();
        private CygwinSocket cygwinSocket;
        private MsysSocket msysSocket;
        private WslSocket wslSocket;
        private WindowsOpenSshPipe opensshPipe;
        private readonly Dictionary<string, WindowsOpenSshPipe> restrictedOpenSshPipes =
            new Dictionary<string, WindowsOpenSshPipe>(StringComparer.OrdinalIgnoreCase);
        private volatile SecurityIdentifier[] pageantAllowedUserSids;
        private readonly Thread winThread;

        #endregion


        #region /* delegates */

        private delegate IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        #endregion


        #region /* structs */

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WNDCLASS
        {
            public uint style;
            public WndProc lpfnWndProc;
            public int cbClsExtra;
            public int cbWndExtra;
            public IntPtr hInstance;
            public IntPtr hIcon;
            public IntPtr hCursor;
            public IntPtr hbrBackground;

            [MarshalAs(UnmanagedType.LPWStr)]
            public string lpszMenuName;

            [MarshalAs(UnmanagedType.LPWStr)]
            public string lpszClassName;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct COPYDATASTRUCT
        {
            public UIntPtr dwData;
            public int cbData;
            public IntPtr lpData;
        }

        private enum ChangeWindowMessageFilterExAction : uint
        {
            Reset = 0,
            Allow = 1,
            DisAllow = 2
        };

        #endregion


        #region /* externs */

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr FindWindowW(
            [MarshalAs(UnmanagedType.LPWStr)] string lpClassName,
            [MarshalAs(UnmanagedType.LPWStr)] string lpWindowName
        );

        /// See http://msdn.microsoft.com/en-us/library/windows/desktop/ms633586%28v=vs.85%29.aspx
        [DllImport("user32.dll", SetLastError = true)]
        private static extern ushort RegisterClassW([In] ref WNDCLASS lpWndClass);

        /// See http://msdn.microsoft.com/en-us/library/windows/desktop/ms632680%28v=vs.85%29.aspx
        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr CreateWindowExW(
            uint dwExStyle,
            [MarshalAs(UnmanagedType.LPWStr)] string lpClassName,
            [MarshalAs(UnmanagedType.LPWStr)] string lpWindowName,
            uint dwStyle,
            int x,
            int y,
            int nWidth,
            int nHeight,
            IntPtr hWndParent,
            IntPtr hMenu,
            IntPtr hInstance,
            IntPtr lpParam
        );

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr DefWindowProcW(
            IntPtr hWnd,
            uint msg,
            IntPtr wParam,
            IntPtr lParam
        );

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyWindow(IntPtr hWnd);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool ChangeWindowMessageFilterEx(
            IntPtr hWnd,
            uint message,
            ChangeWindowMessageFilterExAction action,
            IntPtr changeInfo
        );

        #endregion


        #region /* constructors */

        /// <summary>
        /// Creates a new instance of PageantWindow that acts as a server for
        /// Putty-type clients.
        /// </summary>
        /// <exception cref="PageantRunningException">
        /// Thrown when another instance of Pageant is running.
        /// </exception>
        /// <remarks>This window is not meant to be used for UI.</remarks>
        public PageantAgent()
            : this(null)
        {
        }

        /// <summary>
        /// Creates a new instance of PageantWindow that acts as a server for
        /// Putty-type clients.
        /// </summary>
        /// <param name="additionalAllowedUserSids">
        /// Additional Windows users that are allowed to access Pageant. The
        /// current user is always allowed.
        /// </param>
        /// <exception cref="PageantRunningException">
        /// Thrown when another instance of Pageant is running.
        /// </exception>
        /// <remarks>This window is not meant to be used for UI.</remarks>
        public PageantAgent(
            IEnumerable<SecurityIdentifier> additionalAllowedUserSids
        )
        {
            pageantAllowedUserSids = GetPageantAllowedUserSids(
                additionalAllowedUserSids
            );
            DoOSCheck();

            if (CheckPageantRunning())
            {
                throw new PageantRunningException();
            }

            // create reference to delegate so that garbage collector does not eat it.
            customWndProc = new WndProc(CustomWndProc);

            // Create WNDCLASS
            var wind_class = new WNDCLASS
            {
                lpszClassName = className,
                lpfnWndProc = customWndProc
            };

            var class_atom = RegisterClassW(ref wind_class);
            var last_error = Marshal.GetLastWin32Error();

            if (class_atom == 0 && last_error != ERROR_CLASS_ALREADY_EXISTS)
            {
                throw new Exception("Could not register window class");
            }

            winThread = new Thread(RunWindowInNewAppcontext);
            winThread.SetApartmentState(ApartmentState.STA);
            winThread.Name = "PageantWindow";

            lock (lockObject)
            {
                winThread.Start();
                // wait for window to be created before continuing to prevent more than
                // one instance being run at a time.
                if (!Monitor.Wait(lockObject, 5000))
                {
                    if (winThread.ThreadState == System.Threading.ThreadState.Running)
                    {
                        throw new TimeoutException("PageantAgent start timed out.");
                    }
                    else
                    {
                        throw new Exception("PageantAgent failed to start.");
                    }
                }
            }
        }

        #endregion


        #region /* public methods */

        /// <summary>
        /// Updates the additional Windows users that are allowed to access
        /// Pageant. The current user is always allowed.
        /// </summary>
        public void SetPageantAllowedUserSids(
            IEnumerable<SecurityIdentifier> additionalAllowedUserSids
        )
        {
            if (disposed)
            {
                throw new ObjectDisposedException(null);
            }

            pageantAllowedUserSids = GetPageantAllowedUserSids(
                additionalAllowedUserSids
            );
        }

        /// <summary>
        /// Checks to see if any Pageant-like application is running
        /// </summary>
        /// <returns>true if Pageant is running</returns>
        public static bool CheckPageantRunning()
        {
            DoOSCheck();
            var hwnd = FindWindowW(className, className);
            return hwnd != IntPtr.Zero;
        }

        /// <summary>
        /// Starts a cygwin style socket that can be used by the ssh program
        /// that comes with cygwin.
        /// </summary>
        /// <param name="path">The path to the socket file that will be created.</param>
        public void StartCygwinSocket(string path)
        {
            StartCygwinSocket(path, false);
        }

        /// <summary>
        /// Starts a cygwin style socket that can be used by the ssh program
        /// that comes with cygwin.
        /// </summary>
        /// <param name="path">The path to the socket file that will be created.</param>
        /// <param name="inheritFilePermissions">
        /// When true, keep the file permissions inherited from the parent directory.
        /// </param>
        public void StartCygwinSocket(string path, bool inheritFilePermissions)
        {
            if (disposed)
            {
                throw new ObjectDisposedException(null);
            }

            if (cygwinSocket != null)
            {
                return;
            }

            // only overwrite a file if it looks like a CygwinSocket file.
            // TODO: Might be good to test that there are not network sockets using
            // the port specified in this file.
            if (File.Exists(path) && CygwinSocket.TestFile(path))
            {
                File.Delete(path);
            }

            cygwinSocket = new CygwinSocket(path, inheritFilePermissions)
            {
                ConnectionHandler = (stream, process) =>
                    ConnectionHandler(
                        stream,
                        process,
                        AgentConnectionType.Cygwin,
                        GetEndpointDisplayName(path)
                    ),
            };
        }

        public void StopCygwinSocket()
        {
            if (disposed)
            {
                throw new ObjectDisposedException(null);
            }

            if (cygwinSocket == null)
            {
                return;
            }

            cygwinSocket.Dispose();
            cygwinSocket = null;
        }

        /// <summary>
        /// Starts a msysgit style socket that can be used by the ssh program
        /// that comes with msysgit.
        /// </summary>
        /// <param name="path">The path to the socket file that will be created.</param>
        public void StartMsysSocket(string path)
        {
            StartMsysSocket(path, false);
        }

        /// <summary>
        /// Starts a msysgit style socket that can be used by the ssh program
        /// that comes with msysgit.
        /// </summary>
        /// <param name="path">The path to the socket file that will be created.</param>
        /// <param name="inheritFilePermissions">
        /// When true, keep the file permissions inherited from the parent directory.
        /// </param>
        public void StartMsysSocket(string path, bool inheritFilePermissions)
        {
            if (disposed)
            {
                throw new ObjectDisposedException(null);
            }

            if (msysSocket != null)
            {
                return;
            }

            // only overwrite a file if it looks like a MsysSocket file.
            // TODO: Might be good to test that there are not network sockets using
            // the port specified in this file.
            if (File.Exists(path) && MsysSocket.TestFile(path))
            {
                File.Delete(path);
            }

            msysSocket = new MsysSocket(path, inheritFilePermissions)
            {
                ConnectionHandler = (stream, process) =>
                    ConnectionHandler(
                        stream,
                        process,
                        AgentConnectionType.Msys,
                        GetEndpointDisplayName(path)
                    ),
            };
        }

        public void StopMsysSocket()
        {
            if (disposed)
            {
                throw new ObjectDisposedException(null);
            }

            if (msysSocket == null)
            {
                return;
            }

            msysSocket.Dispose();
            msysSocket = null;
        }

        /// <summary>
        /// Starts a wsl style socket that can be used by the ssh program
        /// that comes with wsl.
        /// </summary>
        /// <param name="path">The path to the socket file that will be created.</param>
        public void StartWslSocket(string path)
        {
            StartWslSocket(path, false);
        }

        /// <summary>
        /// Starts a wsl style socket that can be used by the ssh program
        /// that comes with wsl.
        /// </summary>
        /// <param name="path">The path to the socket file that will be created.</param>
        /// <param name="inheritFilePermissions">
        /// When true, keep the file permissions inherited from the parent directory.
        /// </param>
        public void StartWslSocket(string path, bool inheritFilePermissions)
        {
            if (disposed)
            {
                throw new ObjectDisposedException(null);
            }

            if (wslSocket != null)
            {
                return;
            }

            // only overwrite a file if it looks like a WslSocket file.
            if (File.Exists(path) && WslSocket.TestFile(path))
            {
                File.Delete(path);
            }
            wslSocket = new WslSocket(
                path,
                (stream, process) =>
                    ConnectionHandler(
                        stream,
                        process,
                        AgentConnectionType.Wsl,
                        GetEndpointDisplayName(path)
                    ),
                inheritFilePermissions
            );
        }

        public void StopWslSocket()
        {
            if (disposed)
            {
                throw new ObjectDisposedException(null);
            }

            if (wslSocket == null)
            {
                return;
            }

            wslSocket.Dispose();
            wslSocket = null;
        }

        public void StartWindowsOpenSshPipe()
        {
            StartWindowsOpenSshPipe(null);
        }

        public void StartWindowsOpenSshPipe(
            IEnumerable<SecurityIdentifier> additionalAllowedIdentitySids
        )
        {
            if (disposed)
            {
                throw new ObjectDisposedException(null);
            }

            if (opensshPipe != null)
            {
                return;
            }

            opensshPipe = new WindowsOpenSshPipe(
                (stream, process) =>
                    ConnectionHandler(
                        stream,
                        process,
                        AgentConnectionType.WindowsOpenSsh,
                        WindowsOpenSshPipe.DefaultPipeName,
                        null
                    ),
                additionalAllowedIdentitySids
            );
        }

        /// <summary>
        /// Starts a read-only Windows OpenSSH pipe restricted to matching keys.
        /// </summary>
        public void StartWindowsOpenSshPipe(
            string pipeName,
            Func<ISshKey, bool> keyFilter,
            IEnumerable<SecurityIdentifier> additionalAllowedIdentitySids
        )
        {
            if (disposed)
            {
                throw new ObjectDisposedException(null);
            }
            if (keyFilter == null)
            {
                throw new ArgumentNullException(nameof(keyFilter));
            }
            if (string.Equals(
                pipeName,
                WindowsOpenSshPipe.DefaultPipeName,
                StringComparison.OrdinalIgnoreCase
            ))
            {
                throw new ArgumentException("The default pipe name is reserved.", nameof(pipeName));
            }
            if (restrictedOpenSshPipes.ContainsKey(pipeName))
            {
                return;
            }

            restrictedOpenSshPipes.Add(
                pipeName,
                new WindowsOpenSshPipe(
                    pipeName,
                    (stream, process) =>
                        ConnectionHandler(
                            stream,
                            process,
                            AgentConnectionType.WindowsOpenSsh,
                            pipeName,
                            keyFilter
                        ),
                    additionalAllowedIdentitySids
                )
            );
        }

        public void StopWindowsOpenSshPipe(string pipeName)
        {
            if (disposed)
            {
                throw new ObjectDisposedException(null);
            }

            WindowsOpenSshPipe pipe;
            if (!restrictedOpenSshPipes.TryGetValue(pipeName, out pipe))
            {
                return;
            }

            pipe.Dispose();
            restrictedOpenSshPipes.Remove(pipeName);
        }

        public void StopRestrictedWindowsOpenSshPipes()
        {
            if (disposed)
            {
                throw new ObjectDisposedException(null);
            }

            foreach (var pipe in restrictedOpenSshPipes.Values.ToList())
            {
                pipe.Dispose();
            }
            restrictedOpenSshPipes.Clear();
        }

        public void StopWindowsOpenSshPipe()
        {
            if (disposed)
            {
                throw new ObjectDisposedException(null);
            }

            if (opensshPipe == null)
            {
                return;
            }

            opensshPipe.Dispose();
            opensshPipe = null;
        }

        public override void Dispose()
        {
            if (!disposed)
            {
                appContext.ExitThread();
                winThread.Join();
            }
        }

        #endregion


        #region /* private methods */

        private void RunWindowInNewAppcontext()
        {
            IntPtr hwnd;

            lock (lockObject)
            {
                // Create window
                hwnd = CreateWindowExW(
                    0, // dwExStyle
                    className, // lpClassName
                    className, // lpWindowName
                    0, // dwStyle
                    0, // x
                    0, // y
                    0, // nWidth
                    0, // nHeight
                    IntPtr.Zero, // hWndParent
                    IntPtr.Zero, // hMenu
                    IntPtr.Zero, // hInstance
                    IntPtr.Zero // lpParam
                );

                if (hwnd == IntPtr.Zero)
                {
                    Marshal.ThrowExceptionForHR(Marshal.GetHRForLastWin32Error());
                }

                // allow non-elevated processes to access the agent
                if (
                    !ChangeWindowMessageFilterEx(
                        hwnd,
                        WM_COPYDATA,
                        ChangeWindowMessageFilterExAction.Allow,
                        IntPtr.Zero
                    )
                )
                {
                    // non-fatal error, just debug message for now
                    var err = Marshal.GetHRForLastWin32Error();
                    var ex = Marshal.GetExceptionForHR(err);
                    Debug.WriteLine($"ChangeWindowMessageFilterEx failed: {ex.Message}");
                }

                appContext = new ApplicationContext();
                Monitor.Pulse(lockObject);
            }
            // Pageant window is run in its own application context so that it does
            // not block the UI thread of applications that use it.
            Application.Run(appContext);

            // make sure socket files are cleaned up when we stop.
            StopCygwinSocket();
            StopMsysSocket();
            StopWslSocket();
            StopWindowsOpenSshPipe();
            StopRestrictedWindowsOpenSshPipes();

            if (hwnd != IntPtr.Zero)
            {
                if (DestroyWindow(hwnd))
                {
                    disposed = true;
                }
            }
        }

        /// <summary>
        ///
        /// </summary>
        /// <param name="hWnd"></param>
        /// <param name="msg"></param>
        /// <param name="wParam"></param>
        /// <param name="lParam"></param>
        /// <returns></returns>
        private IntPtr CustomWndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
        {
            // we only care about COPYDATA messages
            if (msg != WM_COPYDATA)
            {
                return DefWindowProcW(hWnd, msg, wParam, lParam);
            }

            // convert lParam to something usable
            var copyData = Marshal.PtrToStructure<COPYDATASTRUCT>(lParam);

            if (
                ((IntPtr.Size == 4) && (copyData.dwData.ToUInt32() != AGENT_COPYDATA_ID))
                || ((IntPtr.Size == 8) && (copyData.dwData.ToUInt64() != AGENT_COPYDATA_ID))
            )
            {
                return FALSE;
            }

            var mapname = Marshal.PtrToStringAnsi(copyData.lpData);

            if (mapname.Length != copyData.cbData - 1)
            {
                return FALSE;
            }

            try
            {
                using (
                    var fileMap = MemoryMappedFile.OpenExisting(
                        mapname,
                        MemoryMappedFileRights.FullControl
                    )
                )
                {
                    if (fileMap.SafeMemoryMappedFileHandle.IsInvalid)
                    {
                        return FALSE;
                    }

                    var mapOwner = fileMap.GetAccessControl().GetOwner(typeof(SecurityIdentifier));

                    // check to see if message sender is same user as this program's user
                    // also see http://www.chiark.greenend.org.uk/~sgtatham/putty/wishlist/pageant-backwards-compatibility.html

                    var id = WindowsIdentity.GetCurrent();

                    var otherProcess = default(Process);

                    try
                    {
                        otherProcess = WinInternals.FindProcessWithMatchingHandle(fileMap);
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine(ex.ToString());
                    }

                    var context = new ConnectionContext(
                        otherProcess,
                        AgentConnectionType.Pageant
                    );

                    if (
                        IsPageantMapOwnerAllowed(
                            mapOwner as SecurityIdentifier,
                            id.User,
                            id.Owner,
                            pageantAllowedUserSids
                        )
                    )
                    {
                        using (var stream = fileMap.CreateViewStream())
                        {
                            AnswerMessage(stream, context);
                        }

                        return TRUE;
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.Fail(ex.ToString());
            }

            return FALSE;
        }

        internal static SecurityIdentifier[] GetPageantAllowedUserSids(
            IEnumerable<SecurityIdentifier> additionalAllowedUserSids
        )
        {
            var allowedSids = new HashSet<SecurityIdentifier>();

            if (additionalAllowedUserSids != null)
            {
                foreach (var sid in additionalAllowedUserSids)
                {
                    if (sid != null)
                    {
                        allowedSids.Add(sid);
                    }
                }
            }

            var result = new SecurityIdentifier[allowedSids.Count];
            allowedSids.CopyTo(result);
            return result;
        }

        internal static bool IsPageantMapOwnerAllowed(
            SecurityIdentifier mapOwner,
            SecurityIdentifier currentUser,
            SecurityIdentifier currentOwner,
            IEnumerable<SecurityIdentifier> additionalAllowedUserSids
        )
        {
            if (mapOwner == null)
            {
                return false;
            }

            if (mapOwner == currentUser || mapOwner == currentOwner)
            {
                return true;
            }

            if (additionalAllowedUserSids != null)
            {
                foreach (var sid in additionalAllowedUserSids)
                {
                    if (mapOwner == sid)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static void DoOSCheck()
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT)
            {
                throw new NotSupportedException("Pageant requires Windows");
            }
        }

        private void ConnectionHandler(
            Stream stream,
            Process process,
            AgentConnectionType agentType,
            string endpointName = null,
            Func<ISshKey, bool> keyFilter = null
        )
        {
            var context = new ConnectionContext(process, agentType, endpointName, keyFilter);

            try
            {
                while (true)
                {
                    AnswerMessage(stream, context);
                }
            }
            catch (IOException ex)
            {
                if (
                    ex.InnerException is SocketException socketException
                    && (
                        socketException.ErrorCode == WSAECONNABORTED
                        || socketException.ErrorCode == WSAECONNRESET
                    )
                )
                {
                    // expected error
                    return;
                }

                if (stream is PipeStream)
                {
                    // broken pipe is expected
                    return;
                }

                throw;
            }
        }

        private static string GetEndpointDisplayName(string path)
        {
            var name = Path.GetFileName(path);
            return string.IsNullOrEmpty(name) ? path : name;
        }

        #endregion
    }
}
