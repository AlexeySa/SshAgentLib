// SPDX-License-Identifier: MIT
// Copyright (c) 2022 David Lechner <david@lechnology.com>

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using dlech.SshAgentLib;
using SshAgentLib.Extension;

namespace SshAgentLib.Connection
{
    /// <summary>
    /// Identifies the transport used by a client connection.
    /// </summary>
    public enum AgentConnectionType
    {
        Unknown,
        Pageant,
        WindowsOpenSsh,
        Cygwin,
        Msys,
        Wsl,
        Unix,
    }

    /// <summary>
    /// Class for maintaining the state of a connection to an SSH agent.
    /// </summary>
    public sealed class ConnectionContext
    {
        private readonly List<SessionBind> sessions = new List<SessionBind>();
        private readonly Func<ISshKey, bool> keyFilter;
        private HashSet<string> advertisedKeyBlobs;

        /// <summary>
        /// Gets and sets the bound session information if this connection has
        /// been bound or <c>null</c> if the session has not been bound.
        /// </summary>
        /// <exception cref="InvalidOperationException">
        /// Thrown if trying to set a new non-null value when the context has
        /// has already been bound to a session.
        /// </exception>
        public IEnumerable<SessionBind> Sessions => sessions;

        /// <summary>
        /// Gets the processes on the other end of the connection. This may be
        /// <c>null</c> if it is not technically possible to get the process.
        /// </summary>
        public Process Process { get; }

        /// <summary>
        /// Gets a snapshot of the client process name, or <c>null</c> when unavailable.
        /// </summary>
        public string ProcessName { get; }

        /// <summary>
        /// Gets a snapshot of the client process ID, or <c>null</c> when unavailable.
        /// </summary>
        public int? ProcessId { get; }

        /// <summary>
        /// Gets the client process owner, or <c>null</c> when unavailable.
        /// </summary>
        public string ProcessUserName { get; }

        /// <summary>
        /// Gets the transport used by this client connection.
        /// </summary>
        public AgentConnectionType AgentType { get; }

        /// <summary>
        /// Gets the named endpoint used by this connection, or <c>null</c> when
        /// the transport does not have a named endpoint.
        /// </summary>
        public string EndpointName { get; }

        /// <summary>
        /// Gets whether this endpoint is restricted to a subset of identities.
        /// Restricted endpoints are read-only and may only sign with identities
        /// returned by a preceding request-identities operation.
        /// </summary>
        public bool IsRestrictedEndpoint => keyFilter != null;

        /// <summary>
        /// Creates a new connection context.
        /// </summary>
        /// <param name="process">
        /// The process on the other end of the connection.
        /// </param>
        /// <param name="agentType">The transport used by the connection.</param>
        public ConnectionContext(
            Process process = null,
            AgentConnectionType agentType = AgentConnectionType.Unknown
        ) : this(process, agentType, null, null)
        {
        }

        /// <summary>
        /// Creates a connection context for a named, optionally restricted endpoint.
        /// </summary>
        public ConnectionContext(
            Process process,
            AgentConnectionType agentType,
            string endpointName,
            Func<ISshKey, bool> keyFilter
        )
        {
            Process = process;
            AgentType = agentType;
            EndpointName = endpointName;
            this.keyFilter = keyFilter;

            if (process == null)
            {
                return;
            }

            try
            {
                ProcessId = process.Id;
            }
            catch (Exception) { }

            try
            {
                ProcessName = process.ProcessName;
            }
            catch (Exception) { }

            if (ProcessId.HasValue)
            {
                ProcessUserName = dlech.SshAgentLib.WinInternals.GetProcessUserName(
                    ProcessId.Value
                );
            }
        }

        public void AddSession(SessionBind session)
        {
            if (sessions.Any(s => s.Matches(session)))
            {
                throw new InvalidOperationException(
                    "a session with this id has already been added"
                );
            }

            sessions.Add(session);
        }

        internal bool IsKeyPermitted(ISshKey key)
        {
            return keyFilter == null || keyFilter(key);
        }

        internal void SetAdvertisedKeys(IEnumerable<ISshKey> keys)
        {
            if (!IsRestrictedEndpoint)
            {
                return;
            }

            advertisedKeyBlobs = new HashSet<string>(
                keys.Select(k => Convert.ToBase64String(k.GetPublicKeyBlob())),
                StringComparer.Ordinal
            );
        }

        internal bool WasKeyAdvertised(ISshKey key)
        {
            return !IsRestrictedEndpoint
                || (
                    advertisedKeyBlobs != null
                    && advertisedKeyBlobs.Contains(
                        Convert.ToBase64String(key.GetPublicKeyBlob())
                    )
                );
        }
    }
}
