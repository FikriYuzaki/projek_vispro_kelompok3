using CuppaClub.Core;
using CuppaClub.Models;
using CuppaClub.Services;
using Xunit;

namespace CuppaClub.Tests;

public class FriendsOrderServiceTests
{
    private static UserProfile CreateUser(string id, string name, string role = "customer") =>
        new() { Id = id, DisplayName = name, Email = $"{name.ToLowerInvariant()}@cuppaclub.test", Role = role };

    [Fact]
    public async Task CreateJoinLockSubmitAndRejectLockedMutation_WorksWithInMemoryDataSource()
    {
        var host = CreateUser("host-1", "Nisa");
        var friend = CreateUser("member-2", "Habil");
        var outsider = CreateUser("outsider-3", "Raka");
        var currentUser = host;

        var dataSource = new FakeFriendsOrderDataSource(() => currentUser);
        var service = new FriendsOrderService(dataSource, () => currentUser);

        var created = await service.CreateRoomAsync("Ngopi Sore");
        Assert.Equal("open", created.Status);
        Assert.Equal(host.Id, created.HostUserId);
        Assert.False(string.IsNullOrWhiteSpace(created.RoomCode));

        // Locking or submitting empty room must be rejected cleanly.
        var emptyLockEx = await Assert.ThrowsAsync<FriendsOrderException>(() => service.LockRoomAsync(created.Id));
        Assert.Equal(FriendsOrderErrorKind.InvalidInput, emptyLockEx.ErrorKind);

        var submitOpenEx = await Assert.ThrowsAsync<FriendsOrderException>(() => service.SubmitRoomOrderAsync(created.Id));
        Assert.Equal(FriendsOrderErrorKind.InvalidInput, submitOpenEx.ErrorKind);

        // Friend joins via code and adds a customized drink with options.
        currentUser = friend;
        var joined = await service.JoinRoomByCodeAsync(created.RoomCode);
        Assert.Equal(created.Id, joined.RoomId);

        var item = new ConfiguredDrinkDraft
        {
            OwnerUserId = friend.Id,
            MenuItemId = "menu-1",
            ItemNameSnapshot = "Caramel Oat Latte",
            UnitBasePrice = 42000m,
            OptionsExtraPrice = 13000m,
            Quantity = 2,
            OptionsSnapshot = new List<DrinkOptionSnapshotItem>
            {
                new() { OptionGroup = "size", OptionId = "opt-1", OptionName = "Large", ExtraPrice = 5000m },
                new() { OptionGroup = "milk", OptionId = "opt-2", OptionName = "Oat Milk", ExtraPrice = 8000m }
            }
        };
        Assert.Equal(55000m, item.UnitTotal);
        Assert.Equal(110000m, item.LineTotal);
        await service.AddDraftToRoomAsync(created.Id, item);

        // Non-member cannot add item or submit room order.
        currentUser = outsider;
        var outsiderAddEx = await Assert.ThrowsAsync<FriendsOrderException>(() =>
            service.AddDraftToRoomAsync(created.Id, new ConfiguredDrinkDraft
            {
                OwnerUserId = outsider.Id,
                MenuItemId = "menu-1",
                ItemNameSnapshot = "Caramel Oat Latte",
                UnitBasePrice = 42000m,
                Quantity = 1
            }));
        Assert.Equal(FriendsOrderErrorKind.Unauthorized, outsiderAddEx.ErrorKind);

        // Non-host member cannot lock or submit room order.
        currentUser = friend;
        var nonHostLockEx = await Assert.ThrowsAsync<FriendsOrderException>(() => service.LockRoomAsync(created.Id));
        Assert.Equal(FriendsOrderErrorKind.Unauthorized, nonHostLockEx.ErrorKind);

        // Host locks room once >= 1 item exists.
        currentUser = host;
        var locked = await service.LockRoomAsync(created.Id);
        Assert.Equal("locked", locked.Status);

        // Joining or adding items after lock must fail.
        currentUser = outsider;
        var joinLockedEx = await Assert.ThrowsAsync<FriendsOrderException>(() => service.JoinRoomByCodeAsync(created.RoomCode));
        Assert.Equal(FriendsOrderErrorKind.RoomLocked, joinLockedEx.ErrorKind);

        currentUser = friend;
        var addAfterLockEx = await Assert.ThrowsAsync<FriendsOrderException>(() => service.AddDraftToRoomAsync(created.Id, item));
        Assert.Equal(FriendsOrderErrorKind.RoomLocked, addAfterLockEx.ErrorKind);

        // Host submits locked room -> submitted (and repeat call is idempotent).
        currentUser = host;
        var submitRes = await service.SubmitRoomOrderAsync(created.Id);
        Assert.Equal("submitted", submitRes.RoomStatus);
        Assert.Equal("Waiting", submitRes.OrderStatus);
        Assert.Equal(2, submitRes.ItemCount);
        Assert.Equal(110000m, submitRes.TotalAmount);
        Assert.False(submitRes.AlreadySubmitted);

        var repeatSubmitRes = await service.SubmitRoomOrderAsync(created.Id);
        Assert.True(repeatSubmitRes.AlreadySubmitted);
        Assert.Equal(submitRes.OrderId, repeatSubmitRes.OrderId);
    }

