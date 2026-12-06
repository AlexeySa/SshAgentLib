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

        /// <summary>
        /// Number of pipe instances kept waiting for clients at the same time
        /// (upstream: 1, so bursts of parallel ssh clients got ERROR_PIPE_BUSY).
        /// </summary>
        private const int ListenerPoolSize = 4;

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
            for (var i = 0; i < ListenerPoolSize; i++)
            {
                StartListener(connectionHandler, cancelSource.Token, 0);
            }
            AgentDiagLog.Write($"Started Windows OpenSSH Pipe: {PipeName} (log: {AgentDiagLog.FilePath})");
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

        // ---- diagnostics counters ----
        private int pendingListeners;   // instances waiting in ConnectNamedPipe
        private int activeConnections;  // connections being served
        private long totalConnections;
        private long listenerFailures;
        private volatile bool disposing;

        private void StartListener(
            ConnectionHandler connectionHandler,
            CancellationToken cancellationToken,
            int delayMs
        )
        {
            lock (listenerTasks)
            {
                if (disposing || cancellationToken.IsCancellationRequested)
                {
                    return;
                }
                // drop finished tasks so the list does not grow forever
                listenerTasks.RemoveAll(t => t.IsCompleted);
                listenerTasks.Add(RunListenerAsync(connectionHandler, cancellationToken, delayMs));
            }
        }

        private NamedPipeServerStream CreateServer()
        {
            // The current user is always included. This also has the effect of
            // allowing non-elevated processes to access the agent when it is
            // running as an elevated process.
            var security = CreatePipeSecurity(allowedIdentitySids);

            return new NamedPipeServerStream(
                PipeName,
                PipeDirection.InOut,
                NamedPipeServerStream.MaxAllowedServerInstances,
                PipeTransmissionMode.Byte,
                PipeOptions.WriteThrough | PipeOptions.Asynchronous,
                bufferSize,
                bufferSize,
                security
            );
        }

        /// <summary>
        /// One pipe instance: wait for a client, immediately start the next
        /// listener, then serve the client. Whatever happens, the chain of
        /// listeners is never allowed to die. (Upstream code: any exception
        /// before the next listener was started silently killed the pipe,
        /// and the exception was lost in an unobserved Task.)
        /// </summary>
        private async Task RunListenerAsync(
            ConnectionHandler connectionHandler,
            CancellationToken cancellationToken,
            int delayMs
        )
        {
            var nextStarted = false;
            var stage = "init";
            NamedPipeServerStream server = null;
            uint clientPid = 0;
            var connId = 0L;

            try
            {
                if (delayMs > 0)
                {
                    stage = "backoff";
                    await Task.Delay(delayMs, cancellationToken).ConfigureAwait(false);
                }

                stage = "create";
                server = CreateServer();

                stage = "wait";
                Interlocked.Increment(ref pendingListeners);
                try
                {
                    await server.WaitForConnectionAsync(cancellationToken).ConfigureAwait(false);
                }
                finally
                {
                    Interlocked.Decrement(ref pendingListeners);
                }

                connId = Interlocked.Increment(ref totalConnections);

                // start a new listener for the next connection ASAP
                StartListener(connectionHandler, cancellationToken, 0);
                nextStarted = true;

                stage = "pid";
                if (
                    !GetNamedPipeClientProcessId(
                        server.SafePipeHandle.DangerousGetHandle(),
                        out clientPid
                    )
                )
                {
                    throw new IOException(
                        "Failed to get client PID",
                        Marshal.GetHRForLastWin32Error()
                    );
                }

                Process proc;
                string procName;
                try
                {
                    proc = Process.GetProcessById((int)clientPid);
                    procName = SafeProcessName(proc);
                }
                catch (ArgumentException)
                {
                    // The SSH client process is gone! Nothing we can do ...
                    AgentDiagLog.Write(
                        $"[{PipeName}] #{connId} client already exited (PID {clientPid})"
                    );
                    return;
                }

                var active = Interlocked.Increment(ref activeConnections);
                AgentDiagLog.Write(
                    $"[{PipeName}] #{connId} connect pid={clientPid} ({procName}) active={active} pending={Volatile.Read(ref pendingListeners)}"
                );

                stage = "serve";
                var sw = Stopwatch.StartNew();
                try
                {
                    using (cancellationToken.Register(() => SafeDisconnect(server)))
                    {
                        await Task.Run(() => connectionHandler(server, proc), cancellationToken)
                            .ConfigureAwait(false);
                    }
                }
                finally
                {
                    var left = Interlocked.Decrement(ref activeConnections);
                    var ms = sw.ElapsedMilliseconds;
                    AgentDiagLog.Write(
                        $"[{PipeName}] #{connId} done pid={clientPid} in {ms} ms active={left}"
                            + (ms > 3000 ? "  <-- SLOW" : "")
                    );
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // normal shutdown
            }
            catch (Exception ex)
            {
                var n = Interlocked.Increment(ref listenerFailures);
                AgentDiagLog.Write(
                    $"[{PipeName}] #{connId} listener error at stage '{stage}' pid={clientPid} (failure #{n}, active={Volatile.Read(ref activeConnections)}, pending={Volatile.Read(ref pendingListeners)})",
                    ex
                );
            }
            finally
            {
                try
                {
                    server?.Dispose();
                }
                catch (Exception ex)
                {
                    AgentDiagLog.Write($"[{PipeName}] dispose error", ex);
                }

                if (!nextStarted && !cancellationToken.IsCancellationRequested && !disposing)
                {
                    // Failed before handing over to a new listener -> restart the chain.
                    // Back off a little if creating the pipe itself keeps failing.
                    var backoff = stage == "create" || stage == "backoff"
                        ? Math.Min(Math.Max(delayMs * 2, 100), 5000)
                        : 20;
                    AgentDiagLog.Write(
                        $"[{PipeName}] restarting listener (after '{stage}', delay {backoff} ms)"
                    );
                    StartListener(connectionHandler, cancellationToken, backoff);
                }
            }
        }

        private static string SafeProcessName(Process proc)
        {
            try
            {
                return proc.ProcessName;
            }
            catch
            {
                return "?";
            }
        }

        private static void SafeDisconnect(NamedPipeServerStream server)
        {
            try
            {
                server.Disconnect();
            }
            catch
            {
                // already closed
            }
        }

        public void Dispose()
        {
            Task[] tasks;
            lock (listenerTasks)
            {
                // allow multiple calls to dispose
                if (disposing)
                {
                    return;
                }
                disposing = true;
                cancelSource.Cancel();
                tasks = listenerTasks.ToArray();
                listenerTasks.Clear();
            }

            // Wait OUTSIDE the lock: a listener that has just accepted a connection
            // needs the lock to register its successor (upstream code could deadlock here).
            try
            {
                if (!Task.WaitAll(tasks, TimeSpan.FromSeconds(5)))
                {
                    AgentDiagLog.Write(
                        $"[{PipeName}] Dispose: some connections still busy after 5 s, abandoning them"
                    );
                }
            }
            catch (AggregateException)
            {
                // expected since we just canceled the tasks
            }

            AgentDiagLog.Write(
                $"Stopped Windows OpenSSH Pipe: {PipeName} (served {Interlocked.Read(ref totalConnections)}, failures {Interlocked.Read(ref listenerFailures)})"
            );
        }
    }
}
