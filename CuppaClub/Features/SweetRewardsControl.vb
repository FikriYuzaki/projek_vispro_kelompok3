Option Strict On
Option Explicit On

Imports System.ComponentModel
Imports System.Globalization
Imports CuppaClub.Core
Imports CuppaClub.Models
Imports CuppaClub.Services

Namespace Features

    Public Class SweetRewardsControl

        Private Enum FeedbackKind
            Info
            Success
            Warning
            [Error]
        End Enum

        Private Enum RedeemBlock
            None
            NotAuthenticated
            Unavailable
            OutOfStock
            BalanceUnknown
            Insufficient
            Processing
        End Enum

        Private Shared ReadOnly IdCulture As CultureInfo = CultureInfo.GetCultureInfo("id-ID")

        Private ReadOnly _service As New RewardsService()
        Private ReadOnly _cards As New List(Of RewardCard)()

        Private _catalog As New List(Of RewardCatalogItem)()
        Private _history As New List(Of RewardTransaction)()
        Private _balance As Long?
        Private _lastUpdatedAt As DateTime?
        Private _selectedRewardId As String = String.Empty

        Private _catalogError As RewardsServiceException
        Private _accountError As RewardsServiceException
        Private _transientText As String = String.Empty
        Private _transientKind As FeedbackKind = FeedbackKind.Info

        Private _activeUserId As String = String.Empty
        Private _loadVersion As Integer
        Private _isLoading As Boolean
        Private _isRedeeming As Boolean
        Private _showingHistory As Boolean
        Private _pendingRequestId As Guid = Guid.Empty
        Private _pendingRewardId As String = String.Empty

        Private _runtimeInitialized As Boolean
        Private _cleanupDone As Boolean
        Private _isDisposed As Boolean

        Public Sub New()
            InitializeComponent()

            If LicenseManager.UsageMode = LicenseUsageMode.Designtime OrElse DesignMode Then
                Return
            End If

            _runtimeInitialized = True
            ApplyRuntimeTheme()

            AddHandler _refreshButton.Click, AddressOf RefreshButton_Click
            AddHandler _catalogTabButton.Click, AddressOf CatalogTabButton_Click
            AddHandler _historyTabButton.Click, AddressOf HistoryTabButton_Click
            AddHandler _redeemButton.Click, AddressOf RedeemButton_Click
            AddHandler _balanceCard.Paint, AddressOf Surface_Paint
            AddHandler _detailPanel.Paint, AddressOf Surface_Paint
            AddHandler _catalogFlow.SizeChanged, AddressOf CatalogFlow_SizeChanged
            AddHandler _detailFlow.SizeChanged, AddressOf DetailFlow_SizeChanged
            AddHandler AppSession.SessionChanged, AddressOf Session_Changed
            AddHandler SupabaseClientProvider.ConfigurationChanged, AddressOf Configuration_Changed
            AddHandler Me.Load, AddressOf Control_Load

            ShowPage(False)
            RenderAll()
        End Sub

        Private Sub ApplyRuntimeTheme()
            BackColor = AppTheme.CanvasCream
            AppTheme.StyleSecondaryButton(_refreshButton)
            _refreshButton.Padding = New Padding(10, 0, 10, 0)
            Dim refreshWidth = Math.Max(128, TextRenderer.MeasureText("Muat Ulang", _refreshButton.Font).Width + 32)
            _refreshButton.MinimumSize = New Size(refreshWidth, 36)
            _refreshButton.Width = refreshWidth
            _refreshButton.Left = _balanceCard.ClientSize.Width - refreshWidth - 14
            _balanceValueLabel.Width = Math.Max(120, _refreshButton.Left - _balanceValueLabel.Left - 8)
            AppTheme.StylePrimaryButton(_redeemButton)

            _historyGrid.ColumnHeadersDefaultCellStyle.BackColor = AppTheme.SidebarOat
            _historyGrid.ColumnHeadersDefaultCellStyle.ForeColor = AppTheme.TextPrimary
            _historyGrid.ColumnHeadersDefaultCellStyle.Font = AppTheme.FontBodyBold
            _historyGrid.ColumnHeadersDefaultCellStyle.SelectionBackColor = AppTheme.SidebarOat
            _historyGrid.ColumnHeadersDefaultCellStyle.SelectionForeColor = AppTheme.TextPrimary
            _historyGrid.ColumnHeadersDefaultCellStyle.Padding = New Padding(8, 0, 8, 0)
            _historyGrid.DefaultCellStyle.Padding = New Padding(8, 0, 8, 0)
            _colDelta.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight
            _colDelta.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleRight
        End Sub

        ' ===== lifecycle =====

        Private Async Sub Control_Load(sender As Object, e As EventArgs)
            If _isDisposed Then Return
            Await LoadAllAsync(False)
        End Sub

        Private Sub RunOnUi(action As Action)
            If _isDisposed OrElse Not IsHandleCreated Then Return
            Try
                If InvokeRequired Then
                    BeginInvoke(action)
                Else
                    action()
                End If
            Catch ex As ObjectDisposedException
            Catch ex As InvalidOperationException
            End Try
        End Sub

        Private Sub Session_Changed(sender As Object, e As EventArgs)
            RunOnUi(Async Sub()
                        If _isDisposed Then Return
                        _loadVersion += 1
                        ResetAccountState()
                        RenderAll()
                        Await LoadAllAsync(False)
                    End Sub)
        End Sub

        Private Sub Configuration_Changed(sender As Object, e As EventArgs)
            RunOnUi(Async Sub()
                        If _isDisposed Then Return
                        Await LoadAllAsync(False)
                    End Sub)
        End Sub

        ' Drops everything that belongs to the previous account so nothing leaks across logins.
        Private Sub ResetAccountState()
            _balance = Nothing
            _history = New List(Of RewardTransaction)()
            _lastUpdatedAt = Nothing
            _selectedRewardId = String.Empty
            _accountError = Nothing
            _transientText = String.Empty
            _pendingRequestId = Guid.Empty
            _pendingRewardId = String.Empty
            _isRedeeming = False
            _activeUserId = If(AppSession.CurrentUser IsNot Nothing, AppSession.CurrentUser.Id, String.Empty)
        End Sub

        Private Async Function LoadAllAsync(keepMessage As Boolean) As Task
            If _isDisposed Then Return

            _loadVersion += 1
            Dim version = _loadVersion
            Dim userId = If(AppSession.CurrentUser IsNot Nothing, AppSession.CurrentUser.Id, String.Empty)

            If Not String.Equals(userId, _activeUserId, StringComparison.OrdinalIgnoreCase) Then
                ResetAccountState()
            End If
            _activeUserId = userId
            If Not keepMessage Then
                _transientText = String.Empty
            End If
            _catalogError = Nothing
            _accountError = Nothing

            If Not SupabaseClientProvider.IsConfigured Then
                _isLoading = False
                _catalog = New List(Of RewardCatalogItem)()
                _balance = Nothing
                _history = New List(Of RewardTransaction)()
                RenderAll()
                Return
            End If

            _isLoading = True
            RenderAll()

            Dim catalogTask = _service.GetCatalogAsync()
            Dim accountTask As Task(Of RewardsAccountSnapshot) = Nothing
            If userId.Length > 0 Then
                accountTask = _service.GetAccountAsync(userId)
            End If

            Dim newCatalog As List(Of RewardCatalogItem) = Nothing
            Dim newCatalogError As RewardsServiceException = Nothing
            Try
                newCatalog = Await catalogTask
            Catch ex As Exception
                newCatalogError = RewardsService.ToServiceException(ex)
            End Try

            Dim snapshot As RewardsAccountSnapshot = Nothing
            Dim newAccountError As RewardsServiceException = Nothing
            If accountTask IsNot Nothing Then
                Try
                    snapshot = Await accountTask
                Catch ex As Exception
                    newAccountError = RewardsService.ToServiceException(ex)
                End Try
            End If

            If _isDisposed OrElse version <> _loadVersion Then Return
            Dim currentUserId = If(AppSession.CurrentUser IsNot Nothing, AppSession.CurrentUser.Id, String.Empty)
            If Not String.Equals(currentUserId, userId, StringComparison.OrdinalIgnoreCase) Then Return

            _isLoading = False

            If newCatalogError Is Nothing Then
                _catalog = If(newCatalog, New List(Of RewardCatalogItem)())
                If _selectedRewardId.Length > 0 AndAlso Not _catalog.Any(Function(r) String.Equals(r.Id, _selectedRewardId, StringComparison.OrdinalIgnoreCase)) Then
                    _selectedRewardId = String.Empty
                End If
            Else
                If Not keepMessage OrElse _catalog.Count = 0 Then
                    _catalog = New List(Of RewardCatalogItem)()
                    _selectedRewardId = String.Empty
                End If
                _catalogError = newCatalogError
            End If

            If userId.Length = 0 Then
                _balance = Nothing
                _history = New List(Of RewardTransaction)()
            ElseIf newAccountError Is Nothing AndAlso snapshot IsNot Nothing AndAlso
                   String.Equals(snapshot.UserId, userId, StringComparison.OrdinalIgnoreCase) Then
                _balance = snapshot.Balance
                _history = snapshot.History
                _lastUpdatedAt = DateTime.Now
            Else
                If Not keepMessage OrElse Not _balance.HasValue Then
                    _balance = Nothing
                    _history = New List(Of RewardTransaction)()
                End If
                _accountError = If(newAccountError, New RewardsServiceException(RewardsFailureKind.Unknown, "Data akun tidak dapat dimuat."))
            End If

            RenderAll()
        End Function

        ' ===== rendering =====

        Private Sub RenderAll()
            If _isDisposed Then Return
            RenderBalance()
            RenderCatalog()
            RenderHistory()
            RenderDetail()
            RenderFeedback()
            UpdateTopButtons()
        End Sub

        Private Sub RenderBalance()
            If _balance.HasValue Then
                _balanceValueLabel.Text = _balance.Value.ToString("N0", IdCulture) & " poin"
            Else
                _balanceValueLabel.Text = "-"
            End If

            If _lastUpdatedAt.HasValue AndAlso _balance.HasValue Then
                _updatedLabel.Text = "Diperbarui terakhir: " & _lastUpdatedAt.Value.ToString("dd MMM yyyy HH:mm", IdCulture)
            ElseIf _isLoading Then
                _updatedLabel.Text = "Memuat saldo..."
            ElseIf Not AppSession.IsAuthenticated Then
                _updatedLabel.Text = "Masuk untuk melihat saldo"
            Else
                _updatedLabel.Text = "Saldo belum berhasil dimuat"
            End If
        End Sub

        Private Sub RenderCatalog()
            _catalogFlow.SuspendLayout()
            ClearCards()

            Dim message As String = String.Empty
            If _catalogError IsNot Nothing Then
                message = "Katalog reward tidak dapat dimuat." & Environment.NewLine & _catalogError.Message
            ElseIf _isLoading AndAlso _catalog.Count = 0 Then
                message = "Memuat katalog reward..."
            ElseIf Not SupabaseClientProvider.IsConfigured Then
                message = "Koneksi Supabase belum diatur. Buka Koneksi Supabase di panel kiri untuk mengisi URL dan key."
            ElseIf _catalog.Count = 0 Then
                message = "Katalog reward masih kosong. Reward akan muncul di sini setelah staf menambahkannya."
            End If

            If message.Length > 0 Then
                _catalogMessageLabel.Text = message
                _catalogMessageLabel.Visible = True
                _catalogFlow.Visible = False
            Else
                _catalogMessageLabel.Visible = False
                _catalogFlow.Visible = True
                For Each item In _catalog
                    Dim card As New RewardCard(item)
                    card.IsSelected = String.Equals(item.Id, _selectedRewardId, StringComparison.OrdinalIgnoreCase)
                    AddHandler card.Activated, AddressOf Card_Activated
                    _cards.Add(card)
                    _catalogFlow.Controls.Add(card)
                Next
                ResizeCards()
            End If

            _catalogFlow.ResumeLayout(True)
        End Sub

        Private Sub ClearCards()
            For Each card In _cards
                RemoveHandler card.Activated, AddressOf Card_Activated
                _catalogFlow.Controls.Remove(card)
                card.Dispose()
            Next
            _cards.Clear()
        End Sub

        Private Sub ResizeCards()
            Dim width = Math.Max(240, _catalogFlow.ClientSize.Width - 4)
            For Each card In _cards
                card.Width = width
            Next
        End Sub

        Private Sub RenderHistory()
            _historyGrid.Rows.Clear()

            Dim message As String = String.Empty
            If Not SupabaseClientProvider.IsConfigured Then
                message = "Koneksi Supabase belum diatur, riwayat poin belum dapat dimuat."
            ElseIf Not AppSession.IsAuthenticated Then
                message = "Belum masuk. Masuk ke akun pelanggan untuk melihat riwayat poin."
            ElseIf _accountError IsNot Nothing Then
                message = "Riwayat poin tidak dapat dimuat." & Environment.NewLine & _accountError.Message
            ElseIf _isLoading AndAlso _history.Count = 0 Then
                message = "Memuat riwayat poin..."
            ElseIf _history.Count = 0 Then
                message = "Belum ada transaksi poin pada akun ini."
            End If

            If message.Length > 0 Then
                _historyMessageLabel.Text = message
                _historyMessageLabel.Visible = True
                _historyGrid.Visible = False
                Return
            End If

            _historyMessageLabel.Visible = False
            _historyGrid.Visible = True
            For Each tx In _history
                Dim rowIndex = _historyGrid.Rows.Add(tx.DateLabel, tx.TypeLabel, If(String.IsNullOrWhiteSpace(tx.Description), "-", tx.Description), tx.DeltaLabel)
                Dim cell = _historyGrid.Rows(rowIndex).Cells(_colDelta.Index)
                cell.Style.ForeColor = If(tx.PointsDelta >= 0, AppTheme.SageText, AppTheme.ErrorText)
                cell.Style.Font = AppTheme.FontBodyBold
            Next
        End Sub

        Private Function GetSelectedReward() As RewardCatalogItem
            If _selectedRewardId.Length = 0 Then Return Nothing
            Return _catalog.FirstOrDefault(Function(r) String.Equals(r.Id, _selectedRewardId, StringComparison.OrdinalIgnoreCase))
        End Function

        Private Function GetBlock(item As RewardCatalogItem) As RedeemBlock
            If AppSession.CurrentUser Is Nothing OrElse String.IsNullOrWhiteSpace(AppSession.CurrentUser.Id) Then
                Return RedeemBlock.NotAuthenticated
            End If
            If item.Availability = RewardAvailability.Unavailable Then Return RedeemBlock.Unavailable
            If item.Availability = RewardAvailability.OutOfStock Then Return RedeemBlock.OutOfStock
            If Not _balance.HasValue Then Return RedeemBlock.BalanceUnknown
            If _balance.Value < item.PointsCost Then Return RedeemBlock.Insufficient
            If _isRedeeming Then Return RedeemBlock.Processing
            Return RedeemBlock.None
        End Function

        Private Sub RenderDetail()
            Dim item = GetSelectedReward()
            Dim hasItem = item IsNot Nothing

            _detailEmptyLabel.Visible = Not hasItem
            _detailStatusLabel.Visible = hasItem
            _detailTitleLabel.Visible = hasItem
            _detailDescriptionLabel.Visible = hasItem
            _detailDivider.Visible = hasItem
            _detailCostLabel.Visible = hasItem
            _detailBalanceLabel.Visible = hasItem
            _redeemButton.Visible = hasItem
            _redeemNoteLabel.Visible = hasItem

            If Not hasItem Then
                _detailStockLabel.Visible = False
                _redeemButton.Enabled = False
                Return
            End If

            Select Case item.Availability
                Case RewardAvailability.OutOfStock
                    AppTheme.ApplyStatusTag(_detailStatusLabel, item.AvailabilityLabel, AppTheme.ErrorTint, AppTheme.ErrorText)
                Case RewardAvailability.Unavailable
                    AppTheme.ApplyStatusTag(_detailStatusLabel, item.AvailabilityLabel, AppTheme.TaupeTint, AppTheme.TaupeText)
                Case Else
                    AppTheme.ApplyStatusTag(_detailStatusLabel, item.AvailabilityLabel, AppTheme.SageTint, AppTheme.SageText)
            End Select

            _detailTitleLabel.Text = item.Title
            _detailDescriptionLabel.Text = If(String.IsNullOrWhiteSpace(item.Description), "Reward ini belum memiliki deskripsi.", item.Description)
            _detailCostLabel.Text = "Biaya: " & item.CostLabel

            Dim stockText = item.StockLabel
            _detailStockLabel.Visible = stockText.Length > 0
            _detailStockLabel.Text = stockText

            Dim block = GetBlock(item)
            If AppSession.CurrentUser Is Nothing OrElse String.IsNullOrWhiteSpace(AppSession.CurrentUser.Id) Then
                _detailBalanceLabel.Text = "Masuk untuk melihat kecukupan saldo."
            ElseIf Not _balance.HasValue Then
                _detailBalanceLabel.Text = "Saldo belum dapat dimuat, kecukupan poin belum dapat dipastikan."
            Else
                Dim balance = _balance.Value
                If balance >= item.PointsCost Then
                    _detailBalanceLabel.Text = "Saldo mencukupi. Sisa setelah penukaran: " & (balance - item.PointsCost).ToString("N0", IdCulture) & " poin."
                Else
                    _detailBalanceLabel.Text = "Saldo kurang " & (item.PointsCost - balance).ToString("N0", IdCulture) & " poin."
                End If
            End If

            Dim canRedeem = RewardsService.RedeemBackendApproved AndAlso block = RedeemBlock.None AndAlso Not _isLoading
            _redeemButton.Enabled = canRedeem
            _redeemButton.Text = If(_isRedeeming, "Memproses penukaran...", "Tukar reward")

            If RewardsService.RedeemBackendApproved AndAlso block = RedeemBlock.None AndAlso Not _isLoading Then
                _redeemNoteLabel.BackColor = AppTheme.TaupeTint
                _redeemNoteLabel.ForeColor = AppTheme.TaupeText
            Else
                _redeemNoteLabel.BackColor = AppTheme.WarningTint
                _redeemNoteLabel.ForeColor = AppTheme.WarningText
            End If
            _redeemNoteLabel.Text = If(RewardsService.RedeemBackendApproved AndAlso _isLoading AndAlso block = RedeemBlock.None,
                                       "Memuat pembaruan data akun sebelum penukaran.",
                                       BuildRedeemNote(block))
            LayoutDetail()
        End Sub

        Private Shared Function BuildRedeemNote(block As RedeemBlock) As String
            Dim reason As String
            Select Case block
                Case RedeemBlock.NotAuthenticated
                    reason = "Masuk terlebih dahulu untuk menukar reward."
                Case RedeemBlock.Unavailable
                    reason = "Reward ini sedang tidak tersedia."
                Case RedeemBlock.OutOfStock
                    reason = "Stok reward ini sudah habis."
                Case RedeemBlock.Insufficient
                    reason = "Poin Anda belum cukup untuk reward ini."
                Case RedeemBlock.BalanceUnknown
                    reason = "Muat ulang saldo sebelum menukar."
                Case RedeemBlock.Processing
                    reason = "Penukaran sedang diproses server."
                Case Else
                    reason = String.Empty
            End Select

            If Not RewardsService.RedeemBackendApproved Then
                Dim note = RewardsService.RedeemUnavailableText & ". Fungsi server penukaran masih menunggu review dan persetujuan."
                Return If(reason.Length > 0, note & Environment.NewLine & reason, note)
            End If

            Return If(reason.Length > 0, reason, "Penukaran diproses di server dan akan tercatat di riwayat poin.")
        End Function

        Private Sub RenderFeedback()
            Dim text As String
            Dim kind As FeedbackKind = FeedbackKind.Info
            Dim item = GetSelectedReward()

            If _isRedeeming Then
                text = "Memproses: penukaran sedang dikirim ke server. Mohon tunggu, jangan tutup halaman ini."
            ElseIf _transientText.Length > 0 Then
                text = _transientText
                kind = _transientKind
            ElseIf Not SupabaseClientProvider.IsConfigured Then
                text = "Perhatian: koneksi Supabase belum diatur, data poin belum dapat dimuat."
                kind = FeedbackKind.Warning
            ElseIf _isLoading Then
                text = "Memuat: mengambil saldo, katalog, dan riwayat poin."
            ElseIf _accountError IsNot Nothing Then
                text = FeedbackForError(_accountError, "data poin akun")
                kind = FeedbackKind.Error
            ElseIf _catalogError IsNot Nothing Then
                text = FeedbackForError(_catalogError, "katalog reward")
                kind = FeedbackKind.Error
            ElseIf Not AppSession.IsAuthenticated Then
                text = "Perhatian: belum masuk. Katalog dapat dilihat, tetapi saldo, riwayat, dan penukaran memerlukan akun."
                kind = FeedbackKind.Warning
            ElseIf _catalog.Count = 0 Then
                text = "Info: katalog reward masih kosong."
            ElseIf item IsNot Nothing AndAlso GetBlock(item) = RedeemBlock.OutOfStock Then
                text = "Perhatian: stok " & item.Title & " habis."
                kind = FeedbackKind.Warning
            ElseIf item IsNot Nothing AndAlso GetBlock(item) = RedeemBlock.Insufficient Then
                text = "Perhatian: saldo tidak cukup untuk " & item.Title & ". Kekurangan " &
                       (item.PointsCost - _balance.GetValueOrDefault()).ToString("N0", IdCulture) & " poin."
                kind = FeedbackKind.Warning
            ElseIf _balance.GetValueOrDefault() = 0 AndAlso _history.Count = 0 Then
                text = "Info: akun ini belum mempunyai poin."
            Else
                text = "Siap: saldo dan riwayat berasal dari ledger akun Anda."
                kind = FeedbackKind.Success
            End If

            _feedbackLabel.Text = text
            Dim availWidth = Math.Max(160, _feedbackPanel.ClientSize.Width - _feedbackPanel.Padding.Horizontal)
            Dim textHeight = _feedbackLabel.GetPreferredSize(New Size(availWidth, 0)).Height
            _feedbackPanel.Height = Math.Max(56, textHeight + _feedbackPanel.Padding.Vertical + 12)
            Select Case kind
                Case FeedbackKind.Success
                    _feedbackLabel.BackColor = AppTheme.SageTint
                    _feedbackLabel.ForeColor = AppTheme.SageText
                Case FeedbackKind.Warning
                    _feedbackLabel.BackColor = AppTheme.WarningTint
                    _feedbackLabel.ForeColor = AppTheme.WarningText
                Case FeedbackKind.Error
                    _feedbackLabel.BackColor = AppTheme.ErrorTint
                    _feedbackLabel.ForeColor = AppTheme.ErrorText
                Case Else
                    _feedbackLabel.BackColor = AppTheme.TaupeTint
                    _feedbackLabel.ForeColor = AppTheme.TaupeText
            End Select
        End Sub

        Private Shared Function FeedbackForError(ex As RewardsServiceException, subject As String) As String
            Select Case ex.Kind
                Case RewardsFailureKind.Forbidden
                    Return "Akses ditolak: akun ini tidak memiliki hak akses untuk " & subject & "."
                Case RewardsFailureKind.NotAuthenticated
                    Return "Sesi tidak aktif: masuk kembali untuk memuat " & subject & "."
                Case RewardsFailureKind.Network
                    Return "Koneksi bermasalah: " & subject & " belum termuat. Tekan Muat Ulang untuk mencoba lagi."
                Case RewardsFailureKind.NotConfigured
                    Return "Perhatian: " & ex.Message
                Case Else
                    Return "Gagal memuat " & subject & ". Tekan Muat Ulang untuk mencoba lagi."
            End Select
        End Function

        Private Sub UpdateTopButtons()
            _refreshButton.Enabled = Not _isLoading AndAlso Not _isRedeeming
            _refreshButton.Text = If(_isLoading, "Memuat...", "Muat Ulang")

            If _showingHistory Then
                AppTheme.StyleSecondaryButton(_catalogTabButton)
                AppTheme.StylePrimaryButton(_historyTabButton)
            Else
                AppTheme.StylePrimaryButton(_catalogTabButton)
                AppTheme.StyleSecondaryButton(_historyTabButton)
            End If
        End Sub

        Private Sub ShowPage(history As Boolean)
            _showingHistory = history
            _catalogPage.Visible = Not history
            _historyPage.Visible = history
            UpdateTopButtons()
        End Sub

        ' ===== layout =====

        Private Sub CatalogFlow_SizeChanged(sender As Object, e As EventArgs)
            ResizeCards()
        End Sub

        Private Sub DetailFlow_SizeChanged(sender As Object, e As EventArgs)
            LayoutDetail()
        End Sub

        Private Sub LayoutDetail()
            Dim width = Math.Max(160, _detailFlow.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - 4)
            _detailStatusLabel.MaximumSize = New Size(width, 0)
            For Each lbl In {_detailTitleLabel, _detailDescriptionLabel, _detailCostLabel, _detailStockLabel, _detailBalanceLabel, _redeemNoteLabel}
                lbl.MaximumSize = New Size(width, 0)
            Next
            _detailEmptyLabel.Width = width
            _detailDivider.Width = width
            _redeemButton.Width = width
        End Sub

        Private Sub Surface_Paint(sender As Object, e As PaintEventArgs)
            Dim ctrl = DirectCast(sender, Control)
            Using pen As New Pen(AppTheme.DividerAlmond, 1.0F)
                e.Graphics.DrawRectangle(pen, 0, 0, ctrl.Width - 1, ctrl.Height - 1)
            End Using
        End Sub

        ' ===== interactions =====

        Private Async Sub RefreshButton_Click(sender As Object, e As EventArgs)
            Await LoadAllAsync(False)
        End Sub

        Private Sub CatalogTabButton_Click(sender As Object, e As EventArgs)
            ShowPage(False)
        End Sub

        Private Sub HistoryTabButton_Click(sender As Object, e As EventArgs)
            ShowPage(True)
        End Sub

        Private Sub Card_Activated(sender As Object, e As EventArgs)
            If _isRedeeming OrElse _isDisposed Then Return
            Dim card = TryCast(sender, RewardCard)
            If card Is Nothing Then Return

            _selectedRewardId = card.Reward.Id
            _transientText = String.Empty
            For Each other In _cards
                other.IsSelected = Object.ReferenceEquals(other, card)
            Next
            RenderDetail()
            RenderFeedback()
        End Sub

        Private Async Sub RedeemButton_Click(sender As Object, e As EventArgs)
            If Not RewardsService.RedeemBackendApproved OrElse _isRedeeming OrElse _isLoading OrElse _isDisposed Then Return

            Dim item = GetSelectedReward()
            If item Is Nothing OrElse GetBlock(item) <> RedeemBlock.None Then Return

            Dim remaining = _balance.GetValueOrDefault() - item.PointsCost
            Dim prompt = "Tukar """ & item.Title & """ seharga " & item.CostLabel & "?" & Environment.NewLine &
                         "Saldo setelah penukaran: " & remaining.ToString("N0", IdCulture) & " poin."
            Dim answer = MessageBox.Show(FindForm(), prompt, "Konfirmasi penukaran", MessageBoxButtons.YesNo,
                                         MessageBoxIcon.Question, MessageBoxDefaultButton.Button2)
            If answer <> DialogResult.Yes Then Return

            ' Modal dialog pumps the message loop; re-validate session and state before sending RPC.
            If _isDisposed OrElse _isRedeeming OrElse _isLoading Then Return
            Dim activeUser = AppSession.CurrentUser
            If activeUser Is Nothing OrElse Not String.Equals(activeUser.Id, _activeUserId, StringComparison.OrdinalIgnoreCase) Then Return
            item = GetSelectedReward()
            If item Is Nothing OrElse GetBlock(item) <> RedeemBlock.None Then Return

            If _pendingRequestId = Guid.Empty OrElse Not String.Equals(_pendingRewardId, item.Id, StringComparison.OrdinalIgnoreCase) Then
                _pendingRequestId = Guid.NewGuid()
                _pendingRewardId = item.Id
            End If

            Dim userId = _activeUserId
            Dim requestId = _pendingRequestId
            _isRedeeming = True
            _transientText = String.Empty
            RenderDetail()
            RenderFeedback()
            UpdateTopButtons()

            Dim outcome As RedeemOutcome = Nothing
            Dim failure As RewardsServiceException = Nothing
            Try
                outcome = Await _service.RedeemAsync(userId, item.Id, requestId)
            Catch ex As Exception
                failure = RewardsService.ToServiceException(ex)
            End Try

            If _isDisposed OrElse Not String.Equals(_activeUserId, userId, StringComparison.OrdinalIgnoreCase) Then Return
            _isRedeeming = False

            If failure Is Nothing AndAlso outcome IsNot Nothing Then
                _pendingRequestId = Guid.Empty
                _pendingRewardId = String.Empty
                _balance = outcome.BalanceAfter
                _lastUpdatedAt = DateTime.Now
                If item.StockQty.HasValue AndAlso Not outcome.AlreadyProcessed Then
                    item.StockQty = Math.Max(0, item.StockQty.Value - 1)
                End If
                _transientKind = FeedbackKind.Success
                Dim refTag = If(String.IsNullOrWhiteSpace(outcome.TransactionId), String.Empty,
                                " (Ref: " & outcome.TransactionId.Substring(0, Math.Min(8, outcome.TransactionId.Length)) & ")")
                If outcome.AlreadyProcessed Then
                    Dim title = If(outcome.RewardTitle.Length > 0, outcome.RewardTitle, item.Title)
                    _transientText = "Permintaan penukaran " & title & " sudah diproses sebelumnya. Saldo sekarang " &
                                     outcome.BalanceAfter.ToString("N0", IdCulture) & " poin." & refTag
                Else
                    _transientText = "Berhasil: " & If(outcome.RewardTitle.Length > 0, outcome.RewardTitle, item.Title) &
                                     " ditukar. Poin terpakai " & outcome.PointsSpent.ToString("N0", IdCulture) &
                                     ", saldo sekarang " & outcome.BalanceAfter.ToString("N0", IdCulture) & " poin." & refTag
                End If
            Else
                If failure IsNot Nothing AndAlso failure.IsDefinitive Then
                    _pendingRequestId = Guid.Empty
                    _pendingRewardId = String.Empty
                    _transientText = "Gagal: " & failure.Message
                Else
                    _transientText = "Gagal: hasil penukaran belum dapat dipastikan. Saldo dan riwayat dimuat ulang, periksa riwayat sebelum mencoba lagi."
                End If
                _transientKind = FeedbackKind.Error
            End If

            Await LoadAllAsync(True)
        End Sub

        ' ===== cleanup =====

        Private Sub CleanupRuntimeResources()
            If _cleanupDone Then Return
            _cleanupDone = True
            _isDisposed = True
            _loadVersion += 1

            If _runtimeInitialized Then
                RemoveHandler _refreshButton.Click, AddressOf RefreshButton_Click
                RemoveHandler _catalogTabButton.Click, AddressOf CatalogTabButton_Click
                RemoveHandler _historyTabButton.Click, AddressOf HistoryTabButton_Click
                RemoveHandler _redeemButton.Click, AddressOf RedeemButton_Click
                RemoveHandler _balanceCard.Paint, AddressOf Surface_Paint
                RemoveHandler _detailPanel.Paint, AddressOf Surface_Paint
                RemoveHandler _catalogFlow.SizeChanged, AddressOf CatalogFlow_SizeChanged
                RemoveHandler _detailFlow.SizeChanged, AddressOf DetailFlow_SizeChanged
                RemoveHandler AppSession.SessionChanged, AddressOf Session_Changed
                RemoveHandler SupabaseClientProvider.ConfigurationChanged, AddressOf Configuration_Changed
                RemoveHandler Me.Load, AddressOf Control_Load
                ClearCards()
                _runtimeInitialized = False
            End If
        End Sub

        ' ===== reward card =====

        Private NotInheritable Class RewardCard
            Inherits Panel

            Private ReadOnly _titleLabel As New Label()
            Private ReadOnly _costLabel As New Label()
            Private ReadOnly _descriptionLabel As New Label()
            Private ReadOnly _statusLabel As New Label()
            Private ReadOnly _stockLabel As New Label()
            Private _isSelected As Boolean

            Public Event Activated As EventHandler

            Public ReadOnly Property Reward As RewardCatalogItem

            <Browsable(False)>
            <DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)>
            Public Property IsSelected As Boolean
                Get
                    Return _isSelected
                End Get
                Set(value As Boolean)
                    If _isSelected <> value Then
                        _isSelected = value
                        Invalidate()
                    End If
                End Set
            End Property

            Public Sub New(reward As RewardCatalogItem)
                Me.Reward = reward
                SetStyle(ControlStyles.Selectable, True)
                DoubleBuffered = True
                TabStop = True
                Height = 104
                Margin = New Padding(0, 0, 0, 8)
                BackColor = AppTheme.SurfaceMilk
                Cursor = Cursors.Hand

                _titleLabel.Font = AppTheme.FontCardTitle
                _titleLabel.ForeColor = AppTheme.TextPrimary
                _titleLabel.AutoEllipsis = True
                _titleLabel.Text = reward.Title

                _costLabel.Font = AppTheme.FontCardTitle
                _costLabel.ForeColor = AppTheme.PrimaryMocha
                _costLabel.TextAlign = ContentAlignment.TopRight
                _costLabel.Text = reward.CostLabel

                _descriptionLabel.Font = AppTheme.FontBody
                _descriptionLabel.ForeColor = AppTheme.TextSecondary
                Dim desc = If(reward.Description, String.Empty).Trim()
                If desc.Length > 110 Then desc = desc.Substring(0, 107).TrimEnd() & "..."
                _descriptionLabel.Text = If(desc.Length > 0, desc, "Tanpa deskripsi.")

                Select Case reward.Availability
                    Case RewardAvailability.OutOfStock
                        AppTheme.ApplyStatusTag(_statusLabel, reward.AvailabilityLabel, AppTheme.ErrorTint, AppTheme.ErrorText)
                    Case RewardAvailability.Unavailable
                        AppTheme.ApplyStatusTag(_statusLabel, reward.AvailabilityLabel, AppTheme.TaupeTint, AppTheme.TaupeText)
                    Case Else
                        AppTheme.ApplyStatusTag(_statusLabel, reward.AvailabilityLabel, AppTheme.SageTint, AppTheme.SageText)
                End Select

                _stockLabel.Font = AppTheme.FontCaption
                _stockLabel.ForeColor = AppTheme.TextSecondary
                _stockLabel.AutoSize = True
                _stockLabel.Text = reward.StockLabel
                _stockLabel.Visible = reward.StockLabel.Length > 0

                For Each child In New Label() {_titleLabel, _costLabel, _descriptionLabel, _statusLabel, _stockLabel}
                    child.Cursor = Cursors.Hand
                    AddHandler child.Click, AddressOf Child_Click
                    Controls.Add(child)
                Next
                LayoutChildren()
            End Sub

            Private Sub Child_Click(sender As Object, e As EventArgs)
                Focus()
                RaiseEvent Activated(Me, EventArgs.Empty)
            End Sub

            Protected Overrides Sub OnClick(e As EventArgs)
                MyBase.OnClick(e)
                Focus()
                RaiseEvent Activated(Me, EventArgs.Empty)
            End Sub

            Protected Overrides Sub OnKeyDown(e As KeyEventArgs)
                MyBase.OnKeyDown(e)
                If e.KeyCode = Keys.Enter OrElse e.KeyCode = Keys.Space Then
                    e.Handled = True
                    RaiseEvent Activated(Me, EventArgs.Empty)
                End If
            End Sub

            Protected Overrides Sub OnGotFocus(e As EventArgs)
                MyBase.OnGotFocus(e)
                Invalidate()
            End Sub

            Protected Overrides Sub OnLostFocus(e As EventArgs)
                MyBase.OnLostFocus(e)
                Invalidate()
            End Sub

            Protected Overrides Sub OnResize(eventargs As EventArgs)
                MyBase.OnResize(eventargs)
                LayoutChildren()
            End Sub

            Private Sub LayoutChildren()
                Const pad As Integer = 14
                Const costWidth As Integer = 120
                _costLabel.SetBounds(Width - pad - costWidth, 10, costWidth, 22)
                _titleLabel.SetBounds(pad, 10, Math.Max(40, Width - pad * 2 - costWidth - 8), 22)
                _descriptionLabel.SetBounds(pad, 36, Math.Max(40, Width - pad * 2), 36)
                _statusLabel.MaximumSize = New Size(Math.Max(120, Width - pad * 2), 0)
                _statusLabel.Location = New Point(pad, 74)
                Dim statusSize = _statusLabel.PreferredSize
                If _stockLabel.Visible AndAlso (pad + statusSize.Width + 8 + _stockLabel.PreferredSize.Width > Width - pad) Then
                    _stockLabel.Location = New Point(pad, 74 + statusSize.Height + 4)
                    Height = Math.Max(104, _stockLabel.Bottom + 10)
                Else
                    _stockLabel.Location = New Point(pad + statusSize.Width + 8, 77)
                    Height = Math.Max(104, 74 + statusSize.Height + 10)
                End If
            End Sub

            Protected Overrides Sub OnPaint(e As PaintEventArgs)
                MyBase.OnPaint(e)
                If _isSelected Then
                    Using pen As New Pen(AppTheme.PrimaryMocha, 2.0F)
                        e.Graphics.DrawRectangle(pen, 1, 1, Width - 3, Height - 3)
                    End Using
                Else
                    Using pen As New Pen(If(Focused, AppTheme.FocusMocha, AppTheme.DividerAlmond), 1.0F)
                        e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1)
                    End Using
                End If
            End Sub
        End Class

    End Class

End Namespace
