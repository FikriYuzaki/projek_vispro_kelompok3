Option Strict On
Option Explicit On

Imports System.Globalization
Imports System.Net.Http
Imports System.Text.Json
Imports CuppaClub.Core
Imports CuppaClub.Models
Imports Supabase.Postgrest
Imports Supabase.Postgrest.Exceptions

Namespace Services
    Public Enum RewardsFailureKind
        Unknown
        NotConfigured
        NotAuthenticated
        Forbidden
        Network
        RedeemUnavailable
        RewardNotFound
        RewardUnavailable
        OutOfStock
        InsufficientPoints
        InvalidRequest
    End Enum

    Public NotInheritable Class RewardsServiceException
        Inherits Exception

        Public ReadOnly Property Kind As RewardsFailureKind

        Public Sub New(kind As RewardsFailureKind, message As String, Optional innerException As Exception = Nothing)
            MyBase.New(message, innerException)
            Me.Kind = kind
        End Sub

        ' Only errors where the server rejected the request definitively. For Network/Unknown the
        ' outcome of a redeem is uncertain, so the caller keeps its request id for a safe retry.
        Public ReadOnly Property IsDefinitive As Boolean
            Get
                Return Kind <> RewardsFailureKind.Network AndAlso Kind <> RewardsFailureKind.Unknown
            End Get
        End Property
    End Class

    Public NotInheritable Class RewardsAccountSnapshot
        Public Property UserId As String = String.Empty
        Public Property Balance As Long
        Public Property History As List(Of RewardTransaction) = New List(Of RewardTransaction)()
    End Class

    Public NotInheritable Class RedeemOutcome
        Public Property TransactionId As String = String.Empty
        Public Property RewardId As String = String.Empty
        Public Property RewardTitle As String = String.Empty
        Public Property PointsSpent As Integer
        Public Property BalanceAfter As Long
        Public Property AlreadyProcessed As Boolean
    End Class

    Public NotInheritable Class RewardsService
        ' Production migration 20261130030000_enable_sweet_rewards_redeem_rpc.sql has been applied and verified.
        Public Const RedeemBackendApproved As Boolean = True
        Public Const RedeemUnavailableText As String = "Penukaran belum tersedia"

        Private Const BalancePageSize As Integer = 1000
        Private Const HistoryLimit As Integer = 100

        Public Async Function GetCatalogAsync() As Task(Of List(Of RewardCatalogItem))
            Try
                Dim client = Await SupabaseClientProvider.GetClientAsync()
                Dim response = Await client.From(Of RewardCatalogItem)().
                    Filter("is_available", Constants.Operator.Equals, "true").
                    Order("points_cost", Constants.Ordering.Ascending).
                    Order("title", Constants.Ordering.Ascending).
                    Get()

                If response Is Nothing OrElse response.Models Is Nothing Then
                    Return New List(Of RewardCatalogItem)()
                End If
                Return response.Models
            Catch ex As Exception
                Throw ToServiceException(ex)
            End Try
        End Function

        ' Balance and history are always filtered by the signed-in user's id. RLS also lets staff read
        ' every row, so the explicit user_id filter is what keeps a staff account on its own ledger.
        Public Async Function GetAccountAsync(userId As String) As Task(Of RewardsAccountSnapshot)
            Try
                RequireSameUser(userId)
                Dim client = Await SupabaseClientProvider.GetClientAsync()
                RequireClientUser(client, userId)

                Dim balance = Await SumLedgerAsync(client, userId)
                Dim history = Await LoadHistoryAsync(client, userId)

                Return New RewardsAccountSnapshot With {
                    .UserId = userId,
                    .Balance = balance,
                    .History = history
                }
            Catch ex As Exception
                Throw ToServiceException(ex)
            End Try
        End Function

        Public Async Function RedeemAsync(userId As String, rewardId As String, requestId As Guid) As Task(Of RedeemOutcome)
            If Not RedeemBackendApproved Then
                Throw New RewardsServiceException(RewardsFailureKind.RedeemUnavailable, RedeemUnavailableText & ".")
            End If

            Try
                RequireSameUser(userId)
                Dim parsedRewardId As Guid
                If String.IsNullOrWhiteSpace(rewardId) OrElse
                   Not Guid.TryParse(rewardId.Trim(), parsedRewardId) OrElse
                   parsedRewardId = Guid.Empty OrElse
                   requestId = Guid.Empty Then
                    Throw New RewardsServiceException(RewardsFailureKind.InvalidRequest, "Permintaan penukaran tidak valid.")
                End If

                Dim client = Await SupabaseClientProvider.GetClientAsync()
                RequireClientUser(client, userId)

                Dim args As New Dictionary(Of String, Object) From {
                    {"p_reward_id", parsedRewardId.ToString("D")},
                    {"p_request_id", requestId.ToString("D")}
                }
                Dim response = Await client.Rpc("redeem_reward", args)
                Return ParseRedeemOutcome(If(response Is Nothing, Nothing, response.Content))
            Catch ex As Exception
                Throw ToServiceException(ex)
            End Try
        End Function

        Private Shared Async Function SumLedgerAsync(client As Supabase.Client, userId As String) As Task(Of Long)
            Dim total As Long = 0
            Dim offset As Integer = 0

            Do
                Dim response = Await client.From(Of RewardTransaction)().
                    Select("points_delta").
                    Filter("user_id", Constants.Operator.Equals, userId).
                    Order("created_at", Constants.Ordering.Ascending).
                    Order("id", Constants.Ordering.Ascending).
                    Range(offset, offset + BalancePageSize - 1).
                    Get()

                Dim rows = If(response Is Nothing OrElse response.Models Is Nothing,
                              New List(Of RewardTransaction)(),
                              response.Models)
                For Each row In rows
                    total += row.PointsDelta
                Next

                If rows.Count < BalancePageSize Then
                    Exit Do
                End If
                offset += BalancePageSize
            Loop

            Return total
        End Function

        Private Shared Async Function LoadHistoryAsync(client As Supabase.Client, userId As String) As Task(Of List(Of RewardTransaction))
            Dim response = Await client.From(Of RewardTransaction)().
                Filter("user_id", Constants.Operator.Equals, userId).
                Order("created_at", Constants.Ordering.Descending).
                Limit(HistoryLimit).
                Get()

            If response Is Nothing OrElse response.Models Is Nothing Then
                Return New List(Of RewardTransaction)()
            End If
            Return response.Models
        End Function

        Private Shared Sub RequireSameUser(userId As String)
            Dim current = AppSession.CurrentUser
            If current Is Nothing OrElse String.IsNullOrWhiteSpace(userId) OrElse
               Not String.Equals(current.Id, userId, StringComparison.OrdinalIgnoreCase) Then
                Throw New RewardsServiceException(RewardsFailureKind.NotAuthenticated, "Sesi tidak lagi sesuai dengan akun yang masuk. Silakan muat ulang.")
            End If
        End Sub

        Private Shared Sub RequireClientUser(client As Supabase.Client, userId As String)
            Dim authUser = If(client.Auth Is Nothing, Nothing, client.Auth.CurrentUser)
            If authUser Is Nothing OrElse String.IsNullOrWhiteSpace(authUser.Id) OrElse
               Not String.Equals(authUser.Id, userId, StringComparison.OrdinalIgnoreCase) Then
                Throw New RewardsServiceException(RewardsFailureKind.NotAuthenticated, "Sesi Supabase tidak aktif. Silakan masuk kembali.")
            End If
        End Sub

        Private Shared Function ParseRedeemOutcome(content As String) As RedeemOutcome
            If String.IsNullOrWhiteSpace(content) Then
                Throw New RewardsServiceException(RewardsFailureKind.Unknown, "Server tidak mengembalikan hasil penukaran.")
            End If

            Try
                Using doc = JsonDocument.Parse(content)
                    Dim row As JsonElement = doc.RootElement
                    If row.ValueKind = JsonValueKind.Array Then
                        If row.GetArrayLength() = 0 Then
                            Throw New RewardsServiceException(RewardsFailureKind.Unknown, "Server tidak mengembalikan hasil penukaran.")
                        End If
                        row = row(0)
                    End If

                    If row.ValueKind <> JsonValueKind.Object Then
                        Throw New RewardsServiceException(RewardsFailureKind.Unknown, "Format respons penukaran dari server tidak valid.")
                    End If

                    Dim outcome As New RedeemOutcome With {
                        .TransactionId = ReadString(row, "transaction_id"),
                        .RewardId = ReadString(row, "reward_id"),
                        .RewardTitle = ReadString(row, "reward_title"),
                        .PointsSpent = CInt(ReadLong(row, "points_spent")),
                        .BalanceAfter = ReadLong(row, "balance_after"),
                        .AlreadyProcessed = ReadBool(row, "already_processed")
                    }
                    If String.IsNullOrWhiteSpace(outcome.TransactionId) Then
                        Throw New RewardsServiceException(RewardsFailureKind.Unknown, "Server tidak mengembalikan ID transaksi penukaran.")
                    End If
                    Return outcome
                End Using
            Catch ex As JsonException
                Throw New RewardsServiceException(RewardsFailureKind.Unknown, "Respons penukaran dari server tidak dapat dibaca.", ex)
            End Try
        End Function

        Private Shared Function ReadString(row As JsonElement, name As String) As String
            Dim value As JsonElement
            If row.TryGetProperty(name, value) AndAlso value.ValueKind = JsonValueKind.String Then
                Return If(value.GetString(), String.Empty)
            End If
            Return String.Empty
        End Function

        Private Shared Function ReadLong(row As JsonElement, name As String) As Long
            Dim value As JsonElement
            If row.TryGetProperty(name, value) AndAlso value.ValueKind = JsonValueKind.Number Then
                Return value.GetInt64()
            End If
            Return 0
        End Function

        Private Shared Function ReadBool(row As JsonElement, name As String) As Boolean
            Dim value As JsonElement
            If row.TryGetProperty(name, value) Then
                Return value.ValueKind = JsonValueKind.True
            End If
            Return False
        End Function

        Public Shared Function ToServiceException(ex As Exception) As RewardsServiceException
            Dim already = TryCast(ex, RewardsServiceException)
            If already IsNot Nothing Then
                Return already
            End If

            If TypeOf ex Is SupabaseNotConfiguredException Then
                Return New RewardsServiceException(RewardsFailureKind.NotConfigured, ex.Message, ex)
            End If

            If TypeOf ex Is HttpRequestException OrElse TypeOf ex Is TaskCanceledException OrElse
               TypeOf ex Is TimeoutException OrElse TypeOf ex Is System.Net.Sockets.SocketException Then
                Return New RewardsServiceException(RewardsFailureKind.Network,
                    "Tidak dapat menghubungi server. Periksa koneksi internet lalu coba lagi.", ex)
            End If

            Dim text = If(ex?.Message, String.Empty)
            If ex IsNot Nothing AndAlso ex.InnerException IsNot Nothing Then
                text &= " " & If(ex.InnerException.Message, String.Empty)
            End If

            Dim pgEx = TryCast(ex, PostgrestException)
            If pgEx IsNot Nothing AndAlso Not String.IsNullOrWhiteSpace(pgEx.Content) Then
                text &= " " & pgEx.Content
            End If

            Dim mapped As RewardsFailureKind? = MapServerCode(text)
            If mapped.HasValue Then
                Dim msg = MessageFor(mapped.Value)
                If text.IndexOf("negative_balance", StringComparison.OrdinalIgnoreCase) >= 0 Then
                    msg = "Saldo poin Anda sedang negatif akibat reversal transaksi. Penukaran reward diblokir sampai saldo kembali mencukupi."
                End If
                Return New RewardsServiceException(mapped.Value, msg, ex)
            End If

            If pgEx IsNot Nothing Then
                If pgEx.StatusCode = 401 Then
                    Return New RewardsServiceException(RewardsFailureKind.NotAuthenticated, MessageFor(RewardsFailureKind.NotAuthenticated), ex)
                End If
                If pgEx.StatusCode = 403 Then
                    Return New RewardsServiceException(RewardsFailureKind.Forbidden, MessageFor(RewardsFailureKind.Forbidden), ex)
                End If
            End If

            Return New RewardsServiceException(RewardsFailureKind.Unknown,
                "Terjadi kesalahan saat memproses data reward. Coba lagi beberapa saat.", ex)
        End Function

        Private Shared Function MapServerCode(text As String) As RewardsFailureKind?
            Dim lower = If(text, String.Empty).ToLowerInvariant()

            If lower.Contains("negative_balance") OrElse lower.Contains("insufficient_points") Then Return RewardsFailureKind.InsufficientPoints
            If lower.Contains("out_of_stock") Then Return RewardsFailureKind.OutOfStock
            If lower.Contains("reward_unavailable") Then Return RewardsFailureKind.RewardUnavailable
            If lower.Contains("reward_not_found") Then Return RewardsFailureKind.RewardNotFound
            If lower.Contains("invalid_request") OrElse lower.Contains("22p02") Then Return RewardsFailureKind.InvalidRequest
            If lower.Contains("not_authenticated") OrElse lower.Contains("jwt expired") OrElse
               lower.Contains("invalid jwt") OrElse lower.Contains("pgrst301") Then
                Return RewardsFailureKind.NotAuthenticated
            End If
            If lower.Contains("permission denied") OrElse lower.Contains("42501") OrElse
               lower.Contains("row-level security") OrElse lower.Contains("not allowed") Then
                Return RewardsFailureKind.Forbidden
            End If
            If lower.Contains("could not find the function") OrElse lower.Contains("pgrst202") OrElse lower.Contains("42883") Then
                Return RewardsFailureKind.RedeemUnavailable
            End If

            Return Nothing
        End Function

        Private Shared Function MessageFor(kind As RewardsFailureKind) As String
            Select Case kind
                Case RewardsFailureKind.InsufficientPoints
                    Return "Saldo poin tidak cukup untuk menukar reward ini."
                Case RewardsFailureKind.OutOfStock
                    Return "Stok reward ini sudah habis."
                Case RewardsFailureKind.RewardUnavailable
                    Return "Reward ini sedang tidak tersedia."
                Case RewardsFailureKind.RewardNotFound
                    Return "Reward tidak ditemukan. Muat ulang katalog."
                Case RewardsFailureKind.InvalidRequest
                    Return "Permintaan penukaran tidak valid."
                Case RewardsFailureKind.NotAuthenticated
                    Return "Sesi berakhir atau belum masuk. Silakan masuk kembali."
                Case RewardsFailureKind.Forbidden
                    Return "Akun ini tidak memiliki hak akses untuk data tersebut."
                Case RewardsFailureKind.RedeemUnavailable
                    Return RedeemUnavailableText & ": fungsi server belum tersedia."
                Case Else
                    Return "Terjadi kesalahan. Coba lagi."
            End Select
        End Function
    End Class
End Namespace
