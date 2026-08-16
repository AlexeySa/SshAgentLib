//
// UnixAgent.cs
//
// Author(s): David Lechner <david@lechnology.com>
//
// Copyright (c) 2012-2013,2015-2017 David Lechner
//
// Permission is hereby granted, free of charge, to any person obtaining a copy
// of this software and associated documentation files (the "Software"), to deal
// in the Software without restriction, including without limitation the rights
// to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
// copies of the Software, and to permit persons to whom the Software is
// furnished to do so, subject to the following conditions:
//
// The above copyright notice and this permission notice shall be included in
// all copies or substantial portions of the Software.
//
// THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
// IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
// FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
// AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
// LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
// OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN
// THE SOFTWARE.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Sockets;
using System.Threading;

using Mono.Unix;
using Mono.Unix.Native;
using SshAgentLib.Connection;

namespace dlech.SshAgentLib
{
    /// <summary>
    /// ssh-agent for linux
    /// </summary>
    /// <remarks>
    /// Code based on ssh-agent.c from OpenBSD/OpenSSH and
    /// http://msdn.microsoft.com/en-us/library/system.net.sockets.socketasynceventargs.aspx
    /// </remarks>
    public class UnixAgent : Agent
    {
        private sealed class UnixSocketListener : IDisposable
        {
            private static int clientCount;

            private readonly List<Mono.Unix.UnixClient> activeClients =
                new List<Mono.Unix.UnixClient>();
            private readonly object activeClientsLock = new object();
            private readonly Action<Stream, ConnectionContext> messageHandler;
            private readonly Func<ISshKey, bool> keyFilter;
            private readonly Func<UnixPeerCredentials, bool> peerAuthorizer;
            private readonly string socketDisplayName;
            private readonly string socketPath;
            private readonly UnixListener listener;
            private readonly Thread connectionThread;
            private bool disposed;

            public UnixSocketListener(
                string path,
                Func<ISshKey, bool> keyFilter,
                Func<UnixPeerCredentials, bool> peerAuthorizer,
                Action<Stream, ConnectionContext> messageHandler
            )
            {
                if (path == null)
                {
                    throw new ArgumentNullException(nameof(path));
                }

                socketPath = Path.GetFullPath(path);
                socketDisplayName = Path.GetFileName(socketPath);
                this.keyFilter = keyFilter;
                this.peerAuthorizer = peerAuthorizer;
                this.messageHandler = messageHandler;

                if (File.Exists(socketPath))
                {
                    var info = UnixFileSystemInfo.GetFileSystemEntry(socketPath);
                    if (info.IsSocket)
                    {
                        File.Delete(socketPath);
                    }
                    else
                    {
                        throw new IOException(
                            string.Format("The file '{0}' already exists.", socketPath)
                        );
                    }
                }

                var previousUmask = Syscall.umask(
                    FilePermissions.S_IXUSR
                    | FilePermissions.S_IRWXG
                    | FilePermissions.S_IRWXO
                );
                try
                {
                    listener = new UnixListener(socketPath);
                }
                finally
                {
                    Syscall.umask(previousUmask);
                }

                try
                {
                    // A non-null authorizer means the kernel mode permits all users
                    // to connect and the accepted peer credentials become the ACL.
                    if (peerAuthorizer != null)
                    {
                        if (Syscall.chmod(
                            socketPath,
                            FilePermissions.S_IRUSR
                            | FilePermissions.S_IWUSR
                            | FilePermissions.S_IRGRP
                            | FilePermissions.S_IWGRP
                            | FilePermissions.S_IROTH
                            | FilePermissions.S_IWOTH
                        ) != 0)
                        {
                            throw new IOException(
                                string.Format(
                                    "Failed to set permissions on Unix socket '{0}'.",
                                    socketPath
                                )
                            );
                        }
                    }

                    listener.Start();
                    connectionThread = new Thread(AcceptConnections)
                    {
                        Name = "UnixAgent",
                    };
                    connectionThread.Start();
                }
                catch
                {
                    listener.Dispose();
                    TryDeleteSocketFile();
                    throw;
                }
            }

            private void AcceptConnections()
            {
                try
                {
                    while (true)
                    {
                        var client = listener.AcceptUnixClient();
                        if (!IsPeerAuthorized(client))
                        {
                            client.Dispose();
                            continue;
                        }

                        var clientThread = new Thread(() => HandleClient(client));
                        lock (activeClientsLock)
                        {
                            if (disposed)
                            {
                                client.Dispose();
                                return;
                            }
                            activeClients.Add(client);
                        }
                        clientThread.Name = string.Format(
                            "UnixClient{0}", Interlocked.Increment(ref clientCount)
                        );
                        clientThread.Start();
                    }
                }
                catch (SocketException)
                {
                    // Expected when the listener is disposed.
                }
                catch (ObjectDisposedException)
                {
                    // Expected when the listener is disposed.
                }
                catch (Exception ex)
                {
                    Debug.Fail(ex.Message);
                }
            }

