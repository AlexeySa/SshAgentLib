// SPDX-License-Identifier: MIT
// Copyright (c) 2017,2022-2023 David Lechner <david@lechnology.com>

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;

using ConnectionHandler = System.Action<System.IO.Stream, System.Diagnostics.Process>;

namespace dlech.SshAgentLib
{
    /// <summary>
    /// A named pipe server for Windows OpenSSH.
    /// </summary>
    public sealed class WindowsOpenSshPipe : IDisposable
    {
        public const string DefaultPipeName = "openssh-ssh-agent";
        private const int bufferSize = 5 * 1024; // 5 KiB

        private readonly CancellationTokenSource cancelSource;
        private readonly List<Task> listenerTasks = new List<Task>();
        private readonly SecurityIdentifier[] allowedIdentitySids;

        public string PipeName { get; }

        /// <summary>
        /// Creates a new Windows OpenSSH Agent pipe.
        /// </summary>
        /// <param name="connectionHandler">
        /// A callback for handling client connections.
        /// </param>
        /// <exception cref="PageantRunningException">
        /// Thrown if the pipe file path is already in use.
        /// </exception>
        public WindowsOpenSshPipe(ConnectionHandler connectionHandler)
            : this(DefaultPipeName, connectionHandler, null)
        {
        }

        /// <summary>
        /// Creates a new Windows OpenSSH Agent pipe.
        /// </summary>
        /// <param name="connectionHandler">
        /// A callback for handling client connections.
        /// </param>
        /// <param name="additionalAllowedIdentitySids">
        /// Additional Windows users or groups that are allowed to access the pipe.
        /// The current user is always allowed.
        /// </param>
        /// <exception cref="PageantRunningException">
        /// Thrown if the pipe file path is already in use.
        /// </exception>
        public WindowsOpenSshPipe(
            ConnectionHandler connectionHandler,
            IEnumerable<SecurityIdentifier> additionalAllowedIdentitySids
        ) : this(DefaultPipeName, connectionHandler, additionalAllowedIdentitySids)
        {
        }

        /// <summary>
        /// Creates a named Windows OpenSSH Agent pipe.
        /// </summary>
        public WindowsOpenSshPipe(
            string pipeName,
            ConnectionHandler connectionHandler,
            IEnumerable<SecurityIdentifier> additionalAllowedIdentitySids = null
        )
        {
            if (string.IsNullOrWhiteSpace(pipeName))
            {
                throw new ArgumentException("Pipe name must not be empty.", nameof(pipeName));
            }
            if (pipeName.IndexOfAny(new[] { '\\', '/' }) >= 0)
            {
                throw new ArgumentException("Pipe name must not contain path separators.", nameof(pipeName));
            }

            PipeName = pipeName;

            if (File.Exists($"//./pipe/{PipeName}"))
            {
                throw new PageantRunningException();
            }

            allowedIdentitySids = GetAllowedIdentitySids(additionalAllowedIdentitySids);
            cancelSource = new CancellationTokenSource();
            listenerTasks.Add(RunListenerAsync(connectionHandler, cancelSource.Token));
            Debug.WriteLine($"Started Windows OpenSSH Pipe: {PipeName}");
        }

        internal static SecurityIdentifier[] GetAllowedIdentitySids(
            IEnumerable<SecurityIdentifier> additionalAllowedIdentitySids
        )
        {
            var allowedSids = new HashSet<SecurityIdentifier>
            {
                WindowsIdentity.GetCurrent().User,
            };

            if (additionalAllowedIdentitySids != null)
            {
                foreach (var sid in additionalAllowedIdentitySids)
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

        internal static PipeSecurity CreatePipeSecurity(
            IEnumerable<SecurityIdentifier> allowedIdentitySids
        )
        {
            var security = new PipeSecurity();

            foreach (var sid in allowedIdentitySids)
            {
                security.AddAccessRule(
                    new PipeAccessRule(
                        sid,
                        PipeAccessRights.ReadWrite | PipeAccessRights.CreateNewInstance,
                        AccessControlType.Allow
                    )
                );
            }

            return security;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetNamedPipeClientProcessId(
            IntPtr Pipe,
            out uint ClientProcessId
        );

        private async Task RunListenerAsync(
            ConnectionHandler connectionHandler,
            CancellationToken cancellationToken
        )
        {
            // The current user is always included. This also has the effect of
            // allowing non-elevated processes to access the agent when it is
            // running as an elevated process.
            var security = CreatePipeSecurity(allowedIdentitySids);

            using (
                var server = new NamedPipeServerStream(
                    PipeName,
                    PipeDirection.InOut,
                    NamedPipeServerStream.MaxAllowedServerInstances,
                    PipeTransmissionMode.Byte,
                    PipeOptions.WriteThrough | PipeOptions.Asynchronous,
                    bufferSize,
                    bufferSize,
                    security
                )
            )
            {
                await server.WaitForConnectionAsync(cancellationToken).ConfigureAwait(false);
                Debug.WriteLine("Received Windows OpenSSH Pipe client connection");

                lock (listenerTasks)
                {
                    if (!cancellationToken.IsCancellationRequested)
                    {
                        // start a new listener for the next connection
                        listenerTasks.Add(RunListenerAsync(connectionHandler, cancellationToken));
                    }
                }

                if (
                    !GetNamedPipeClientProcessId(
                        server.SafePipeHandle.DangerousGetHandle(),
                        out var clientPid
                    )
                )
                {
                    throw new IOException(
                        "Failed to get client PID",
                        Marshal.GetHRForLastWin32Error()
                    );
                }

                try
                {
                    var proc = Process.GetProcessById((int)clientPid);

                    using (cancellationToken.Register(() => server.Disconnect()))
                    {
                        await Task.Run(() => connectionHandler(server, proc), cancellationToken)
                            .ConfigureAwait(false);
                    }
                }
                catch (ArgumentException)
                {
                    // The SSH client process is gone! Nothing we can do ...
                    Debug.WriteLine($"OpenSSH pipe client already exited (PID: {clientPid})");
                }
            }
        }

        public void Dispose()
        {
            lock (listenerTasks)
            {
                // allow multiple calls to dispose
                if (listenerTasks.Count == 0)
                {
                    return;
                }

                cancelSource.Cancel();

                foreach (var task in listenerTasks)
                {
                    try
                    {
                        task.Wait();
                    }
                    catch (AggregateException)
                    {
                        // expected since we just canceled the task
                    }
                }

                listenerTasks.Clear();
            }

            Debug.WriteLine($"Stopped Windows OpenSSH Pipe: {PipeName}");
        }
    }
}
