// SPDX-License-Identifier: MIT
// Copyright (c) 2012-2014,2022 David Lechner <david@lechnology.com>

namespace dlech.SshAgentLib
{
    /// <summary>
    /// Wrapper around <see cref="ISshKey"/> for WinForms data binding.
    /// </summary>
    public class KeyWrapper
    {
        private ISshKey key;
        private readonly KeyDisplayInfo displayInfo;

        public bool Confirm
        {
            get { return key.HasConstraint(Agent.KeyConstraintType.SSH_AGENT_CONSTRAIN_CONFIRM); }
        }

        public bool Lifetime
        {
            get { return key.HasConstraint(Agent.KeyConstraintType.SSH_AGENT_CONSTRAIN_LIFETIME); }
        }

        public bool Destination
        {
            get { return key.DestinationConstraint != null; }
        }

        public string Comment
        {
            get { return key.Comment; }
        }

        public string Source
        {
            get { return key.Source; }
        }

        public string Type
        {
            get { return key.Algorithm.GetIdentifier(); }
        }

        public int Size
        {
            get { return key.Size; }
        }

        public string Fingerprint
        {
            get { return key.GetMD5Fingerprint().ToHexString(); }
        }

        public string LoadMode
        {
            get { return displayInfo == null ? string.Empty : displayInfo.LoadMode; }
        }

        public string OpenSshPipe
        {
            get { return displayInfo == null ? string.Empty : displayInfo.OpenSshPipe; }
        }

        public KeyDisplayInfo DisplayInfo
        {
            get { return displayInfo; }
        }

        public KeyWrapper(ISshKey key)
            : this(key, null)
        {
        }

        public KeyWrapper(ISshKey key, KeyDisplayInfo displayInfo)
        {
            this.key = key;
            this.displayInfo = displayInfo;
        }

        public ISshKey GetKey()
        {
            return key;
        }
    }
}