            private bool IsPeerAuthorized(Mono.Unix.UnixClient client)
            {
                if (peerAuthorizer == null)
                {
                    return true;
                }

                try
                {
                    var peer = client.PeerCredential;
                    return peerAuthorizer(new UnixPeerCredentials(
                        peer.ProcessID,
                        peer.UserID,
                        peer.GroupID
                    ));
                }
                catch (Exception ex)
                {
                    Debug.Fail(ex.Message);
                    return false;
                }
            }

            private void HandleClient(Mono.Unix.UnixClient client)
            {
                var context = new ConnectionContext(
                    null,
                    AgentConnectionType.Unix,
                    socketDisplayName,
                    keyFilter
                );

                try
                {
                    using (var stream = client.GetStream())
                    {
                        while (true)
                        {
                            messageHandler(stream, context);
                        }
                    }
                }
                catch (Exception)
                {
                    // Client streams throw when a connection is closed.
                }
                finally
                {
                    lock (activeClientsLock)
                    {
                        activeClients.Remove(client);
                    }
                    client.Dispose();
                }
            }

            public void Dispose()
            {
                if (disposed)
                {
                    return;
                }
                disposed = true;

                listener.Dispose();
                lock (activeClientsLock)
                {
                    foreach (var client in activeClients.ToArray())
                    {
                        client.Dispose();
                    }
                    activeClients.Clear();
                }
                TryDeleteSocketFile();
            }

            private void TryDeleteSocketFile()
            {
                try
                {
                    File.Delete(socketPath);
                }
                catch
                {
                    // Best effort cleanup.
                }
            }
        }

        private UnixSocketListener unixSocket;
        private readonly Dictionary<string, UnixSocketListener> restrictedUnixSockets =
            new Dictionary<string, UnixSocketListener>(StringComparer.Ordinal);
        private bool isDisposed;

        public static int GetCurrentUserId()
        {
            return checked((int)Syscall.geteuid());
        }

        public static bool TryResolveUserId(string userName, out int userId)
        {
            try
            {
                userId = checked((int)new UnixUserInfo(userName).UserId);
                return true;
            }
            catch
            {
                userId = -1;
                return false;
            }
        }

        public void StartUnixSocket(string socketPath)
        {
            StartUnixSocket(socketPath, null);
        }

        /// <summary>
        /// Starts the main Unix socket. A non-null peer authorizer creates the
        /// socket with mode 0666 and is called before any agent message is read.
        /// </summary>
        public void StartUnixSocket(
            string socketPath,
            Func<UnixPeerCredentials, bool> peerAuthorizer
        )
        {
            ThrowIfDisposed();
            if (unixSocket != null)
            {
                return;
            }

            try
            {
                unixSocket = CreateSocket(socketPath, null, peerAuthorizer);
            }
            catch (Exception ex)
            {
                throw new Exception(
                    string.Format("Failed to start Unix Agent: {0}", ex.Message),
                    ex
                );
            }
        }

        public void StopUnixSocket()
        {
            if (unixSocket == null)
            {
                return;
            }

            unixSocket.Dispose();
            unixSocket = null;
        }

        /// <summary>
        /// Starts a read-only Unix socket restricted to matching keys.
        /// </summary>
        public void StartRestrictedUnixSocket(
            string socketPath,
            Func<ISshKey, bool> keyFilter,
            Func<UnixPeerCredentials, bool> peerAuthorizer
        )
        {
            ThrowIfDisposed();
            if (socketPath == null)
            {
                throw new ArgumentNullException(nameof(socketPath));
            }
            if (keyFilter == null)
            {
                throw new ArgumentNullException(nameof(keyFilter));
            }

            var fullPath = Path.GetFullPath(socketPath);
            if (restrictedUnixSockets.ContainsKey(fullPath))
            {
                return;
            }

            restrictedUnixSockets.Add(
                fullPath,
                CreateSocket(fullPath, keyFilter, peerAuthorizer)
            );
        }

        public void StopRestrictedUnixSocket(string socketPath)
        {
            ThrowIfDisposed();
            var fullPath = Path.GetFullPath(socketPath);
            UnixSocketListener socket;
            if (!restrictedUnixSockets.TryGetValue(fullPath, out socket))
            {
                return;
            }

            socket.Dispose();
            restrictedUnixSockets.Remove(fullPath);
        }

        public void StopRestrictedUnixSockets()
        {
            ThrowIfDisposed();
            foreach (var socket in restrictedUnixSockets.Values)
            {
                socket.Dispose();
            }
            restrictedUnixSockets.Clear();
        }

        private UnixSocketListener CreateSocket(
            string socketPath,
            Func<ISshKey, bool> keyFilter,
            Func<UnixPeerCredentials, bool> peerAuthorizer
        )
        {
            return new UnixSocketListener(
                socketPath,
                keyFilter,
                peerAuthorizer,
                (stream, context) => AnswerMessage(stream, context)
            );
        }

        private void ThrowIfDisposed()
        {
            if (isDisposed)
            {
                throw new ObjectDisposedException(null);
            }
        }

        public override void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        protected virtual void Dispose(bool disposing)
        {
            if (!isDisposed && disposing)
            {
                StopRestrictedUnixSockets();
                StopUnixSocket();
            }
            isDisposed = true;
        }

        ~UnixAgent()
        {
            Dispose(false);
        }
    }
}
