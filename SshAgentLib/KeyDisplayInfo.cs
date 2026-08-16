// SPDX-License-Identifier: MIT

namespace dlech.SshAgentLib
{
    /// <summary>
    /// Optional application-provided metadata used only by agent UI controls.
    /// </summary>
    public sealed class KeyDisplayInfo
    {
        public string LoadMode { get; set; }

        public string OpenSshPipe { get; set; }

        public string OpenSshPipeToolTip { get; set; }

        public bool UseDedicatedTab { get; set; }

        public string DedicatedTabTitle { get; set; }
    }
}
