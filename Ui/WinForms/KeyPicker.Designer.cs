namespace dlech.SshAgentLib.WinForms
{
  partial class KeyPicker
  {
    /// <summary>
    /// Required designer variable.
    /// </summary>
    private System.ComponentModel.IContainer components = null;

    /// <summary>
    /// Clean up any resources being used.
    /// </summary>
    /// <param name="disposing">true if managed resources should be disposed; otherwise, false.</param>
    protected override void Dispose(bool disposing)
    {
      if (disposing && (components != null)) {
        components.Dispose();
      }
      base.Dispose(disposing);
    }

    #region Windows Form Designer generated code

    /// <summary>
    /// Required method for Designer support - do not modify
    /// the contents of this method with the code editor.
    /// </summary>
    private void InitializeComponent()
    {
      this.components = new System.ComponentModel.Container();
      this.selectButton = new System.Windows.Forms.Button();
      this.cancelButton = new System.Windows.Forms.Button();
      this.keyDataGridView = new System.Windows.Forms.DataGridView();
      this.clientInfoTableLayoutPanel = new System.Windows.Forms.TableLayoutPanel();
      this.agentTypeLabel = new System.Windows.Forms.Label();
      this.agentTypeValueLabel = new System.Windows.Forms.Label();
      this.processLabel = new System.Windows.Forms.Label();
      this.processValueLabel = new System.Windows.Forms.Label();
      this.userLabel = new System.Windows.Forms.Label();
      this.userValueLabel = new System.Windows.Forms.Label();
      this.processInfoToolTip = new System.Windows.Forms.ToolTip(this.components);
      ((System.ComponentModel.ISupportInitialize)(this.keyDataGridView)).BeginInit();
      this.clientInfoTableLayoutPanel.SuspendLayout();
      this.SuspendLayout();
      // 
      // selectButton
      // 
      this.selectButton.Anchor = ((System.Windows.Forms.AnchorStyles)((System.Windows.Forms.AnchorStyles.Bottom | System.Windows.Forms.AnchorStyles.Right)));
      this.selectButton.DialogResult = System.Windows.Forms.DialogResult.OK;
      this.selectButton.Location = new System.Drawing.Point(996, 471);
      this.selectButton.Margin = new System.Windows.Forms.Padding(6, 6, 6, 6);
      this.selectButton.Name = "selectButton";
      this.selectButton.Size = new System.Drawing.Size(150, 44);
      this.selectButton.TabIndex = 2;
      this.selectButton.Text = "&Select";
      this.selectButton.UseVisualStyleBackColor = true;
      // 
      // cancelButton
      // 
      this.cancelButton.Anchor = ((System.Windows.Forms.AnchorStyles)((System.Windows.Forms.AnchorStyles.Bottom | System.Windows.Forms.AnchorStyles.Right)));
      this.cancelButton.DialogResult = System.Windows.Forms.DialogResult.Cancel;
      this.cancelButton.Location = new System.Drawing.Point(1158, 471);
      this.cancelButton.Margin = new System.Windows.Forms.Padding(6, 6, 6, 6);
      this.cancelButton.Name = "cancelButton";
      this.cancelButton.Size = new System.Drawing.Size(150, 44);
      this.cancelButton.TabIndex = 3;
      this.cancelButton.Text = "&Cancel";
      this.cancelButton.UseVisualStyleBackColor = true;
      // 
      // keyDataGridView
      // 
      this.keyDataGridView.Anchor = ((System.Windows.Forms.AnchorStyles)((((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Bottom)
      | System.Windows.Forms.AnchorStyles.Left)
      | System.Windows.Forms.AnchorStyles.Right)));
      this.keyDataGridView.AllowUserToAddRows = false;
      this.keyDataGridView.AllowUserToDeleteRows = false;
      this.keyDataGridView.ColumnHeadersHeightSizeMode = System.Windows.Forms.DataGridViewColumnHeadersHeightSizeMode.AutoSize;
      this.keyDataGridView.Location = new System.Drawing.Point(24, 57);
      this.keyDataGridView.Margin = new System.Windows.Forms.Padding(6, 6, 6, 6);
      this.keyDataGridView.Name = "keyDataGridView";
      this.keyDataGridView.ReadOnly = true;
      this.keyDataGridView.SelectionMode = System.Windows.Forms.DataGridViewSelectionMode.FullRowSelect;
      this.keyDataGridView.Size = new System.Drawing.Size(1284, 402);
      this.keyDataGridView.TabIndex = 1;
      this.keyDataGridView.CellDoubleClick += new System.Windows.Forms.DataGridViewCellEventHandler(this.keyDataGridView_CellDoubleClick);
      this.keyDataGridView.KeyDown += new System.Windows.Forms.KeyEventHandler(this.keyDataGridView_KeyDown);
      // 
      // clientInfoTableLayoutPanel
      // 
      this.clientInfoTableLayoutPanel.Anchor = ((System.Windows.Forms.AnchorStyles)(((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Left) 
      | System.Windows.Forms.AnchorStyles.Right)));
      this.clientInfoTableLayoutPanel.ColumnCount = 6;
      this.clientInfoTableLayoutPanel.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.AutoSize));
      this.clientInfoTableLayoutPanel.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 33.333F));
      this.clientInfoTableLayoutPanel.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.AutoSize));
      this.clientInfoTableLayoutPanel.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 33.333F));
      this.clientInfoTableLayoutPanel.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.AutoSize));
      this.clientInfoTableLayoutPanel.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 33.334F));
      this.clientInfoTableLayoutPanel.Controls.Add(this.agentTypeLabel, 0, 0);
      this.clientInfoTableLayoutPanel.Controls.Add(this.agentTypeValueLabel, 1, 0);
      this.clientInfoTableLayoutPanel.Controls.Add(this.processLabel, 2, 0);
      this.clientInfoTableLayoutPanel.Controls.Add(this.processValueLabel, 3, 0);
      this.clientInfoTableLayoutPanel.Controls.Add(this.userLabel, 4, 0);
      this.clientInfoTableLayoutPanel.Controls.Add(this.userValueLabel, 5, 0);
      this.clientInfoTableLayoutPanel.Location = new System.Drawing.Point(24, 17);
      this.clientInfoTableLayoutPanel.Margin = new System.Windows.Forms.Padding(6);
      this.clientInfoTableLayoutPanel.Name = "clientInfoTableLayoutPanel";
      this.clientInfoTableLayoutPanel.RowCount = 1;
      this.clientInfoTableLayoutPanel.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.AutoSize));
      this.clientInfoTableLayoutPanel.Size = new System.Drawing.Size(1284, 28);
      this.clientInfoTableLayoutPanel.TabIndex = 0;
      // 
      // agentTypeLabel
      // 
      this.agentTypeLabel.AutoSize = true;
      this.agentTypeLabel.Location = new System.Drawing.Point(0, 0);
      this.agentTypeLabel.Margin = new System.Windows.Forms.Padding(0, 0, 12, 0);
      this.agentTypeLabel.Name = "agentTypeLabel";
      this.agentTypeLabel.Size = new System.Drawing.Size(116, 25);
      this.agentTypeLabel.TabIndex = 0;
      this.agentTypeLabel.Text = "Agent type:";
      // 
      // agentTypeValueLabel
      // 
      this.agentTypeValueLabel.AutoEllipsis = true;
      this.agentTypeValueLabel.Dock = System.Windows.Forms.DockStyle.Fill;
      this.agentTypeValueLabel.Location = new System.Drawing.Point(128, 0);
      this.agentTypeValueLabel.Margin = new System.Windows.Forms.Padding(0);
      this.agentTypeValueLabel.Name = "agentTypeValueLabel";
      this.agentTypeValueLabel.Size = new System.Drawing.Size(1156, 25);
      this.agentTypeValueLabel.TabIndex = 1;
      // 
      // processLabel
      // 
      this.processLabel.AutoSize = true;
      this.processLabel.Location = new System.Drawing.Point(0, 25);
      this.processLabel.Margin = new System.Windows.Forms.Padding(0, 0, 12, 0);
      this.processLabel.Name = "processLabel";
      this.processLabel.Size = new System.Drawing.Size(88, 25);
      this.processLabel.TabIndex = 2;
      this.processLabel.Text = "Process:";
      // 
      // processValueLabel
      // 
      this.processValueLabel.AutoEllipsis = true;
      this.processValueLabel.Dock = System.Windows.Forms.DockStyle.Fill;
      this.processValueLabel.Location = new System.Drawing.Point(128, 25);
      this.processValueLabel.Margin = new System.Windows.Forms.Padding(0);
      this.processValueLabel.Name = "processValueLabel";
      this.processValueLabel.Size = new System.Drawing.Size(1156, 25);
      this.processValueLabel.TabIndex = 3;
      // 
      // userLabel
      // 
      this.userLabel.AutoSize = true;
      this.userLabel.Location = new System.Drawing.Point(0, 50);
      this.userLabel.Margin = new System.Windows.Forms.Padding(0, 0, 12, 0);
      this.userLabel.Name = "userLabel";
      this.userLabel.Size = new System.Drawing.Size(59, 25);
      this.userLabel.TabIndex = 4;
      this.userLabel.Text = "User:";
      // 
      // userValueLabel
      // 
      this.userValueLabel.AutoEllipsis = true;
      this.userValueLabel.Dock = System.Windows.Forms.DockStyle.Fill;
      this.userValueLabel.Location = new System.Drawing.Point(128, 50);
      this.userValueLabel.Margin = new System.Windows.Forms.Padding(0);
      this.userValueLabel.Name = "userValueLabel";
      this.userValueLabel.Size = new System.Drawing.Size(1156, 28);
      this.userValueLabel.TabIndex = 5;
      // 
      // KeyPicker
      // 
      this.AcceptButton = this.selectButton;
      this.AutoScaleDimensions = new System.Drawing.SizeF(12F, 25F);
      this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
      this.CancelButton = this.cancelButton;
      this.ClientSize = new System.Drawing.Size(1332, 538);
      this.Controls.Add(this.clientInfoTableLayoutPanel);
      this.Controls.Add(this.keyDataGridView);
      this.Controls.Add(this.cancelButton);
      this.Controls.Add(this.selectButton);
      this.FormBorderStyle = System.Windows.Forms.FormBorderStyle.FixedDialog;
      this.Margin = new System.Windows.Forms.Padding(6, 6, 6, 6);
      this.MaximizeBox = false;
      this.MinimizeBox = false;
      this.Name = "KeyPicker";
      this.ShowIcon = false;
      this.ShowInTaskbar = false;
      this.StartPosition = System.Windows.Forms.FormStartPosition.CenterParent;
      this.Text = "Select a Key";
      ((System.ComponentModel.ISupportInitialize)(this.keyDataGridView)).EndInit();
      this.clientInfoTableLayoutPanel.ResumeLayout(false);
      this.clientInfoTableLayoutPanel.PerformLayout();
      this.ResumeLayout(false);

    }

    #endregion

    private System.Windows.Forms.Button selectButton;
    private System.Windows.Forms.Button cancelButton;
    private System.Windows.Forms.DataGridView keyDataGridView;
    private System.Windows.Forms.TableLayoutPanel clientInfoTableLayoutPanel;
    private System.Windows.Forms.Label agentTypeLabel;
    private System.Windows.Forms.Label agentTypeValueLabel;
    private System.Windows.Forms.Label processLabel;
    private System.Windows.Forms.Label processValueLabel;
    private System.Windows.Forms.Label userLabel;
    private System.Windows.Forms.Label userValueLabel;
    private System.Windows.Forms.ToolTip processInfoToolTip;
  }
}
