Option Strict On
Option Explicit On

Imports System.Net.Http
Imports System.Text.Json
Imports CuppaClub.Core
Imports CuppaClub.Models
Imports Supabase.Postgrest.Exceptions

Namespace Services
    Public Interface IPrivateOrderDataSource
        ReadOnly Property IsConfigured As Boolean
        Function CreatePrivateOrderRpcAsync(itemsJson As String, paymentMethod As String) As Task(Of PrivateOrderResult)
    End Interface

    Friend NotInheritable Class SupabasePrivateOrderDataSource
        Implements IPrivateOrderDataSource

        Private Shared ReadOnly RpcJsonOptions As New JsonSerializerOptions With {
            .PropertyNameCaseInsensitive = True
        }

        Public ReadOnly Property IsConfigured As Boolean Implements IPrivateOrderDataSource.IsConfigured
            Get
                Return SupabaseClientProvider.IsConfigured
            End Get
        End Property

        Public Async Function CreatePrivateOrderRpcAsync(itemsJson As String, paymentMethod As String) As Task(Of PrivateOrderResult) Implements IPrivateOrderDataSource.CreatePrivateOrderRpcAsync
            Dim client = Await SupabaseClientProvider.GetClientAsync().ConfigureAwait(False)
            Dim itemsElement As JsonElement
            Using doc = JsonDocument.Parse(itemsJson)
                itemsElement = doc.RootElement.Clone()
            End Using

            Dim parameters As New Dictionary(Of String, Object) From {
                {"p_items", itemsElement},
                {"p_payment_method", paymentMethod}
            }

            Dim response = Await client.Rpc("create_private_order", parameters).ConfigureAwait(False)
            Dim content = If(response?.Content, String.Empty).Trim()

            If String.IsNullOrWhiteSpace(content) OrElse content = "[]" OrElse content = "null" Then
                Throw New FriendsOrderException(FriendsOrderErrorKind.Unknown, "RPC create_private_order tidak mengembalikan hasil.")
            End If

            If content.StartsWith("[", StringComparison.Ordinal) Then
                Dim rows = JsonSerializer.Deserialize(Of List(Of PrivateOrderResult))(content, RpcJsonOptions)
                If rows IsNot Nothing AndAlso rows.Count > 0 AndAlso Not String.IsNullOrWhiteSpace(rows(0).OrderId) Then
                    Return rows(0)
                End If
            Else
                Dim singleRow = JsonSerializer.Deserialize(Of PrivateOrderResult)(content, RpcJsonOptions)
                If singleRow IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(singleRow.OrderId) Then
                    Return singleRow
                End If
            End If

            Throw New FriendsOrderException(FriendsOrderErrorKind.Unknown, "Respons RPC create_private_order tidak valid.")
        End Function
    End Class

    ''' <summary>
    ''' Submits solo customer orders into the shared public.orders / public.order_items pipeline.
    ''' </summary>
    Public NotInheritable Class PrivateOrderService
        Public Const MaxItemsPerCheckout As Integer = 50
        Private Shared ReadOnly AllowedPaymentMethods As String() = {"cashier_sim", "qris_sim", "transfer_sim"}

        Private ReadOnly _dataSource As IPrivateOrderDataSource
        Private ReadOnly _currentUserProvider As Func(Of UserProfile)

        Public Sub New()
            Me.New(New SupabasePrivateOrderDataSource(), Function() AppSession.CurrentUser)
        End Sub

        Public Sub New(dataSource As IPrivateOrderDataSource, Optional currentUserProvider As Func(Of UserProfile) = Nothing)
            If dataSource Is Nothing Then
                Throw New ArgumentNullException(NameOf(dataSource))
            End If
            _dataSource = dataSource
            _currentUserProvider = If(currentUserProvider, Function() AppSession.CurrentUser)
        End Sub

        Public ReadOnly Property IsConfigured As Boolean
            Get
                Return _dataSource.IsConfigured
            End Get
        End Property

        Public Shared Function NormalizePaymentMethod(rawMethod As String) As String
            Dim cleaned = If(rawMethod, String.Empty).Trim().ToLowerInvariant()
            If String.IsNullOrEmpty(cleaned) Then
                Return "cashier_sim"
            End If
            If Not AllowedPaymentMethods.Contains(cleaned, StringComparer.Ordinal) Then
                Throw New FriendsOrderException(
                    FriendsOrderErrorKind.InvalidInput,
                    "Metode pembayaran tidak valid. Pilih cashier_sim, qris_sim, atau transfer_sim.")
            End If
            Return cleaned
        End Function

        Public Async Function CreatePrivateOrderAsync(
            drafts As IEnumerable(Of ConfiguredDrinkDraft),
            Optional paymentMethod As String = "cashier_sim"
        ) As Task(Of PrivateOrderResult)
            If Not _dataSource.IsConfigured Then
                Throw New FriendsOrderException(
                    FriendsOrderErrorKind.Unconfigured,
                    "Koneksi Supabase belum diatur. Buka Koneksi Supabase untuk mengisi URL dan publishable/anon key.")
            End If

            Dim user = _currentUserProvider()
            If user Is Nothing OrElse String.IsNullOrWhiteSpace(user.Id) Then
                Throw New FriendsOrderException(
                    FriendsOrderErrorKind.Unauthenticated,
                    "Silakan masuk ke akun Anda terlebih dahulu sebelum membuat pesanan pribadi.")
            End If

            Dim draftList = If(drafts, Enumerable.Empty(Of ConfiguredDrinkDraft)()).Where(Function(d) d IsNot Nothing).ToList()
            If draftList.Count = 0 Then
                Throw New FriendsOrderException(
                    FriendsOrderErrorKind.InvalidInput,
                    "Belum ada item minuman untuk dipesan.")
            End If
            If draftList.Count > MaxItemsPerCheckout Then
                Throw New FriendsOrderException(
                    FriendsOrderErrorKind.InvalidInput,
                    $"Maksimal {MaxItemsPerCheckout} item dalam sekali checkout pribadi.")
            End If

            Dim normalizedMethod = NormalizePaymentMethod(paymentMethod)
            Dim wireItems As New List(Of Dictionary(Of String, Object))(draftList.Count)

            For Each draft In draftList
                Dim payload = RoomOrderItemPayload.FromConfiguredDrinkDraft(draft, user.Id)
                wireItems.Add(New Dictionary(Of String, Object) From {
                    {"menu_item_id", payload.MenuItemId},
                    {"quantity", payload.Quantity},
                    {"options_snapshot", payload.ToOptionsSnapshotJsonElement()},
                    {"notes", payload.Notes}
                })
            Next

            Dim itemsJson = JsonSerializer.Serialize(wireItems)

            Try
                Return Await _dataSource.CreatePrivateOrderRpcAsync(itemsJson, normalizedMethod).ConfigureAwait(False)
            Catch ex As FriendsOrderException
                Throw
            Catch ex As Exception
                Throw MapException(ex)
            End Try
        End Function

        Public Shared Function MapException(ex As Exception) As FriendsOrderException
            If TypeOf ex Is FriendsOrderException Then
                Return DirectCast(ex, FriendsOrderException)
            End If
            If TypeOf ex Is SupabaseNotConfiguredException Then
                Return New FriendsOrderException(FriendsOrderErrorKind.Unconfigured, ex.Message, ex)
            End If
            If TypeOf ex Is TaskCanceledException OrElse TypeOf ex Is TimeoutException Then
                Return New FriendsOrderException(
                    FriendsOrderErrorKind.NetworkError,
                    "Permintaan checkout pribadi timeout. Periksa koneksi internet lalu coba lagi.",
                    ex)
            End If
            If TypeOf ex Is HttpRequestException Then
                Return New FriendsOrderException(
                    FriendsOrderErrorKind.NetworkError,
                    "Gagal menghubungi server Supabase saat mengirim pesanan pribadi.",
                    ex)
            End If

            Dim raw = If(ex?.Message, String.Empty)
            Dim content = String.Empty
            If TypeOf ex Is PostgrestException Then
                content = If(DirectCast(ex, PostgrestException).Content, String.Empty)
            End If
            Dim combined = (raw & " " & content).Trim()

            If combined.IndexOf("create_private_order", StringComparison.OrdinalIgnoreCase) >= 0 AndAlso
               (combined.IndexOf("not found", StringComparison.OrdinalIgnoreCase) >= 0 OrElse
                combined.IndexOf("does not exist", StringComparison.OrdinalIgnoreCase) >= 0 OrElse
                combined.IndexOf("schema cache", StringComparison.OrdinalIgnoreCase) >= 0 OrElse
                combined.IndexOf("could not find the function", StringComparison.OrdinalIgnoreCase) >= 0 OrElse
                combined.IndexOf("PGRST202", StringComparison.OrdinalIgnoreCase) >= 0 OrElse
                combined.IndexOf("42883", StringComparison.OrdinalIgnoreCase) >= 0) Then
                Return New FriendsOrderException(
                    FriendsOrderErrorKind.RpcNotDeployed,
                    "RPC 'create_private_order' belum tersedia di server. Migrasi 20261130010000 belum diterapkan.",
                    ex)
            End If

            If combined.IndexOf("empty_private_order", StringComparison.OrdinalIgnoreCase) >= 0 OrElse
               combined.IndexOf("too_many_order_items", StringComparison.OrdinalIgnoreCase) >= 0 OrElse
               combined.IndexOf("invalid_payment_method", StringComparison.OrdinalIgnoreCase) >= 0 OrElse
               combined.IndexOf("invalid_menu_item_id", StringComparison.OrdinalIgnoreCase) >= 0 Then
                Return New FriendsOrderException(
                    FriendsOrderErrorKind.InvalidInput,
                    "Data pesanan pribadi tidak valid: " & raw,
                    ex)
            End If

            Return FriendsOrderService.MapException(ex, "Gagal mengirim pesanan pribadi ke server.")
        End Function
    End Class
End Namespace
