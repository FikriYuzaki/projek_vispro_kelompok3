using CuppaClub.Services;
using Xunit;

namespace CuppaClub.Tests;

public class SweetRewardsPolicyAndLedgerTests
{
    [Theory]
    [InlineData(0, "paid_sim", "Completed", true, 0)]
    [InlineData(4999, "paid_sim", "Completed", true, 0)]
    [InlineData(5000, "paid_sim", "Completed", true, 1)]
    [InlineData(47500, "paid_sim", "Completed", true, 9)]
    [InlineData(100000, "paid_sim", "Completed", true, 20)]
    [InlineData(50000, "pending", "Completed", true, 0)]
    [InlineData(50000, "cancelled", "Completed", true, 0)]
    [InlineData(50000, "paid_sim", "Ready", true, 0)]
    [InlineData(50000, "paid_sim", "Waiting", true, 0)]
    [InlineData(50000, "paid_sim", "Completed", false, 0)]
    public void CalculateEarnPoints_Enforces5000RatioAndBothOrderConditions(
        decimal totalAfterDiscount,
        string paymentStatus,
        string orderStatus,
        bool hasCustomer,
        int expectedPoints)
    {
        Assert.Equal(5000m, SweetRewardsPolicy.EarnRupiahPerPoint);
        var pts = SweetRewardsPolicy.CalculateEarnPoints(totalAfterDiscount, paymentStatus, orderStatus, hasCustomer);
        Assert.Equal(expectedPoints, pts);
    }

    [Fact]
    public void EarnTriggerSimulation_SucceedsRegardlessOfUpdateOrderAndIsIdempotent()
    {
        var sim = new InMemoryRewardsLedgerSimulator();

        // Sequence 1: paid_sim first, then Completed.
        var ord1 = sim.CreateOrder("cust-1", totalAmount: 27500m);
        Assert.Equal(0, sim.ConfirmPaymentSim(ord1, "staff-1"));
        Assert.Equal(5, sim.CompleteOrder(ord1, "staff-1"));
        // Repeat update must NOT grant duplicate points.
        Assert.Equal(0, sim.CompleteOrder(ord1, "staff-1"));
        Assert.Equal(5, sim.GetBalance("cust-1"));

        // Sequence 2: Completed first, then paid_sim.
        var ord2 = sim.CreateOrder("cust-1", totalAmount: 15000m);
        Assert.Equal(0, sim.CompleteOrder(ord2, "staff-1"));
        Assert.Equal(3, sim.ConfirmPaymentSim(ord2, "staff-1"));
        // Repeat confirmation must NOT grant duplicate points.
        Assert.Equal(0, sim.ConfirmPaymentSim(ord2, "staff-1"));
        Assert.Equal(8, sim.GetBalance("cust-1"));
    }

    [Fact]
    public void Reversal_PreservesAppendOnlyHistory_IsIdempotent_AndBlocksNegativeRedeem()
    {
        var sim = new InMemoryRewardsLedgerSimulator();
        var rewardId = sim.AddReward("Voucher Diskon Rp10.000", pointsCost: 15, stockQty: 3, isAvailable: true);

        var ordId = sim.CreateOrder("cust-2", totalAmount: 100000m); // 20 pts
        sim.ConfirmPaymentSim(ordId, "staff-1");
        sim.CompleteOrder(ordId, "staff-1");
        var earnTx = sim.Transactions.Single(t => t.OrderId == ordId && t.TxType == "earn");
        Assert.Equal(20, earnTx.PointsDelta);

        // Redeem 15 points -> 5 remaining.
        var req1 = Guid.NewGuid();
        var redeem1 = sim.Redeem("cust-2", rewardId, req1);
        Assert.False(redeem1.AlreadyProcessed);
        Assert.Equal(5, redeem1.BalanceAfter);

        // Re-sending same requestId is idempotent.
        var redeemRetry = sim.Redeem("cust-2", rewardId, req1);
        Assert.True(redeemRetry.AlreadyProcessed);
        Assert.Equal(5, sim.GetBalance("cust-2"));

        // Legitimate admin reversal on earnTx creates -20 adjust row -> balance becomes -15.
        var rev1 = sim.ReverseEarn(earnTx.Id, "Refund disetujui kasir", "cashier_refund", "admin-1");
        Assert.False(rev1.AlreadyReversed);
        Assert.Equal(-15, sim.GetBalance("cust-2"));
        Assert.Equal("Refund disetujui kasir", rev1.Reason);
        Assert.Equal("cashier_refund", rev1.Source);
        Assert.Equal("admin-1", rev1.ActorUserId);
        Assert.Equal(earnTx.Id, rev1.SourceTransactionId);

        // Duplicate reversal is blocked/idempotent and original rows remain intact.
        var rev2 = sim.ReverseEarn(earnTx.Id, "Coba ganda", "cashier_refund", "admin-1");
        Assert.True(rev2.AlreadyReversed);
        Assert.Equal(-15, sim.GetBalance("cust-2"));
        Assert.Equal(3, sim.Transactions.Count(t => t.UserId == "cust-2")); // earn + redeem + 1 adjust

        // Redeem while balance is negative must fail cleanly.
        var ex = Assert.Throws<RewardsServiceException>(() => sim.Redeem("cust-2", rewardId, Guid.NewGuid()));
        Assert.Equal(RewardsFailureKind.InsufficientPoints, ex.Kind);
        Assert.Equal(RewardsFailureKind.InsufficientPoints,
            SweetRewardsPolicy.EvaluateRedeemEligibility(-15, 15, true, 2));
    }

