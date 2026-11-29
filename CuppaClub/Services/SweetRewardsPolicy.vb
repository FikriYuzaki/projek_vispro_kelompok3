Option Strict On
Option Explicit On

Namespace Services
    Public NotInheritable Class SweetRewardsPolicy
        Public Const EarnRupiahPerPoint As Decimal = 5000D
        Public Const EarnPaymentStatusRequired As String = "paid_sim"
        Public Const EarnOrderStatusRequired As String = "Completed"

        Private Sub New()
        End Sub

        Public Shared Function CalculateEarnPoints(
            totalAmount As Decimal,
            paymentStatus As String,
            orderStatus As String,
            hasCustomer As Boolean
        ) As Integer
            If Not hasCustomer Then Return 0
            If totalAmount <= 0D Then Return 0
            If Not String.Equals(If(paymentStatus, String.Empty).Trim(), EarnPaymentStatusRequired, StringComparison.OrdinalIgnoreCase) Then
                Return 0
            End If
            If Not String.Equals(If(orderStatus, String.Empty).Trim(), EarnOrderStatusRequired, StringComparison.OrdinalIgnoreCase) Then
                Return 0
            End If

            Return CInt(Math.Floor(totalAmount / EarnRupiahPerPoint))
        End Function

        Public Shared Function EvaluateRedeemEligibility(
            currentBalance As Long,
            pointsCost As Integer,
            isAvailable As Boolean,
            stockQty As Integer?
        ) As RewardsFailureKind?
            If Not isAvailable Then
                Return RewardsFailureKind.RewardUnavailable
            End If
            If stockQty.HasValue AndAlso stockQty.Value <= 0 Then
                Return RewardsFailureKind.OutOfStock
            End If
            If pointsCost <= 0 Then
                Return RewardsFailureKind.InvalidRequest
            End If
            If currentBalance < 0L Then
                Return RewardsFailureKind.InsufficientPoints
            End If
            If currentBalance < CLng(pointsCost) Then
                Return RewardsFailureKind.InsufficientPoints
            End If

            Return Nothing
        End Function
    End Class
End Namespace
