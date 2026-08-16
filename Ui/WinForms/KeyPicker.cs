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
        private readonly List<DataGridView> keyViews = new List<DataGridView>();
        private TabControl keyTabControl;

        public IEnumerable<ISshKey> SelectedKeys
        {
            get
            {
                var view = keyTabControl == null
                    ? keyDataGridView
                    : keyTabControl.SelectedTab.Controls.OfType<DataGridView>().First();
                return view.SelectedRows
                    .Cast<DataGridViewRow>()
                    .Select(r => ((KeyWrapper)r.DataBoundItem).GetKey());
            }
        }

        public KeyPicker(IEnumerable<ISshKey> keys)
            : this(keys, null)
        {
        }

        public KeyPicker(IEnumerable<ISshKey> keys, ConnectionContext context)
            : this(keys, context, null)
        {
        }

        public KeyPicker(
            IEnumerable<ISshKey> keys,
            ConnectionContext context,
            Func<ISshKey, KeyDisplayInfo> keyDisplayInfoProvider
        )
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
            keyDataGridView.DataBindingComplete += keyDataGridView_DataBindingComplete;
            keyDataGridView.CellToolTipTextNeeded += keyDataGridView_CellToolTipTextNeeded;
            keyDataGridView.ScrollBars = ScrollBars.Both;

            var wrappers = keys.Select(
                k => new KeyWrapper(
                    k,
                    keyDisplayInfoProvider == null ? null : keyDisplayInfoProvider(k)
                )
            ).ToList();
            var dedicated = wrappers.Where(
                k => k.DisplayInfo != null && k.DisplayInfo.UseDedicatedTab
            ).ToList();

            if (dedicated.Any())
            {
                var regular = wrappers.Except(dedicated).ToList();
                InitializeTabs(regular, dedicated, context);
            }
            else
            {
                BindKeys(keyDataGridView, wrappers, false);
            }
        }

        private void InitializeTabs(
            IList<KeyWrapper> regular,
            IList<KeyWrapper> dedicated,
            ConnectionContext context
        )
        {
            keyTabControl = new TabControl
            {
                Location = keyDataGridView.Location,
                Size = keyDataGridView.Size,
                Anchor = keyDataGridView.Anchor,
                TabIndex = keyDataGridView.TabIndex,
            };

            Controls.Remove(keyDataGridView);

            TabPage regularPage = null;
            TabPage dedicatedPage = null;
            if (regular.Any())
            {
                regularPage = AddKeyTab("Keys", keyDataGridView, regular, false);
            }
            if (dedicated.Any())
            {
                var title = dedicated.Select(k => k.DisplayInfo.DedicatedTabTitle)
                    .FirstOrDefault(t => !string.IsNullOrWhiteSpace(t))
                    ?? "Windows OpenSSH pipes";
                var view = regularPage == null ? keyDataGridView : CreateKeyView();
                dedicatedPage = AddKeyTab(title, view, dedicated, true);
            }

            keyTabControl.SelectedIndexChanged += (sender, e) =>
            {
                foreach (var view in keyViews)
                {
                    if (view.Parent != keyTabControl.SelectedTab)
                    {
                        view.ClearSelection();
                    }
                }

                var activeView = keyTabControl.SelectedTab.Controls
                    .OfType<DataGridView>().First();
                if (activeView.SelectedRows.Count == 0 && activeView.Rows.Count > 0)
                {
                    activeView.Rows[0].Selected = true;
                }
            };

            Controls.Add(keyTabControl);
            keyTabControl.BringToFront();

            keyTabControl.SelectedTab = context != null
                && context.IsRestrictedEndpoint
                && dedicatedPage != null
                    ? dedicatedPage
                    : regularPage ?? dedicatedPage;
        }

        private TabPage AddKeyTab(
            string title,
            DataGridView view,
            IList<KeyWrapper> keys,
            bool showOpenSshPipe
        )
        {
            var page = new TabPage(title);
            view.Dock = DockStyle.Fill;
            page.Controls.Add(view);
            keyTabControl.TabPages.Add(page);
            keyViews.Add(view);
            BindKeys(view, keys, showOpenSshPipe);
            return page;
        }

        private DataGridView CreateKeyView()
        {
            var view = new DataGridView
            {
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize,
                ReadOnly = true,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                ScrollBars = ScrollBars.Both,
            };
            view.ColumnAdded += keyDataGridView_ColumnAdded;
            view.DataBindingComplete += keyDataGridView_DataBindingComplete;
            view.CellToolTipTextNeeded += keyDataGridView_CellToolTipTextNeeded;
            view.CellDoubleClick += keyDataGridView_CellDoubleClick;
            view.KeyDown += keyDataGridView_KeyDown;
            return view;
        }

        private static void BindKeys(
            DataGridView view,
            IList<KeyWrapper> keys,
            bool showOpenSshPipe
        )
        {
            view.Tag = showOpenSshPipe;
            view.DataSource = keys;
            ConfigureColumns(view, showOpenSshPipe);
            view.ClearSelection();
            if (view.Rows.Count > 0)
            {
                view.Rows[0].Selected = true;
            }
        }

        private static void ConfigureColumns(
            DataGridView view,
            bool showOpenSshPipe
        )
        {
            foreach (DataGridViewColumn column in view.Columns)
            {
                column.AutoSizeMode = DataGridViewAutoSizeColumnMode.AllCells;

                if (column.DataPropertyName == nameof(KeyWrapper.OpenSshPipe))
                {
                    column.HeaderText = "OpenSSH pipe";
                    column.Visible = showOpenSshPipe;
                }
            }

            var lastVisibleColumn = view.Columns
                .Cast<DataGridViewColumn>()
                .Where(column => column.Visible)
                .OrderBy(column => column.DisplayIndex)
                .LastOrDefault();
            if (lastVisibleColumn != null)
            {
                lastVisibleColumn.MinimumWidth = lastVisibleColumn.GetPreferredWidth(
                    DataGridViewAutoSizeColumnMode.AllCells,
                    true
                );
                lastVisibleColumn.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            }
        }

        private static string GetAgentTypeName(ConnectionContext context)
        {
            if (context == null)
            {
                return string.Empty;
            }

            string agentType;
            switch (context.AgentType)
            {
                case AgentConnectionType.Pageant:
                    // Pageant does not expose a socket/pipe endpoint to clients.
                    return "Pageant";
                case AgentConnectionType.WindowsOpenSsh:
                    agentType = "Windows OpenSSH";
                    break;
                case AgentConnectionType.Cygwin:
                    agentType = "Cygwin";
                    break;
                case AgentConnectionType.Msys:
                    agentType = "MSYS";
                    break;
                case AgentConnectionType.Wsl:
                    agentType = "WSL";
                    break;
                case AgentConnectionType.Unix:
                    agentType = "Unix";
                    break;
                default:
                    return string.Empty;
            }

            return string.IsNullOrEmpty(context.EndpointName)
                ? agentType
                : string.Format("{0} ({1})", agentType, context.EndpointName);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            ScaleToWorkingArea();
        }

        private void ScaleToWorkingArea()
        {
            var workingArea = Screen.FromControl(this).WorkingArea;
            Size = new System.Drawing.Size(
                Math.Min((int)Math.Round(Width * 1.3), workingArea.Width),
                Math.Min((int)Math.Round(Height * 1.3), workingArea.Height)
            );
            Location = new System.Drawing.Point(
                workingArea.Left + (workingArea.Width - Width) / 2,
                workingArea.Top + (workingArea.Height - Height) / 2
            );
            PerformLayout();
            LayoutKeyArea();
            foreach (var view in keyViews.Concat(new[] { keyDataGridView }).Distinct())
            {
                view.ScrollBars = ScrollBars.Both;
            }
        }

        private void LayoutKeyArea()
        {
            var keyArea = (Control)keyTabControl ?? keyDataGridView;
            var top = clientInfoTableLayoutPanel.Bottom + 12;
            var bottom = selectButton.Top - 12;
            keyArea.Bounds = new System.Drawing.Rectangle(
                clientInfoTableLayoutPanel.Left,
                top,
                clientInfoTableLayoutPanel.Width,
                Math.Max(1, bottom - top)
            );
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
            if (e.Column.DataPropertyName == nameof(KeyWrapper.OpenSshPipe))
            {
                e.Column.HeaderText = "OpenSSH pipe";
                e.Column.Visible = (sender as DataGridView)?.Tag as bool? == true;
                return;
            }
            if (
                e.Column.DataPropertyName == nameof(KeyWrapper.Confirm)
                || e.Column.DataPropertyName == nameof(KeyWrapper.Lifetime)
                || e.Column.DataPropertyName == nameof(KeyWrapper.Destination)
                || e.Column.DataPropertyName == nameof(KeyWrapper.LoadMode)
                || e.Column.DataPropertyName == nameof(KeyWrapper.DisplayInfo)
            )
            {
                e.Column.Visible = false;
            }
        }

        private void keyDataGridView_DataBindingComplete(
            object sender,
            DataGridViewBindingCompleteEventArgs e
        )
        {
            var view = (DataGridView)sender;
            ConfigureColumns(view, view.Tag as bool? == true);
        }

        private void keyDataGridView_CellToolTipTextNeeded(
            object sender,
            DataGridViewCellToolTipTextNeededEventArgs e
        )
        {
            var view = (DataGridView)sender;
            if (
                e.RowIndex < 0
                || e.ColumnIndex < 0
                || view.Columns[e.ColumnIndex].DataPropertyName
                    != nameof(KeyWrapper.OpenSshPipe)
            )
            {
                return;
            }

            var wrapper = view.Rows[e.RowIndex].DataBoundItem as KeyWrapper;
            if (wrapper?.DisplayInfo != null)
            {
                e.ToolTipText = wrapper.DisplayInfo.OpenSshPipeToolTip;
            }
        }

        private void keyDataGridView_CellDoubleClick(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0)
            {
                return;
            }
            var view = (DataGridView)sender;
            view.Rows[e.RowIndex].Selected = true;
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