    [Fact]
    public async Task ConcurrentRedeem_SerializesAccountAndStockWithoutNegativeOversell()
    {
        var sim = new InMemoryRewardsLedgerSimulator();
        var rewardLimited = sim.AddReward("Pastry Pilihan", pointsCost: 20, stockQty: 1, isAvailable: true);

        // Grant customer A 25 points (enough for 1 redeem only) and customer B 30 points.
        var ordA = sim.CreateOrder("cust-a", totalAmount: 125000m); // 25 pts
        sim.ConfirmPaymentSim(ordA, "staff-1");
        sim.CompleteOrder(ordA, "staff-1");

        var ordB = sim.CreateOrder("cust-b", totalAmount: 150000m); // 30 pts
        sim.ConfirmPaymentSim(ordB, "staff-1");
        sim.CompleteOrder(ordB, "staff-1");

        // Race two redeem calls for cust-a + one for cust-b against stockQty = 1.
        var tasks = new[]
        {
            Task.Run(() => TryRedeem(sim, "cust-a", rewardLimited, Guid.NewGuid())),
            Task.Run(() => TryRedeem(sim, "cust-a", rewardLimited, Guid.NewGuid())),
            Task.Run(() => TryRedeem(sim, "cust-b", rewardLimited, Guid.NewGuid()))
        };
        var results = await Task.WhenAll(tasks);

        Assert.Equal(1, results.Count(r => r.Success));
        Assert.Equal(2, results.Count(r => !r.Success));
        Assert.Equal(0, sim.GetRewardStock(rewardLimited));
        Assert.True(sim.GetBalance("cust-a") >= 0);
        Assert.True(sim.GetBalance("cust-b") >= 0);
    }

    [Theory]
    [InlineData("negative_balance", RewardsFailureKind.InsufficientPoints, true)]
    [InlineData("insufficient_points", RewardsFailureKind.InsufficientPoints, true)]
    [InlineData("out_of_stock", RewardsFailureKind.OutOfStock, true)]
    [InlineData("reward_unavailable", RewardsFailureKind.RewardUnavailable, true)]
    [InlineData("reward_not_found", RewardsFailureKind.RewardNotFound, true)]
    [InlineData("invalid_request", RewardsFailureKind.InvalidRequest, true)]
    [InlineData("not_authenticated", RewardsFailureKind.NotAuthenticated, true)]
    [InlineData("PGRST202 could not find the function", RewardsFailureKind.RedeemUnavailable, true)]
    public void RewardsService_ToServiceException_MapsAllRpcCodesAccurately(
        string serverError,
        RewardsFailureKind expectedKind,
        bool expectedDefinitive)
    {
        var ex = RewardsService.ToServiceException(new InvalidOperationException(serverError));
        Assert.Equal(expectedKind, ex.Kind);
        Assert.Equal(expectedDefinitive, ex.IsDefinitive);
    }

    private static (bool Success, RewardsFailureKind? FailureKind) TryRedeem(
        InMemoryRewardsLedgerSimulator sim,
        string userId,
        string rewardId,
        Guid requestId)
    {
        try
        {
            sim.Redeem(userId, rewardId, requestId);
            return (true, null);
        }
        catch (RewardsServiceException ex)
        {
            return (false, ex.Kind);
        }
    }

    private sealed class InMemoryRewardsLedgerSimulator
    {
        private readonly object _lock = new();
        private readonly Dictionary<string, SimOrder> _orders = new();
        private readonly Dictionary<string, SimReward> _rewards = new();
        public List<SimLedgerRow> Transactions { get; } = new();

        public string CreateOrder(string customerId, decimal totalAmount)
        {
            lock (_lock)
            {
                var id = Guid.NewGuid().ToString("N");
                _orders[id] = new SimOrder
                {
                    Id = id,
                    CustomerId = customerId,
                    TotalAmount = totalAmount,
                    PaymentStatus = "pending",
                    Status = "Waiting"
                };
                return id;
            }
        }

        public int ConfirmPaymentSim(string orderId, string actorId)
        {
            lock (_lock)
            {
                var order = _orders[orderId];
                order.PaymentStatus = "paid_sim";
                return TryAwardOrderPointsLocked(order, actorId);
            }
        }

        public int CompleteOrder(string orderId, string actorId)
        {
            lock (_lock)
            {
                var order = _orders[orderId];
                order.Status = "Completed";
                return TryAwardOrderPointsLocked(order, actorId);
            }
        }