    [Fact]
    public void GroupTotal_UsesParentOrderTotalWhenDiscountPresent()
    {
        var snapshot = new RoomOverviewSnapshot
        {
            ParentOrder = new BrewOrder
            {
                Id = "ord-1",
                Subtotal = 100000m,
                DiscountAmount = 10000m,
                TotalAmount = 90000m
            }
        };
        snapshot.MemberSummaries.Add(new RoomMemberOrderSummary
        {
            MemberUserId = "u1",
            Items = new List<BrewOrderItem>
            {
                new() { Quantity = 2, LineTotal = 100000m }
            }
        });

        Assert.Equal(90000m, snapshot.GroupTotal);
    }

    [Fact]
    public void FeatureRegistry_CrossFeatureNavigation_FindsTargetsAndRaisesEvent()
    {
        var received = new List<string>();
        FeatureRegistry.NavigationRequestedEventHandler handler = featureId => received.Add(featureId);
        FeatureRegistry.NavigationRequested += handler;
        try
        {
            Assert.NotNull(FeatureRegistry.FindFeatureById(FeatureRegistry.FriendsOrderId));
            Assert.NotNull(FeatureRegistry.FindFeatureById(FeatureRegistry.BrewTrackerId));
            Assert.Null(FeatureRegistry.FindFeatureById("non-existent-feature"));

            FeatureRegistry.RequestNavigation(FeatureRegistry.FriendsOrderId);
            FeatureRegistry.RequestNavigation(" " + FeatureRegistry.BrewTrackerId + " ");
            FeatureRegistry.RequestNavigation("");

            Assert.Equal(
                new[] { FeatureRegistry.FriendsOrderId, FeatureRegistry.BrewTrackerId },
                received);
        }
        finally
        {
            FeatureRegistry.NavigationRequested -= handler;
        }
    }

