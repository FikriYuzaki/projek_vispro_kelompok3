Option Strict On
Option Explicit On

Imports System.Globalization
Imports System.Text.Json.Serialization
Imports Supabase.Postgrest.Attributes
Imports Supabase.Postgrest.Models

Namespace Models
    <Table("reward_transactions")>
    Public Class RewardTransaction
        Inherits BaseModel

        <PrimaryKey("id", False)>
        <JsonPropertyName("id")>
        <JsonIgnore(Condition:=JsonIgnoreCondition.WhenWritingNull)>
        Public Property Id As String = String.Empty

        <Column("user_id")>
        <JsonPropertyName("user_id")>
        Public Property UserId As String = String.Empty

        <Column("order_id")>
        <JsonPropertyName("order_id")>
        Public Property OrderId As String = String.Empty

        <Column("reward_id")>
        <JsonPropertyName("reward_id")>
        Public Property RewardId As String = String.Empty

        <Column("tx_type")>
        <JsonPropertyName("tx_type")>
        Public Property TxType As String = String.Empty

        <Column("points_delta")>
        <JsonPropertyName("points_delta")>
        Public Property PointsDelta As Integer

        <Column("description")>
        <JsonPropertyName("description")>
        Public Property Description As String = String.Empty

        <Column("created_at", JsonIgnoreCondition.WhenWritingNull, True, True)>
        <JsonPropertyName("created_at")>
        <JsonIgnore(Condition:=JsonIgnoreCondition.WhenWritingNull)>
        Public Property CreatedAt As DateTimeOffset?

        <JsonIgnore>
        Public ReadOnly Property TypeLabel As String
            Get
                Select Case If(TxType, String.Empty).Trim().ToLowerInvariant()
                    Case "earn"
                        Return "Poin masuk"
                    Case "redeem"
                        Return "Penukaran"
                    Case "adjust"
                        Return "Penyesuaian"
                    Case Else
                        Return "Transaksi"
                End Select
            End Get
        End Property

        <JsonIgnore>
        Public ReadOnly Property DeltaLabel As String
            Get
                Return FormatDelta(PointsDelta)
            End Get
        End Property

        <JsonIgnore>
        Public ReadOnly Property DateLabel As String
            Get
                If Not CreatedAt.HasValue Then
                    Return "-"
                End If
                Return CreatedAt.Value.ToLocalTime().ToString("dd MMM yyyy HH:mm", CultureInfo.GetCultureInfo("id-ID"))
            End Get
        End Property

        Public Shared Function FormatDelta(delta As Long) As String
            Dim magnitude = Math.Abs(delta).ToString("N0", CultureInfo.GetCultureInfo("id-ID"))
            If delta > 0 Then
                Return "+" & magnitude & " poin"
            End If
            If delta < 0 Then
                Return "-" & magnitude & " poin"
            End If
            Return "0 poin"
        End Function
    End Class
End Namespace
