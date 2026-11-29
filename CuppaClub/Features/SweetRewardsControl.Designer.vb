Option Strict On
Option Explicit On

Namespace Features
    <Global.Microsoft.VisualBasic.CompilerServices.DesignerGenerated()>
    Partial Class SweetRewardsControl
        Inherits System.Windows.Forms.UserControl

        <System.Diagnostics.DebuggerNonUserCode()>
        Protected Overrides Sub Dispose(ByVal disposing As Boolean)
            Try
                If disposing Then
                    CleanupRuntimeResources()
                    If components IsNot Nothing Then
                        components.Dispose()
                    End If
                End If
            Finally
                MyBase.Dispose(disposing)
            End Try
        End Sub

        Private components As System.ComponentModel.IContainer

        <System.Diagnostics.DebuggerStepThrough()>
        Private Sub InitializeComponent()
            Dim DataGridViewCellStyle1 As System.Windows.Forms.DataGridViewCellStyle = New System.Windows.Forms.DataGridViewCellStyle()
            Me.components = New System.ComponentModel.Container()
            Me._contentPanel = New System.Windows.Forms.Panel()
            Me._historyPage = New System.Windows.Forms.Panel()
            Me._historyGrid = New System.Windows.Forms.DataGridView()
            Me._colDate = New System.Windows.Forms.DataGridViewTextBoxColumn()
            Me._colType = New System.Windows.Forms.DataGridViewTextBoxColumn()
            Me._colDescription = New System.Windows.Forms.DataGridViewTextBoxColumn()
            Me._colDelta = New System.Windows.Forms.DataGridViewTextBoxColumn()
            Me._historyMessageLabel = New System.Windows.Forms.Label()
            Me._catalogPage = New System.Windows.Forms.Panel()
            Me._catalogHost = New System.Windows.Forms.Panel()
            Me._catalogFlow = New System.Windows.Forms.FlowLayoutPanel()
            Me._catalogMessageLabel = New System.Windows.Forms.Label()
            Me._detailPanel = New System.Windows.Forms.Panel()
            Me._detailFlow = New System.Windows.Forms.FlowLayoutPanel()
            Me._detailEmptyLabel = New System.Windows.Forms.Label()
            Me._detailStatusLabel = New System.Windows.Forms.Label()
            Me._detailTitleLabel = New System.Windows.Forms.Label()
            Me._detailDescriptionLabel = New System.Windows.Forms.Label()
            Me._detailDivider = New System.Windows.Forms.Panel()
            Me._detailCostLabel = New System.Windows.Forms.Label()
            Me._detailStockLabel = New System.Windows.Forms.Label()
            Me._detailBalanceLabel = New System.Windows.Forms.Label()
            Me._redeemButton = New System.Windows.Forms.Button()
            Me._redeemNoteLabel = New System.Windows.Forms.Label()
            Me._tabPanel = New System.Windows.Forms.Panel()
            Me._catalogTabButton = New System.Windows.Forms.Button()
            Me._historyTabButton = New System.Windows.Forms.Button()
            Me._feedbackPanel = New System.Windows.Forms.Panel()
            Me._feedbackLabel = New System.Windows.Forms.Label()
            Me._headerPanel = New System.Windows.Forms.Panel()
            Me._balanceCard = New System.Windows.Forms.Panel()
            Me._balanceCaptionLabel = New System.Windows.Forms.Label()
            Me._balanceValueLabel = New System.Windows.Forms.Label()
            Me._updatedLabel = New System.Windows.Forms.Label()
            Me._refreshButton = New System.Windows.Forms.Button()
            Me._subtitleLabel = New System.Windows.Forms.Label()
            Me._titleLabel = New System.Windows.Forms.Label()
            Me._contentPanel.SuspendLayout()
            Me._historyPage.SuspendLayout()
            CType(Me._historyGrid, System.ComponentModel.ISupportInitialize).BeginInit()
            Me._catalogPage.SuspendLayout()
            Me._catalogHost.SuspendLayout()
            Me._detailPanel.SuspendLayout()
            Me._detailFlow.SuspendLayout()
            Me._tabPanel.SuspendLayout()
            Me._feedbackPanel.SuspendLayout()
            Me._headerPanel.SuspendLayout()
            Me._balanceCard.SuspendLayout()
            Me.SuspendLayout()
            '
            '_contentPanel
            '
            Me._contentPanel.BackColor = System.Drawing.Color.FromArgb(250, 244, 236)
            Me._contentPanel.Controls.Add(Me._historyPage)
            Me._contentPanel.Controls.Add(Me._catalogPage)
            Me._contentPanel.Dock = System.Windows.Forms.DockStyle.Fill
            Me._contentPanel.Location = New System.Drawing.Point(0, 216)
            Me._contentPanel.Name = "_contentPanel"
            Me._contentPanel.Padding = New System.Windows.Forms.Padding(24, 8, 24, 16)
            Me._contentPanel.Size = New System.Drawing.Size(952, 480)
            Me._contentPanel.TabIndex = 3
            '
            '_historyPage
            '
            Me._historyPage.Controls.Add(Me._historyGrid)
            Me._historyPage.Controls.Add(Me._historyMessageLabel)
            Me._historyPage.Dock = System.Windows.Forms.DockStyle.Fill
            Me._historyPage.Location = New System.Drawing.Point(24, 8)
            Me._historyPage.Name = "_historyPage"
            Me._historyPage.Size = New System.Drawing.Size(904, 456)
            Me._historyPage.TabIndex = 1
            Me._historyPage.Visible = False
            '
            '_historyGrid
            '
            Me._historyGrid.AllowUserToAddRows = False
            Me._historyGrid.AllowUserToDeleteRows = False
            Me._historyGrid.AllowUserToResizeRows = False
            Me._historyGrid.BackgroundColor = System.Drawing.Color.FromArgb(255, 253, 249)
            Me._historyGrid.BorderStyle = System.Windows.Forms.BorderStyle.FixedSingle
            Me._historyGrid.ColumnHeadersHeight = 34
            Me._historyGrid.Columns.AddRange(New System.Windows.Forms.DataGridViewColumn() {Me._colDate, Me._colType, Me._colDescription, Me._colDelta})
            DataGridViewCellStyle1.Alignment = System.Windows.Forms.DataGridViewContentAlignment.MiddleLeft
            DataGridViewCellStyle1.BackColor = System.Drawing.Color.FromArgb(255, 253, 249)
            DataGridViewCellStyle1.Font = New System.Drawing.Font("Segoe UI", 9.5!, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point)
            DataGridViewCellStyle1.ForeColor = System.Drawing.Color.FromArgb(59, 38, 28)
            DataGridViewCellStyle1.SelectionBackColor = System.Drawing.Color.FromArgb(243, 232, 220)
            DataGridViewCellStyle1.SelectionForeColor = System.Drawing.Color.FromArgb(59, 38, 28)
            Me._historyGrid.DefaultCellStyle = DataGridViewCellStyle1
            Me._historyGrid.Dock = System.Windows.Forms.DockStyle.Fill
            Me._historyGrid.EnableHeadersVisualStyles = False
            Me._historyGrid.GridColor = System.Drawing.Color.FromArgb(226, 211, 195)
            Me._historyGrid.Location = New System.Drawing.Point(0, 0)
            Me._historyGrid.MultiSelect = False
            Me._historyGrid.Name = "_historyGrid"
            Me._historyGrid.ReadOnly = True
            Me._historyGrid.RowHeadersVisible = False
            Me._historyGrid.RowTemplate.Height = 32
            Me._historyGrid.SelectionMode = System.Windows.Forms.DataGridViewSelectionMode.FullRowSelect
            Me._historyGrid.Size = New System.Drawing.Size(904, 456)
            Me._historyGrid.TabIndex = 0
            '
            '_colDate
            '
            Me._colDate.HeaderText = "Tanggal"
            Me._colDate.Name = "_colDate"
            Me._colDate.ReadOnly = True
            Me._colDate.SortMode = System.Windows.Forms.DataGridViewColumnSortMode.NotSortable
            Me._colDate.Width = 160
            '
            '_colType
            '
            Me._colType.HeaderText = "Tipe"
            Me._colType.Name = "_colType"
            Me._colType.ReadOnly = True
            Me._colType.SortMode = System.Windows.Forms.DataGridViewColumnSortMode.NotSortable
            Me._colType.Width = 120
            '
            '_colDescription
            '
            Me._colDescription.AutoSizeMode = System.Windows.Forms.DataGridViewAutoSizeColumnMode.Fill
            Me._colDescription.HeaderText = "Deskripsi"
            Me._colDescription.MinimumWidth = 120
            Me._colDescription.Name = "_colDescription"
            Me._colDescription.ReadOnly = True
            Me._colDescription.SortMode = System.Windows.Forms.DataGridViewColumnSortMode.NotSortable
            '
            '_colDelta
            '
            Me._colDelta.HeaderText = "Perubahan poin"
            Me._colDelta.Name = "_colDelta"
            Me._colDelta.ReadOnly = True
            Me._colDelta.SortMode = System.Windows.Forms.DataGridViewColumnSortMode.NotSortable
            Me._colDelta.Width = 140
            '
            '_historyMessageLabel
            '
            Me._historyMessageLabel.BackColor = System.Drawing.Color.FromArgb(255, 253, 249)
            Me._historyMessageLabel.Dock = System.Windows.Forms.DockStyle.Fill
            Me._historyMessageLabel.Font = New System.Drawing.Font("Segoe UI", 9.5!, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point)
            Me._historyMessageLabel.ForeColor = System.Drawing.Color.FromArgb(110, 86, 71)
            Me._historyMessageLabel.Location = New System.Drawing.Point(0, 0)
            Me._historyMessageLabel.Name = "_historyMessageLabel"
            Me._historyMessageLabel.Padding = New System.Windows.Forms.Padding(24)
            Me._historyMessageLabel.Size = New System.Drawing.Size(904, 456)
            Me._historyMessageLabel.TabIndex = 1
            Me._historyMessageLabel.Text = "Riwayat poin"
            Me._historyMessageLabel.TextAlign = System.Drawing.ContentAlignment.MiddleCenter
            Me._historyMessageLabel.Visible = False
            '
            '_catalogPage
            '
            Me._catalogPage.Controls.Add(Me._catalogHost)
            Me._catalogPage.Controls.Add(Me._detailPanel)
            Me._catalogPage.Dock = System.Windows.Forms.DockStyle.Fill
            Me._catalogPage.Location = New System.Drawing.Point(24, 8)
            Me._catalogPage.Name = "_catalogPage"
            Me._catalogPage.Size = New System.Drawing.Size(904, 456)
            Me._catalogPage.TabIndex = 0
            '
            '_catalogHost
            '
            Me._catalogHost.Controls.Add(Me._catalogFlow)
            Me._catalogHost.Controls.Add(Me._catalogMessageLabel)
            Me._catalogHost.Dock = System.Windows.Forms.DockStyle.Fill
            Me._catalogHost.Location = New System.Drawing.Point(0, 0)
            Me._catalogHost.Name = "_catalogHost"
            Me._catalogHost.Padding = New System.Windows.Forms.Padding(0, 0, 16, 0)
            Me._catalogHost.Size = New System.Drawing.Size(560, 456)
            Me._catalogHost.TabIndex = 0
            '
            '_catalogFlow
            '
            Me._catalogFlow.AutoScroll = True
            Me._catalogFlow.BackColor = System.Drawing.Color.FromArgb(250, 244, 236)
            Me._catalogFlow.Dock = System.Windows.Forms.DockStyle.Fill
            Me._catalogFlow.FlowDirection = System.Windows.Forms.FlowDirection.TopDown
            Me._catalogFlow.Location = New System.Drawing.Point(0, 0)
            Me._catalogFlow.Name = "_catalogFlow"
            Me._catalogFlow.Size = New System.Drawing.Size(544, 456)
            Me._catalogFlow.TabIndex = 0
            Me._catalogFlow.WrapContents = False
            '
            '_catalogMessageLabel
            '
            Me._catalogMessageLabel.BackColor = System.Drawing.Color.FromArgb(255, 253, 249)
            Me._catalogMessageLabel.Dock = System.Windows.Forms.DockStyle.Fill
            Me._catalogMessageLabel.Font = New System.Drawing.Font("Segoe UI", 9.5!, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point)
            Me._catalogMessageLabel.ForeColor = System.Drawing.Color.FromArgb(110, 86, 71)
            Me._catalogMessageLabel.Location = New System.Drawing.Point(0, 0)
            Me._catalogMessageLabel.Name = "_catalogMessageLabel"
            Me._catalogMessageLabel.Padding = New System.Windows.Forms.Padding(24)
            Me._catalogMessageLabel.Size = New System.Drawing.Size(544, 456)
            Me._catalogMessageLabel.TabIndex = 1
            Me._catalogMessageLabel.Text = "Katalog reward"
            Me._catalogMessageLabel.TextAlign = System.Drawing.ContentAlignment.MiddleCenter
            Me._catalogMessageLabel.Visible = False
            '
            '_detailPanel
            '
            Me._detailPanel.BackColor = System.Drawing.Color.FromArgb(255, 253, 249)
            Me._detailPanel.Controls.Add(Me._detailFlow)
            Me._detailPanel.Dock = System.Windows.Forms.DockStyle.Right
            Me._detailPanel.Location = New System.Drawing.Point(560, 0)
            Me._detailPanel.Name = "_detailPanel"
            Me._detailPanel.Padding = New System.Windows.Forms.Padding(16)
            Me._detailPanel.Size = New System.Drawing.Size(344, 456)
            Me._detailPanel.TabIndex = 1
            '
            '_detailFlow
            '
            Me._detailFlow.AutoScroll = True
            Me._detailFlow.Controls.Add(Me._detailEmptyLabel)
            Me._detailFlow.Controls.Add(Me._detailStatusLabel)
            Me._detailFlow.Controls.Add(Me._detailTitleLabel)
            Me._detailFlow.Controls.Add(Me._detailDescriptionLabel)
            Me._detailFlow.Controls.Add(Me._detailDivider)
            Me._detailFlow.Controls.Add(Me._detailCostLabel)
            Me._detailFlow.Controls.Add(Me._detailStockLabel)
            Me._detailFlow.Controls.Add(Me._detailBalanceLabel)
            Me._detailFlow.Controls.Add(Me._redeemButton)
            Me._detailFlow.Controls.Add(Me._redeemNoteLabel)
            Me._detailFlow.Dock = System.Windows.Forms.DockStyle.Fill
            Me._detailFlow.FlowDirection = System.Windows.Forms.FlowDirection.TopDown
            Me._detailFlow.Location = New System.Drawing.Point(16, 16)
            Me._detailFlow.Name = "_detailFlow"
            Me._detailFlow.Size = New System.Drawing.Size(312, 424)
            Me._detailFlow.TabIndex = 0
            Me._detailFlow.WrapContents = False
            '
            '_detailEmptyLabel
            '
            Me._detailEmptyLabel.Font = New System.Drawing.Font("Segoe UI", 9.5!, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point)
            Me._detailEmptyLabel.ForeColor = System.Drawing.Color.FromArgb(110, 86, 71)
            Me._detailEmptyLabel.Location = New System.Drawing.Point(0, 0)
            Me._detailEmptyLabel.Margin = New System.Windows.Forms.Padding(0)
            Me._detailEmptyLabel.Name = "_detailEmptyLabel"
            Me._detailEmptyLabel.Size = New System.Drawing.Size(296, 60)
            Me._detailEmptyLabel.TabIndex = 0
            Me._detailEmptyLabel.Text = "Pilih satu reward dari katalog untuk melihat detail dan syarat penukarannya."
            '
            '_detailStatusLabel
            '
            Me._detailStatusLabel.AutoSize = True
            Me._detailStatusLabel.BackColor = System.Drawing.Color.FromArgb(234, 242, 236)
            Me._detailStatusLabel.Font = New System.Drawing.Font("Segoe UI", 8.5!, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point)
            Me._detailStatusLabel.ForeColor = System.Drawing.Color.FromArgb(47, 79, 56)
            Me._detailStatusLabel.Location = New System.Drawing.Point(0, 0)
            Me._detailStatusLabel.Margin = New System.Windows.Forms.Padding(0, 0, 0, 8)
            Me._detailStatusLabel.Name = "_detailStatusLabel"
            Me._detailStatusLabel.Padding = New System.Windows.Forms.Padding(8, 3, 8, 3)
            Me._detailStatusLabel.Size = New System.Drawing.Size(65, 25)
            Me._detailStatusLabel.TabIndex = 1
            Me._detailStatusLabel.Text = "Tersedia"
            Me._detailStatusLabel.Visible = False
            '
            '_detailTitleLabel
            '
            Me._detailTitleLabel.AutoSize = True
            Me._detailTitleLabel.Font = New System.Drawing.Font("Segoe UI", 12.0!, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point)
            Me._detailTitleLabel.ForeColor = System.Drawing.Color.FromArgb(59, 38, 28)
            Me._detailTitleLabel.Location = New System.Drawing.Point(0, 33)
            Me._detailTitleLabel.Margin = New System.Windows.Forms.Padding(0, 0, 0, 8)
            Me._detailTitleLabel.MaximumSize = New System.Drawing.Size(296, 0)
            Me._detailTitleLabel.Name = "_detailTitleLabel"
            Me._detailTitleLabel.Size = New System.Drawing.Size(88, 21)
            Me._detailTitleLabel.TabIndex = 2
            Me._detailTitleLabel.Text = "Nama reward"
            Me._detailTitleLabel.Visible = False
            '
            '_detailDescriptionLabel
            '
            Me._detailDescriptionLabel.AutoSize = True
            Me._detailDescriptionLabel.Font = New System.Drawing.Font("Segoe UI", 9.5!, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point)
            Me._detailDescriptionLabel.ForeColor = System.Drawing.Color.FromArgb(110, 86, 71)
            Me._detailDescriptionLabel.Location = New System.Drawing.Point(0, 62)
            Me._detailDescriptionLabel.Margin = New System.Windows.Forms.Padding(0, 0, 0, 12)
            Me._detailDescriptionLabel.MaximumSize = New System.Drawing.Size(296, 0)
            Me._detailDescriptionLabel.Name = "_detailDescriptionLabel"
            Me._detailDescriptionLabel.Size = New System.Drawing.Size(66, 17)
            Me._detailDescriptionLabel.TabIndex = 3
            Me._detailDescriptionLabel.Text = "Deskripsi"
            Me._detailDescriptionLabel.Visible = False
            '
            '_detailDivider
            '
            Me._detailDivider.BackColor = System.Drawing.Color.FromArgb(226, 211, 195)
            Me._detailDivider.Location = New System.Drawing.Point(0, 91)
            Me._detailDivider.Margin = New System.Windows.Forms.Padding(0, 0, 0, 12)
            Me._detailDivider.Name = "_detailDivider"
            Me._detailDivider.Size = New System.Drawing.Size(296, 1)
            Me._detailDivider.TabIndex = 4
            Me._detailDivider.Visible = False
            '
            '_detailCostLabel
            '
            Me._detailCostLabel.AutoSize = True
            Me._detailCostLabel.Font = New System.Drawing.Font("Segoe UI", 10.5!, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point)
            Me._detailCostLabel.ForeColor = System.Drawing.Color.FromArgb(59, 38, 28)
            Me._detailCostLabel.Location = New System.Drawing.Point(0, 104)
            Me._detailCostLabel.Margin = New System.Windows.Forms.Padding(0, 0, 0, 4)
            Me._detailCostLabel.MaximumSize = New System.Drawing.Size(296, 0)
            Me._detailCostLabel.Name = "_detailCostLabel"
            Me._detailCostLabel.Size = New System.Drawing.Size(85, 19)
            Me._detailCostLabel.TabIndex = 5
            Me._detailCostLabel.Text = "Biaya poin"
            Me._detailCostLabel.Visible = False
            '
            '_detailStockLabel
            '
            Me._detailStockLabel.AutoSize = True
            Me._detailStockLabel.Font = New System.Drawing.Font("Segoe UI", 9.5!, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point)
            Me._detailStockLabel.ForeColor = System.Drawing.Color.FromArgb(110, 86, 71)
            Me._detailStockLabel.Location = New System.Drawing.Point(0, 127)
            Me._detailStockLabel.Margin = New System.Windows.Forms.Padding(0, 0, 0, 4)
            Me._detailStockLabel.MaximumSize = New System.Drawing.Size(296, 0)
            Me._detailStockLabel.Name = "_detailStockLabel"
            Me._detailStockLabel.Size = New System.Drawing.Size(34, 17)
            Me._detailStockLabel.TabIndex = 6
            Me._detailStockLabel.Text = "Stok"
            Me._detailStockLabel.Visible = False
            '
            '_detailBalanceLabel
            '
            Me._detailBalanceLabel.AutoSize = True
            Me._detailBalanceLabel.Font = New System.Drawing.Font("Segoe UI", 9.5!, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point)
            Me._detailBalanceLabel.ForeColor = System.Drawing.Color.FromArgb(59, 38, 28)
            Me._detailBalanceLabel.Location = New System.Drawing.Point(0, 148)
            Me._detailBalanceLabel.Margin = New System.Windows.Forms.Padding(0, 0, 0, 16)
            Me._detailBalanceLabel.MaximumSize = New System.Drawing.Size(296, 0)
            Me._detailBalanceLabel.Name = "_detailBalanceLabel"
            Me._detailBalanceLabel.Size = New System.Drawing.Size(45, 17)
            Me._detailBalanceLabel.TabIndex = 7
            Me._detailBalanceLabel.Text = "Saldo"
            Me._detailBalanceLabel.Visible = False
            '
            '_redeemButton
            '
            Me._redeemButton.Enabled = False
            Me._redeemButton.Location = New System.Drawing.Point(0, 181)
            Me._redeemButton.Margin = New System.Windows.Forms.Padding(0, 0, 0, 8)
            Me._redeemButton.Name = "_redeemButton"
            Me._redeemButton.Size = New System.Drawing.Size(296, 38)
            Me._redeemButton.TabIndex = 8
            Me._redeemButton.Text = "Tukar reward"
            Me._redeemButton.UseVisualStyleBackColor = False
            Me._redeemButton.Visible = False
            '
            '_redeemNoteLabel
            '
            Me._redeemNoteLabel.AutoSize = True
            Me._redeemNoteLabel.BackColor = System.Drawing.Color.FromArgb(253, 243, 227)
            Me._redeemNoteLabel.Font = New System.Drawing.Font("Segoe UI", 9.0!, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point)
            Me._redeemNoteLabel.ForeColor = System.Drawing.Color.FromArgb(122, 70, 14)
            Me._redeemNoteLabel.Location = New System.Drawing.Point(0, 227)
            Me._redeemNoteLabel.Margin = New System.Windows.Forms.Padding(0)
            Me._redeemNoteLabel.MaximumSize = New System.Drawing.Size(296, 0)
            Me._redeemNoteLabel.Name = "_redeemNoteLabel"
            Me._redeemNoteLabel.Padding = New System.Windows.Forms.Padding(8)
            Me._redeemNoteLabel.Size = New System.Drawing.Size(114, 33)
            Me._redeemNoteLabel.TabIndex = 9
            Me._redeemNoteLabel.Text = "Catatan penukaran"
            Me._redeemNoteLabel.Visible = False
            '
            '_tabPanel
            '
            Me._tabPanel.BackColor = System.Drawing.Color.FromArgb(250, 244, 236)
            Me._tabPanel.Controls.Add(Me._catalogTabButton)
            Me._tabPanel.Controls.Add(Me._historyTabButton)
            Me._tabPanel.Dock = System.Windows.Forms.DockStyle.Top
            Me._tabPanel.Location = New System.Drawing.Point(0, 168)
            Me._tabPanel.Name = "_tabPanel"
            Me._tabPanel.Size = New System.Drawing.Size(952, 48)
            Me._tabPanel.TabIndex = 2
            '
            '_catalogTabButton
            '
            Me._catalogTabButton.Location = New System.Drawing.Point(24, 6)
            Me._catalogTabButton.Name = "_catalogTabButton"
            Me._catalogTabButton.Size = New System.Drawing.Size(150, 34)
            Me._catalogTabButton.TabIndex = 0
            Me._catalogTabButton.Text = "Katalog Reward"
            Me._catalogTabButton.UseVisualStyleBackColor = False
            '
            '_historyTabButton
            '
            Me._historyTabButton.Location = New System.Drawing.Point(182, 6)
            Me._historyTabButton.Name = "_historyTabButton"
            Me._historyTabButton.Size = New System.Drawing.Size(150, 34)
            Me._historyTabButton.TabIndex = 1
            Me._historyTabButton.Text = "Riwayat Poin"
            Me._historyTabButton.UseVisualStyleBackColor = False
            '
            '_feedbackPanel
            '
            Me._feedbackPanel.BackColor = System.Drawing.Color.FromArgb(250, 244, 236)
            Me._feedbackPanel.Controls.Add(Me._feedbackLabel)
            Me._feedbackPanel.Dock = System.Windows.Forms.DockStyle.Top
            Me._feedbackPanel.Location = New System.Drawing.Point(0, 112)
            Me._feedbackPanel.Name = "_feedbackPanel"
            Me._feedbackPanel.Padding = New System.Windows.Forms.Padding(24, 4, 24, 8)
            Me._feedbackPanel.Size = New System.Drawing.Size(952, 56)
            Me._feedbackPanel.TabIndex = 1
            '
            '_feedbackLabel
            '
            Me._feedbackLabel.BackColor = System.Drawing.Color.FromArgb(239, 231, 223)
            Me._feedbackLabel.Dock = System.Windows.Forms.DockStyle.Fill
            Me._feedbackLabel.Font = New System.Drawing.Font("Segoe UI", 9.5!, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point)
            Me._feedbackLabel.ForeColor = System.Drawing.Color.FromArgb(92, 78, 67)
            Me._feedbackLabel.Location = New System.Drawing.Point(24, 4)
            Me._feedbackLabel.Name = "_feedbackLabel"
            Me._feedbackLabel.Padding = New System.Windows.Forms.Padding(12, 0, 12, 0)
            Me._feedbackLabel.Size = New System.Drawing.Size(904, 44)
            Me._feedbackLabel.TabIndex = 0
            Me._feedbackLabel.Text = "Status"
            Me._feedbackLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft
            '
            '_headerPanel
            '
            Me._headerPanel.BackColor = System.Drawing.Color.FromArgb(250, 244, 236)
            Me._headerPanel.Controls.Add(Me._balanceCard)
            Me._headerPanel.Controls.Add(Me._subtitleLabel)
            Me._headerPanel.Controls.Add(Me._titleLabel)
            Me._headerPanel.Dock = System.Windows.Forms.DockStyle.Top
            Me._headerPanel.Location = New System.Drawing.Point(0, 0)
            Me._headerPanel.Name = "_headerPanel"
            Me._headerPanel.Size = New System.Drawing.Size(952, 112)
            Me._headerPanel.TabIndex = 0
            '
            '_balanceCard
            '
            Me._balanceCard.Anchor = CType((System.Windows.Forms.AnchorStyles.Top Or System.Windows.Forms.AnchorStyles.Right), System.Windows.Forms.AnchorStyles)
            Me._balanceCard.BackColor = System.Drawing.Color.FromArgb(255, 253, 249)
            Me._balanceCard.Controls.Add(Me._balanceCaptionLabel)
            Me._balanceCard.Controls.Add(Me._balanceValueLabel)
            Me._balanceCard.Controls.Add(Me._updatedLabel)
            Me._balanceCard.Controls.Add(Me._refreshButton)
            Me._balanceCard.Location = New System.Drawing.Point(588, 16)
            Me._balanceCard.Name = "_balanceCard"
            Me._balanceCard.Size = New System.Drawing.Size(340, 88)
            Me._balanceCard.TabIndex = 2
            '
            '_balanceCaptionLabel
            '
            Me._balanceCaptionLabel.AutoSize = True
            Me._balanceCaptionLabel.Font = New System.Drawing.Font("Segoe UI", 8.5!, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point)
            Me._balanceCaptionLabel.ForeColor = System.Drawing.Color.FromArgb(110, 86, 71)
            Me._balanceCaptionLabel.Location = New System.Drawing.Point(14, 10)
            Me._balanceCaptionLabel.Name = "_balanceCaptionLabel"
            Me._balanceCaptionLabel.Size = New System.Drawing.Size(64, 15)
            Me._balanceCaptionLabel.TabIndex = 0
            Me._balanceCaptionLabel.Text = "Saldo poin"
            '
            '_balanceValueLabel
            '
            Me._balanceValueLabel.AutoEllipsis = True
            Me._balanceValueLabel.Font = New System.Drawing.Font("Segoe UI", 16.0!, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point)
            Me._balanceValueLabel.ForeColor = System.Drawing.Color.FromArgb(59, 38, 28)
            Me._balanceValueLabel.Location = New System.Drawing.Point(14, 26)
            Me._balanceValueLabel.Name = "_balanceValueLabel"
            Me._balanceValueLabel.Size = New System.Drawing.Size(176, 32)
            Me._balanceValueLabel.TabIndex = 1
            Me._balanceValueLabel.Text = "-"
            Me._balanceValueLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft
            '
            '_updatedLabel
            '
            Me._updatedLabel.AutoEllipsis = True
            Me._updatedLabel.Font = New System.Drawing.Font("Segoe UI", 8.5!, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point)
            Me._updatedLabel.ForeColor = System.Drawing.Color.FromArgb(110, 86, 71)
            Me._updatedLabel.Location = New System.Drawing.Point(14, 62)
            Me._updatedLabel.Name = "_updatedLabel"
            Me._updatedLabel.Size = New System.Drawing.Size(312, 18)
            Me._updatedLabel.TabIndex = 2
            Me._updatedLabel.Text = "Belum diperbarui"
            '
            '_refreshButton
            '
            Me._refreshButton.Location = New System.Drawing.Point(198, 14)
            Me._refreshButton.MinimumSize = New System.Drawing.Size(124, 36)
            Me._refreshButton.Name = "_refreshButton"
            Me._refreshButton.Size = New System.Drawing.Size(128, 36)
            Me._refreshButton.TabIndex = 3
            Me._refreshButton.Text = "Muat Ulang"
            Me._refreshButton.UseVisualStyleBackColor = False
            '
            '_subtitleLabel
            '
            Me._subtitleLabel.AutoSize = True
            Me._subtitleLabel.Font = New System.Drawing.Font("Segoe UI", 9.5!, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point)
            Me._subtitleLabel.ForeColor = System.Drawing.Color.FromArgb(110, 86, 71)
            Me._subtitleLabel.Location = New System.Drawing.Point(24, 52)
            Me._subtitleLabel.MaximumSize = New System.Drawing.Size(340, 0)
            Me._subtitleLabel.Name = "_subtitleLabel"
            Me._subtitleLabel.Size = New System.Drawing.Size(316, 34)
            Me._subtitleLabel.TabIndex = 1
            Me._subtitleLabel.Text = "Saldo, katalog reward, dan riwayat poin dihitung dari ledger akun Anda."
            '
            '_titleLabel
            '
            Me._titleLabel.AutoSize = True
            Me._titleLabel.Font = New System.Drawing.Font("Segoe UI", 16.0!, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point)
            Me._titleLabel.ForeColor = System.Drawing.Color.FromArgb(59, 38, 28)
            Me._titleLabel.Location = New System.Drawing.Point(24, 16)
            Me._titleLabel.Name = "_titleLabel"
            Me._titleLabel.Size = New System.Drawing.Size(205, 30)
            Me._titleLabel.TabIndex = 0
            Me._titleLabel.Text = "Sweet Rewards Club"
            '
            'SweetRewardsControl
            '
            Me.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font
            Me.BackColor = System.Drawing.Color.FromArgb(250, 244, 236)
            Me.Controls.Add(Me._contentPanel)
            Me.Controls.Add(Me._tabPanel)
            Me.Controls.Add(Me._feedbackPanel)
            Me.Controls.Add(Me._headerPanel)
            Me.DoubleBuffered = True
            Me.MinimumSize = New System.Drawing.Size(776, 616)
            Me.Name = "SweetRewardsControl"
            Me.Size = New System.Drawing.Size(952, 696)
            Me._contentPanel.ResumeLayout(False)
            Me._historyPage.ResumeLayout(False)
            CType(Me._historyGrid, System.ComponentModel.ISupportInitialize).EndInit()
            Me._catalogPage.ResumeLayout(False)
            Me._catalogHost.ResumeLayout(False)
            Me._detailPanel.ResumeLayout(False)
            Me._detailFlow.ResumeLayout(False)
            Me._detailFlow.PerformLayout()
            Me._tabPanel.ResumeLayout(False)
            Me._feedbackPanel.ResumeLayout(False)
            Me._headerPanel.ResumeLayout(False)
            Me._headerPanel.PerformLayout()
            Me._balanceCard.ResumeLayout(False)
            Me._balanceCard.PerformLayout()
            Me.ResumeLayout(False)
        End Sub

        Friend WithEvents _headerPanel As System.Windows.Forms.Panel
        Friend WithEvents _titleLabel As System.Windows.Forms.Label
        Friend WithEvents _subtitleLabel As System.Windows.Forms.Label
        Friend WithEvents _balanceCard As System.Windows.Forms.Panel
        Friend WithEvents _balanceCaptionLabel As System.Windows.Forms.Label
        Friend WithEvents _balanceValueLabel As System.Windows.Forms.Label
        Friend WithEvents _updatedLabel As System.Windows.Forms.Label
        Friend WithEvents _refreshButton As System.Windows.Forms.Button
        Friend WithEvents _feedbackPanel As System.Windows.Forms.Panel
        Friend WithEvents _feedbackLabel As System.Windows.Forms.Label
        Friend WithEvents _tabPanel As System.Windows.Forms.Panel
        Friend WithEvents _catalogTabButton As System.Windows.Forms.Button
        Friend WithEvents _historyTabButton As System.Windows.Forms.Button
        Friend WithEvents _contentPanel As System.Windows.Forms.Panel
        Friend WithEvents _catalogPage As System.Windows.Forms.Panel
        Friend WithEvents _catalogHost As System.Windows.Forms.Panel
        Friend WithEvents _catalogFlow As System.Windows.Forms.FlowLayoutPanel
        Friend WithEvents _catalogMessageLabel As System.Windows.Forms.Label
        Friend WithEvents _detailPanel As System.Windows.Forms.Panel
        Friend WithEvents _detailFlow As System.Windows.Forms.FlowLayoutPanel
        Friend WithEvents _detailEmptyLabel As System.Windows.Forms.Label
        Friend WithEvents _detailStatusLabel As System.Windows.Forms.Label
        Friend WithEvents _detailTitleLabel As System.Windows.Forms.Label
        Friend WithEvents _detailDescriptionLabel As System.Windows.Forms.Label
        Friend WithEvents _detailDivider As System.Windows.Forms.Panel
        Friend WithEvents _detailCostLabel As System.Windows.Forms.Label
        Friend WithEvents _detailStockLabel As System.Windows.Forms.Label
        Friend WithEvents _detailBalanceLabel As System.Windows.Forms.Label
        Friend WithEvents _redeemButton As System.Windows.Forms.Button
        Friend WithEvents _redeemNoteLabel As System.Windows.Forms.Label
        Friend WithEvents _historyPage As System.Windows.Forms.Panel
        Friend WithEvents _historyGrid As System.Windows.Forms.DataGridView
        Friend WithEvents _historyMessageLabel As System.Windows.Forms.Label
        Friend WithEvents _colDate As System.Windows.Forms.DataGridViewTextBoxColumn
        Friend WithEvents _colType As System.Windows.Forms.DataGridViewTextBoxColumn
        Friend WithEvents _colDescription As System.Windows.Forms.DataGridViewTextBoxColumn
        Friend WithEvents _colDelta As System.Windows.Forms.DataGridViewTextBoxColumn
    End Class
End Namespace