    [Theory]
    [InlineData("PGRST202 Could not find the function public.submit_room_order", FriendsOrderErrorKind.RpcNotDeployed, "submit_room_order")]
    [InlineData("PGRST202 Could not find the function public.join_room_by_code", FriendsOrderErrorKind.RpcNotDeployed, "join_room_by_code")]
    [InlineData("forbidden_host_or_staff_only", FriendsOrderErrorKind.Unauthorized, "submit_room_order")]
    [InlineData("invalid_room_status_transition", FriendsOrderErrorKind.InvalidInput, "Transisi status")]
    [InlineData("room_must_be_locked", FriendsOrderErrorKind.InvalidInput, "Kunci room")]
    [InlineData("empty_room_order", FriendsOrderErrorKind.InvalidInput, "minimal 1")]
    public void MapException_DistinguishesSubmitAndJoinRpcErrors(
        string serverError,
        FriendsOrderErrorKind expectedKind,
        string expectedSubstring)
    {
        var mapped = FriendsOrderService.MapException(new InvalidOperationException(serverError), "fallback");
        Assert.Equal(expectedKind, mapped.ErrorKind);
        Assert.Contains(expectedSubstring, mapped.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task SubmitRoomOrder_AuthorizesOnlyHostOrStaff_NeverDuplicatesOrder_AndEmitsStaffRealtimeOnlyAfterSubmit()
    {
        var host = CreateUser("host-1", "Nisa");
        var friend = CreateUser("member-2", "Habil");
        var staff = CreateUser("staff-1", "Nita", role: "staff");
        var outsider = CreateUser("outsider-3", "Raka");
        var currentUser = host;

        var staffRealtimeEvents = new List<string>();
        var dataSource = new FakeFriendsOrderDataSource(
            () => currentUser,
            onStaffVisibleOrderEvent: orderId => staffRealtimeEvents.Add(orderId));
        var service = new FriendsOrderService(dataSource, () => currentUser);

        var created = await service.CreateRoomAsync("Ngopi Realtime");
        currentUser = friend;
        await service.JoinRoomByCodeAsync(created.RoomCode);

        var draft = new ConfiguredDrinkDraft
        {
            OwnerUserId = friend.Id,
            MenuItemId = "menu-1",
            ItemNameSnapshot = "Caramel Oat Latte",
            UnitBasePrice = 34000m,
            Quantity = 1
        };
        await service.AddDraftToRoomAsync(created.Id, draft);

        // Room is still open: Staff realtime receives NOTHING and Staff queue stays empty.
        Assert.Empty(staffRealtimeEvents);
        Assert.Empty(dataSource.GetStaffVisibleOrders());

        // Host locks room: Staff queue and Staff realtime STILL stay empty.
        currentUser = host;
        await service.LockRoomAsync(created.Id);
        Assert.Empty(staffRealtimeEvents);
        Assert.Empty(dataSource.GetStaffVisibleOrders());

        // Non-host member and outsider cannot submit.
        currentUser = friend;
        var memberSubmitEx = await Assert.ThrowsAsync<FriendsOrderException>(() => service.SubmitRoomOrderAsync(created.Id));
        Assert.Equal(FriendsOrderErrorKind.Unauthorized, memberSubmitEx.ErrorKind);

        currentUser = outsider;
        var outsiderSubmitEx = await Assert.ThrowsAsync<FriendsOrderException>(() => service.SubmitRoomOrderAsync(created.Id));
        Assert.Equal(FriendsOrderErrorKind.Unauthorized, outsiderSubmitEx.ErrorKind);

        // Authorized Staff or Host submits -> exactly 1 order becomes visible and Staff Realtime fires once.
        currentUser = staff;
        var firstSubmit = await service.SubmitRoomOrderAsync(created.Id);
        Assert.False(firstSubmit.AlreadySubmitted);
        Assert.Equal("submitted", firstSubmit.RoomStatus);
        Assert.Single(staffRealtimeEvents);
        Assert.Single(dataSource.GetStaffVisibleOrders());
        Assert.Equal(1, dataSource.TotalOrderCountForRoom(created.Id));

        // Repeat submit by host is idempotent and does NOT create duplicate order or duplicate event.
        currentUser = host;
        var secondSubmit = await service.SubmitRoomOrderAsync(created.Id);
        Assert.True(secondSubmit.AlreadySubmitted);
        Assert.Equal(firstSubmit.OrderId, secondSubmit.OrderId);
        Assert.Single(staffRealtimeEvents);
        Assert.Equal(1, dataSource.TotalOrderCountForRoom(created.Id));
    }

    private sealed class FakeFriendsOrderDataSource : IFriendsOrderDataSource
    {
        private readonly Func<UserProfile> _userProvider;
        private readonly Action<string>? _onStaffVisibleOrderEvent;
        private readonly List<OrderRoom> _rooms = new();
        private readonly List<RoomMember> _members = new();
        private readonly List<BrewOrder> _orders = new();
        private readonly List<BrewOrderItem> _items = new();
        private int _seq = 1;

        public FakeFriendsOrderDataSource(
            Func<UserProfile> userProvider,
            Action<string>? onStaffVisibleOrderEvent = null)
        {
            _userProvider = userProvider;
            _onStaffVisibleOrderEvent = onStaffVisibleOrderEvent;
        }

        public List<BrewOrder> GetStaffVisibleOrders()
        {
            var statuses = _rooms.ToDictionary(r => r.Id, r => r.Status, StringComparer.OrdinalIgnoreCase);
            return BrewTrackerService.FilterOrdersForStaffQueue(_orders, statuses);
        }

        public int TotalOrderCountForRoom(string roomId) =>
            _orders.Count(o => string.Equals(o.RoomId, roomId, StringComparison.OrdinalIgnoreCase));

        public bool IsConfigured => true;

        public Task<List<RoomMember>> GetMembershipsByUserAsync(string userId) =>
            Task.FromResult(_members.Where(m => m.UserId == userId).ToList());

        public Task<List<OrderRoom>> GetRoomsByHostAsync(string hostUserId) =>
            Task.FromResult(_rooms.Where(r => r.HostUserId == hostUserId).ToList());

        public Task<List<OrderRoom>> GetRoomsByIdsAsync(IEnumerable<string> roomIds)
        {
            var set = roomIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
            return Task.FromResult(_rooms.Where(r => set.Contains(r.Id)).ToList());
        }

        public Task<OrderRoom?> GetRoomByIdAsync(string roomId) =>
            Task.FromResult(_rooms.FirstOrDefault(r => r.Id == roomId));

        public Task<OrderRoom> InsertRoomAsync(OrderRoom room)
        {
            var created = new OrderRoom
            {
                Id = $"room-{_seq++}",
                RoomCode = room.RoomCode,
                Title = room.Title,
                HostUserId = room.HostUserId,
                Status = "open",
                CreatedAt = DateTimeOffset.UtcNow
            };
            _rooms.Add(created);
            _members.Add(new RoomMember
            {
                Id = $"mem-{_seq++}",
                RoomId = created.Id,
                UserId = created.HostUserId,
                DisplayName = "Host",
                JoinedAt = DateTimeOffset.UtcNow
            });
            return Task.FromResult(created);
        }

        public Task<JoinRoomResult> JoinRoomByCodeRpcAsync(string normalizedCode)
        {
            var room = _rooms.FirstOrDefault(r => string.Equals(r.RoomCode, normalizedCode, StringComparison.OrdinalIgnoreCase));
            if (room is null)
                throw new FriendsOrderException(FriendsOrderErrorKind.InvalidRoomCode, "Invalid or unavailable room code");
            if (!room.IsOpen)
                throw new FriendsOrderException(FriendsOrderErrorKind.RoomLocked, "Room is locked");

            var caller = _userProvider();
            if (!_members.Any(m => m.RoomId == room.Id && m.UserId == caller.Id))
            {
                _members.Add(new RoomMember
                {
                    Id = $"mem-{_seq++}",
                    RoomId = room.Id,
                    UserId = caller.Id,
                    DisplayName = caller.DisplayName,
                    JoinedAt = DateTimeOffset.UtcNow
                });
            }

            return Task.FromResult(new JoinRoomResult
            {
                RoomId = room.Id,
                Title = room.Title,
                Status = room.Status,
                JoinedAt = DateTimeOffset.UtcNow
            });
        }

        public Task<List<RoomMember>> GetRoomMembersAsync(string roomId) =>
            Task.FromResult(_members.Where(m => m.RoomId == roomId).ToList());

        public Task<BrewOrder?> GetParentOrderByRoomAsync(string roomId) =>
            Task.FromResult(_orders.FirstOrDefault(o => o.RoomId == roomId));

        public Task<BrewOrder> InsertParentOrderAsync(BrewOrder orderModel)
        {
            orderModel.Id = $"order-{_seq++}";
            _orders.Add(orderModel);
            return Task.FromResult(orderModel);
        }

        public Task<List<BrewOrderItem>> GetOrderItemsAsync(string orderId) =>
            Task.FromResult(_items.Where(i => i.OrderId == orderId).ToList());

        public Task<BrewOrderItem> InsertOrderItemAsync(BrewOrderItem item)
        {
            item.Id = $"item-{_seq++}";
            item.LineTotal = (item.UnitBasePrice + item.OptionsExtraPrice) * item.Quantity;
            _items.Add(item);

            var parentOrder = _orders.FirstOrDefault(o => o.Id == item.OrderId);
            if (parentOrder is not null)
            {
                var sub = _items.Where(i => i.OrderId == parentOrder.Id).Sum(i => i.LineTotal);
                parentOrder.Subtotal = sub;
                parentOrder.TotalAmount = Math.Max(0m, sub - parentOrder.DiscountAmount);
            }

            return Task.FromResult(item);
        }

        public Task<OrderRoom> LockRoomAsync(string roomId, DateTimeOffset lockedAtUtc)
        {
            var room = _rooms.First(r => r.Id == roomId);
            room.Status = "locked";
            room.LockedAt = lockedAtUtc;
            return Task.FromResult(room);
        }

        public Task<SubmitRoomOrderResult> SubmitRoomOrderRpcAsync(string roomId)
        {
            var room = _rooms.First(r => r.Id == roomId);
            var order = _orders.First(o => o.RoomId == roomId);
            var orderItems = _items.Where(i => i.OrderId == order.Id).ToList();
            var alreadySubmitted = room.IsSubmitted;
            if (!alreadySubmitted)
            {
                if (!room.IsLocked)
                    throw new FriendsOrderException(FriendsOrderErrorKind.InvalidInput, "room_must_be_locked");
                room.Status = "submitted";
                room.SubmittedAt = DateTimeOffset.UtcNow;
                _onStaffVisibleOrderEvent?.Invoke(order.Id);
            }

            return Task.FromResult(new SubmitRoomOrderResult
            {
                RoomId = room.Id,
                OrderId = order.Id,
                OrderNumber = order.OrderNumber,
                RoomStatus = room.Status,
                OrderStatus = order.Status,
                ItemCount = orderItems.Sum(i => i.Quantity),
                TotalAmount = order.TotalAmount,
                AlreadySubmitted = alreadySubmitted
            });
        }

        public Task<List<CuppaClub.Models.MenuItem>> GetAvailableMenuItemsAsync() =>
            Task.FromResult(new List<CuppaClub.Models.MenuItem>());

        public Task<FriendsRoomRealtimeSubscription> SubscribeRoomAsync(
            string roomId,
            string parentOrderId,
            Action<string> onChanged,
            Action<FriendsRoomRealtimeState, string> onStateChanged) =>
            throw new NotSupportedException();
    }
}