        public string AddReward(string title, int pointsCost, int? stockQty, bool isAvailable)
        {
            lock (_lock)
            {
                var id = Guid.NewGuid().ToString("N");
                _rewards[id] = new SimReward
                {
                    Id = id,
                    Title = title,
                    PointsCost = pointsCost,
                    StockQty = stockQty,
                    IsAvailable = isAvailable
                };
                return id;
            }
        }

        public int? GetRewardStock(string rewardId)
        {
            lock (_lock) return _rewards[rewardId].StockQty;
        }

        public long GetBalance(string userId)
        {
            lock (_lock) return Transactions.Where(t => t.UserId == userId).Sum(t => (long)t.PointsDelta);
        }

        public (bool AlreadyProcessed, long BalanceAfter) Redeem(string userId, string rewardId, Guid requestId)
        {
            lock (_lock)
            {
                var existing = Transactions.FirstOrDefault(t => t.UserId == userId && t.RequestId == requestId);
                if (existing is not null)
                {
                    return (true, GetBalance(userId));
                }

                if (!_rewards.TryGetValue(rewardId, out var reward))
                    throw new RewardsServiceException(RewardsFailureKind.RewardNotFound, "reward_not_found");

                var balance = GetBalance(userId);
                var block = SweetRewardsPolicy.EvaluateRedeemEligibility(balance, reward.PointsCost, reward.IsAvailable, reward.StockQty);
                if (block.HasValue)
                    throw new RewardsServiceException(block.Value, block.Value.ToString());

                if (reward.StockQty.HasValue)
                    reward.StockQty -= 1;

                Transactions.Add(new SimLedgerRow
                {
                    Id = Guid.NewGuid().ToString("N"),
                    UserId = userId,
                    RewardId = rewardId,
                    TxType = "redeem",
                    PointsDelta = -reward.PointsCost,
                    RequestId = requestId,
                    ActorUserId = userId,
                    CreatedAt = DateTimeOffset.UtcNow
                });

                return (false, GetBalance(userId));
            }
        }

        public SimReversalResult ReverseEarn(string sourceTxId, string reason, string source, string adminActorId)
        {
            lock (_lock)
            {
                var src = Transactions.First(t => t.Id == sourceTxId);
                var existing = Transactions.FirstOrDefault(t =>
                    t.TxType == "adjust" &&
                    (t.SourceTransactionId == src.Id || (src.OrderId != null && t.OrderId == src.OrderId)));
                if (existing is not null)
                {
                    return new SimReversalResult(true, existing.SourceTransactionId!, existing.Reason, existing.Source, existing.ActorUserId);
                }

                var rev = new SimLedgerRow
                {
                    Id = Guid.NewGuid().ToString("N"),
                    UserId = src.UserId,
                    OrderId = src.OrderId,
                    TxType = "adjust",
                    PointsDelta = -src.PointsDelta,
                    SourceTransactionId = src.Id,
                    Reason = reason,
                    Source = source,
                    ActorUserId = adminActorId,
                    CreatedAt = DateTimeOffset.UtcNow
                };
                Transactions.Add(rev);
                return new SimReversalResult(false, src.Id, rev.Reason, rev.Source, rev.ActorUserId);
            }
        }

        private int TryAwardOrderPointsLocked(SimOrder order, string actorId)
        {
            var pts = SweetRewardsPolicy.CalculateEarnPoints(order.TotalAmount, order.PaymentStatus, order.Status, !string.IsNullOrEmpty(order.CustomerId));
            if (pts <= 0) return 0;

            if (Transactions.Any(t => t.OrderId == order.Id && t.TxType == "earn"))
                return 0;

            Transactions.Add(new SimLedgerRow
            {
                Id = Guid.NewGuid().ToString("N"),
                UserId = order.CustomerId,
                OrderId = order.Id,
                TxType = "earn",
                PointsDelta = pts,
                ActorUserId = actorId,
                CreatedAt = DateTimeOffset.UtcNow
            });
            return pts;
        }

        private sealed class SimOrder
        {
            public string Id = "";
            public string CustomerId = "";
            public decimal TotalAmount;
            public string PaymentStatus = "pending";
            public string Status = "Waiting";
        }

        private sealed class SimReward
        {
            public string Id = "";
            public string Title = "";
            public int PointsCost;
            public int? StockQty;
            public bool IsAvailable;
        }
    }

    public sealed class SimLedgerRow
    {
        public string Id { get; set; } = "";
        public string UserId { get; set; } = "";
        public string? OrderId { get; set; }
        public string? RewardId { get; set; }
        public string TxType { get; set; } = "";
        public int PointsDelta { get; set; }
        public Guid? RequestId { get; set; }
        public string? SourceTransactionId { get; set; }
        public string Reason { get; set; } = "";
        public string Source { get; set; } = "";
        public string ActorUserId { get; set; } = "";
        public DateTimeOffset CreatedAt { get; set; }
    }

    public sealed record SimReversalResult(bool AlreadyReversed, string SourceTransactionId, string Reason, string Source, string ActorUserId);
}
