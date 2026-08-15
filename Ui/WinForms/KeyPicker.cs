//
// KeyInfoView.cs
//
// Author(s): David Lechner <david@lechnology.com>
//
// Copyright (c) 2015 David Lechner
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
using System.Data;
using System.Linq;
using System.Windows.Forms;
using SshAgentLib.Connection;

namespace dlech.SshAgentLib.WinForms
{
    public partial class KeyPicker : Form
    {
        public IEnumerable<ISshKey> SelectedKeys
        {
            get
            {
                return keyDataGridView.SelectedRows
                    .Cast<DataGridViewRow>()
                    .Select(r => ((KeyWrapper)r.DataBoundItem).GetKey());
            }
        }

        public KeyPicker(IEnumerable<ISshKey> keys)
            : this(keys, null)
        {
        }

        public KeyPicker(IEnumerable<ISshKey> keys, ConnectionContext context)
        {
            if (keys == null)
            {
                throw new ArgumentNullException("keys");
            }

            if (!keys.Any())
            {
                throw new ArgumentException("No keys in list.", "keys");
            }

            InitializeComponent();
            agentTypeValueLabel.Text = GetAgentTypeName(context);
            processValueLabel.Text = GetProcessText(context);
            userValueLabel.Text = context == null ? string.Empty : context.ProcessUserName;
            processInfoToolTip.SetToolTip(agentTypeValueLabel, agentTypeValueLabel.Text);
            processInfoToolTip.SetToolTip(processValueLabel, processValueLabel.Text);
            processInfoToolTip.SetToolTip(userValueLabel, userValueLabel.Text);
            keyDataGridView.ColumnAdded += keyDataGridView_ColumnAdded;
            keyDataGridView.DataSource = keys.Select(k => new KeyWrapper(k)).ToList();
            keyDataGridView.Rows[0].Selected = true;
        }

        private static string GetAgentTypeName(ConnectionContext context)
        {
            if (context == null)
            {
                return string.Empty;
            }

            switch (context.AgentType)
            {
                case AgentConnectionType.Pageant:
                    return "Pageant";
                case AgentConnectionType.WindowsOpenSsh:
                    return "Windows OpenSSH";
                case AgentConnectionType.Cygwin:
                    return "Cygwin";
                case AgentConnectionType.Msys:
                    return "MSYS";
                case AgentConnectionType.Wsl:
                    return "WSL";
                case AgentConnectionType.Unix:
                    return "Unix";
                default:
                    return string.Empty;
            }
        }

        private static string GetProcessText(ConnectionContext context)
        {
            if (context == null)
            {
                return string.Empty;
            }

            if (!string.IsNullOrEmpty(context.ProcessName))
            {
                return context.ProcessId.HasValue
                    ? string.Format("{0} ({1})", context.ProcessName, context.ProcessId.Value)
                    : context.ProcessName;
            }

            return context.ProcessId.HasValue
                ? string.Format("({0})", context.ProcessId.Value)
                : string.Empty;
        }

        void keyDataGridView_ColumnAdded(object sender, DataGridViewColumnEventArgs e)
        {
            e.Column.AutoSizeMode = DataGridViewAutoSizeColumnMode.AllCells;
            if (
                e.Column.DataPropertyName == nameof(KeyWrapper.Confirm)
                || e.Column.DataPropertyName == nameof(KeyWrapper.Lifetime)
                || e.Column.DataPropertyName == nameof(KeyWrapper.Destination)
            )
            {
                e.Column.Visible = false;
            }
        }

        private void keyDataGridView_CellDoubleClick(object sender, DataGridViewCellEventArgs e)
        {
            keyDataGridView.Rows[e.RowIndex].Selected = true;
            AcceptButton.PerformClick();
        }

        private void keyDataGridView_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                AcceptButton.PerformClick();
                e.Handled = true;
            }
        }
    }
}
