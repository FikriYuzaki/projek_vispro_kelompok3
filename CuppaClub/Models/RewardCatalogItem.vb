Option Strict On
Option Explicit On

Imports System.Globalization
Imports System.Text.Json.Serialization
Imports Supabase.Postgrest.Attributes
Imports Supabase.Postgrest.Models

Namespace Models
    Public Enum RewardAvailability
        Available
        OutOfStock
        Unavailable
    End Enum

    <Table("reward_catalog")>
    Public Class RewardCatalogItem
        Inherits BaseModel

        <PrimaryKey("id", False)>
        <JsonPropertyName("id")>
        <JsonIgnore(Condition:=JsonIgnoreCondition.WhenWritingNull)>
        Public Property Id As String = String.Empty

        <Column("title")>
        <JsonPropertyName("title")>
        Public Property Title As String = String.Empty

        <Column("description")>
        <JsonPropertyName("description")>
        Public Property Description As String = String.Empty

        <Column("points_cost")>
        <JsonPropertyName("points_cost")>
        Public Property PointsCost As Integer

        <Column("is_available")>
        <JsonPropertyName("is_available")>
        Public Property IsAvailable As Boolean = True

        <Column("stock_qty")>
        <JsonPropertyName("stock_qty")>
        Public Property StockQty As Integer?

        <Column("created_at", JsonIgnoreCondition.WhenWritingNull, True, True)>
        <JsonPropertyName("created_at")>
        <JsonIgnore(Condition:=JsonIgnoreCondition.WhenWritingNull)>
        Public Property CreatedAt As DateTimeOffset?

        <Column("updated_at", JsonIgnoreCondition.WhenWritingNull, True, True)>
        <JsonPropertyName("updated_at")>
        <JsonIgnore(Condition:=JsonIgnoreCondition.WhenWritingNull)>
        Public Property UpdatedAt As DateTimeOffset?

        <JsonIgnore>
        Public ReadOnly Property Availability As RewardAvailability
            Get
                If Not IsAvailable Then
                    Return RewardAvailability.Unavailable
                End If
                If StockQty.HasValue AndAlso StockQty.Value <= 0 Then
                    Return RewardAvailability.OutOfStock
                End If
                Return RewardAvailability.Available
            End Get
        End Property

        <JsonIgnore>
        Public ReadOnly Property AvailabilityLabel As String
            Get
                Select Case Availability
                    Case RewardAvailability.OutOfStock
                        Return "Stok habis"
                    Case RewardAvailability.Unavailable
                        Return "Tidak tersedia"
                    Case Else
                        Return "Tersedia"
                End Select
            End Get
        End Property

        <JsonIgnore>
        Public ReadOnly Property CostLabel As String
            Get
                Return PointsCost.ToString("N0", CultureInfo.GetCultureInfo("id-ID")) & " poin"
            End Get
        End Property

        ' Nothing when the catalog row does not track stock, so the UI can omit the line.
        <JsonIgnore>
        Public ReadOnly Property StockLabel As String
            Get
                If Not StockQty.HasValue Then
                    Return String.Empty
                End If
                Return "Stok: " & StockQty.Value.ToString("N0", CultureInfo.GetCultureInfo("id-ID"))
            End Get
        End Property
    End Class
End Namespace
