// SPDX-License-Identifier: MIT

namespace dlech.SshAgentLib
{
    /// <summary>
    /// Kernel-provided credentials for a connected Unix-domain socket peer.
    /// </summary>
    public sealed class UnixPeerCredentials
    {
        internal UnixPeerCredentials(int processId, int userId, int groupId)
        {
            ProcessId = processId;
            UserId = userId;
            GroupId = groupId;
        }

        public int ProcessId { get; }

        public int UserId { get; }

        public int GroupId { get; }
    }
}
