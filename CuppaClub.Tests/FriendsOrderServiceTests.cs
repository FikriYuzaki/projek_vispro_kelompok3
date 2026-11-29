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
    [InlineData("PGRST202 Could not find the function public.delete_own_room_order_item", FriendsOrderErrorKind.RpcNotDeployed, "20261130010000")]
    [InlineData("forbidden_host_or_staff_only", FriendsOrderErrorKind.Unauthorized, "submit_room_order")]
    [InlineData("forbidden_not_item_owner", FriendsOrderErrorKind.Unauthorized, "anggota lain")]
    [InlineData("forbidden_host_only", FriendsOrderErrorKind.Unauthorized, "pemilik room")]
    [InlineData("room_not_open", FriendsOrderErrorKind.RoomLocked, "tidak berstatus Open")]
    [InlineData("room_order_not_completed", FriendsOrderErrorKind.InvalidInput, "Completed")]
    [InlineData("room_has_related_orders", FriendsOrderErrorKind.InvalidInput, "tidak kosong")]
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

    [Fact]
    public async Task DeleteOwnOrderItem_RestrictsOwnershipAndStatus_AndRecalculatesSubtotalsAndGroupTotal()
    {
        var host = CreateUser("host-1", "Nisa");
        var friend = CreateUser("member-2", "Habil");
        var currentUser = host;

        var dataSource = new FakeFriendsOrderDataSource(() => currentUser);
        var service = new FriendsOrderService(dataSource, () => currentUser);

        var room = await service.CreateRoomAsync("Hapus Item Test");
        var hostItem = await service.AddDraftToRoomAsync(room.Id, new ConfiguredDrinkDraft
        {
            OwnerUserId = host.Id,
            MenuItemId = "menu-1",
            ItemNameSnapshot = "Caramel Oat Latte",
            UnitBasePrice = 40000m,
            Quantity = 1
        });

        currentUser = friend;
        await service.JoinRoomByCodeAsync(room.RoomCode);
        var friendItem = await service.AddDraftToRoomAsync(room.Id, new ConfiguredDrinkDraft
        {
            OwnerUserId = friend.Id,
            MenuItemId = "menu-2",
            ItemNameSnapshot = "Matcha Latte",
            UnitBasePrice = 35000m,
            Quantity = 2
        });

        var overviewBefore = await service.GetRoomOverviewAsync(room.Id);
        Assert.Equal(110000m, overviewBefore.GroupTotal);
        Assert.True(overviewBefore.CanDeleteOrderItem(friendItem, friend.Id));
        Assert.False(overviewBefore.CanDeleteOrderItem(hostItem, friend.Id));

        // Member cannot delete host's item.
        var foreignDelEx = await Assert.ThrowsAsync<FriendsOrderException>(() =>
            service.DeleteOwnOrderItemAsync(room.Id, hostItem));
        Assert.Equal(FriendsOrderErrorKind.Unauthorized, foreignDelEx.ErrorKind);

        // Host cannot delete member's item.
        currentUser = host;
        var hostDelMemberEx = await Assert.ThrowsAsync<FriendsOrderException>(() =>
            service.DeleteOwnOrderItemAsync(room.Id, friendItem));
        Assert.Equal(FriendsOrderErrorKind.Unauthorized, hostDelMemberEx.ErrorKind);

        // Member deletes own item while open -> subtotals & group total recalculate cleanly.
        currentUser = friend;
        var deleted = await service.DeleteOwnOrderItemAsync(room.Id, friendItem);
        Assert.Equal(friendItem.Id, deleted.DeletedItemId);
        Assert.Equal(1, deleted.RemainingItemCount);
        Assert.Equal(40000m, deleted.OrderTotalAmount);

        var overviewAfter = await service.GetRoomOverviewAsync(room.Id);
        Assert.Equal(40000m, overviewAfter.GroupTotal);
        Assert.Equal(40000m, overviewAfter.MemberSummaries.First(s => s.MemberUserId == host.Id).Subtotal);
        Assert.Equal(0m, overviewAfter.MemberSummaries.First(s => s.MemberUserId == friend.Id).Subtotal);

        // Once host locks the room, host can no longer delete their own item.
        currentUser = host;
        await service.LockRoomAsync(room.Id);
        var overviewLocked = await service.GetRoomOverviewAsync(room.Id);
        Assert.False(overviewLocked.CanDeleteOrderItem(hostItem, host.Id));
        var lockedDelEx = await Assert.ThrowsAsync<FriendsOrderException>(() =>
            service.DeleteOwnOrderItemAsync(room.Id, hostItem));
        Assert.Equal(FriendsOrderErrorKind.RoomLocked, lockedDelEx.ErrorKind);
    }

    [Fact]
    public async Task DeleteOwnOrderItem_LastItemRecalculatesGroupTotalToZero_AndBlocksLockRoom()
    {
        var host = CreateUser("host-1", "Nisa");
        var currentUser = host;

        var dataSource = new FakeFriendsOrderDataSource(() => currentUser);
        var service = new FriendsOrderService(dataSource, () => currentUser);

        var room = await service.CreateRoomAsync("Hapus Item Terakhir");
        var onlyItem = await service.AddDraftToRoomAsync(room.Id, new ConfiguredDrinkDraft
        {
            OwnerUserId = host.Id,
            MenuItemId = "menu-1",
            ItemNameSnapshot = "Caramel Oat Latte",
            UnitBasePrice = 42000m,
            Quantity = 1
        });

        var deleted = await service.DeleteOwnOrderItemAsync(room.Id, onlyItem);
        Assert.Equal(onlyItem.Id, deleted.DeletedItemId);
        Assert.Equal(0, deleted.RemainingItemCount);
        Assert.Equal(0m, deleted.OrderSubtotal);
        Assert.Equal(0m, deleted.OrderTotalAmount);

        var overviewAfter = await service.GetRoomOverviewAsync(room.Id);
        Assert.Equal(0m, overviewAfter.GroupTotal);
        Assert.Equal(0, overviewAfter.TotalItemCount);

        var lockEx = await Assert.ThrowsAsync<FriendsOrderException>(() => service.LockRoomAsync(room.Id));
        Assert.Equal(FriendsOrderErrorKind.InvalidInput, lockEx.ErrorKind);
    }

    [Fact]
    public async Task RoomManagement_CancelArchiveAndDeleteEmpty_EnforcesRulesAndPreservesHistory()
    {
        var host = CreateUser("host-1", "Nisa");
        var friend = CreateUser("member-2", "Habil");
        var currentUser = host;

        var dataSource = new FakeFriendsOrderDataSource(() => currentUser);
        var service = new FriendsOrderService(dataSource, () => currentUser);

        // 1. Empty room created by host can be deleted permanently only while no order & no other member.
        var emptyRoom = await service.CreateRoomAsync("Empty Deletable");
        var emptyOverview = await service.GetRoomOverviewAsync(emptyRoom.Id);
        Assert.True(emptyOverview.CanDeleteEmptyRoom);
        Assert.True(emptyOverview.CanCancelRoom);
        Assert.False(emptyOverview.CanArchiveRoom);

        currentUser = friend;
        await service.JoinRoomByCodeAsync(emptyRoom.RoomCode);
        var nonHostDeleteEx = await Assert.ThrowsAsync<FriendsOrderException>(() => service.DeleteEmptyRoomAsync(emptyRoom.Id));
        Assert.Equal(FriendsOrderErrorKind.Unauthorized, nonHostDeleteEx.ErrorKind);

        currentUser = host;
        var hasMemberDeleteEx = await Assert.ThrowsAsync<FriendsOrderException>(() => service.DeleteEmptyRoomAsync(emptyRoom.Id));
        Assert.Equal(FriendsOrderErrorKind.InvalidInput, hasMemberDeleteEx.ErrorKind);

        var trulyEmptyRoom = await service.CreateRoomAsync("Truly Empty");
        var deleteEmptyRes = await service.DeleteEmptyRoomAsync(trulyEmptyRoom.Id);
        Assert.Equal(trulyEmptyRoom.Id, deleteEmptyRes.DeletedRoomId);
        Assert.DoesNotContain(await service.GetMyRoomsAsync(), r => r.Id == trulyEmptyRoom.Id);

        // 2. Open room with an order can be cancelled by host, preserves its order row, and CANNOT be permanently deleted.
        var cancelRoom = await service.CreateRoomAsync("Cancelable Room");
        await service.AddDraftToRoomAsync(cancelRoom.Id, new ConfiguredDrinkDraft
        {
            OwnerUserId = host.Id,
            MenuItemId = "menu-1",
            ItemNameSnapshot = "Caramel Oat Latte",
            UnitBasePrice = 42000m,
            Quantity = 1
        });
        currentUser = friend;
        var nonHostCancelEx = await Assert.ThrowsAsync<FriendsOrderException>(() => service.CancelRoomAsync(cancelRoom.Id));
        Assert.Equal(FriendsOrderErrorKind.Unauthorized, nonHostCancelEx.ErrorKind);

        currentUser = host;
        var cancelRes = await service.CancelRoomAsync(cancelRoom.Id);
        Assert.Equal("cancelled", cancelRes.Status);
        Assert.Equal(1, dataSource.TotalOrderCountForRoom(cancelRoom.Id));

        var deleteCancelledWithOrderEx = await Assert.ThrowsAsync<FriendsOrderException>(() => service.DeleteEmptyRoomAsync(cancelRoom.Id));
        Assert.Equal(FriendsOrderErrorKind.InvalidInput, deleteCancelledWithOrderEx.ErrorKind);

        // 3. Submitted room can only be archived after parent order reaches Completed, and archive filter hides it by default.
        var archivableRoom = await service.CreateRoomAsync("Archive Target");
        await service.AddDraftToRoomAsync(archivableRoom.Id, new ConfiguredDrinkDraft
        {
            OwnerUserId = host.Id,
            MenuItemId = "menu-1",
            ItemNameSnapshot = "Caramel Oat Latte",
            UnitBasePrice = 42000m,
            Quantity = 1
        });
        await service.LockRoomAsync(archivableRoom.Id);
        await service.SubmitRoomOrderAsync(archivableRoom.Id);

        var archiveBeforeCompletedEx = await Assert.ThrowsAsync<FriendsOrderException>(() => service.ArchiveRoomAsync(archivableRoom.Id));
        Assert.Equal(FriendsOrderErrorKind.InvalidInput, archiveBeforeCompletedEx.ErrorKind);

        dataSource.SetRoomOrderStatus(archivableRoom.Id, "Completed");
        var completedOverview = await service.GetRoomOverviewAsync(archivableRoom.Id);
        Assert.True(completedOverview.CanArchiveRoom);

        var archivedRes = await service.ArchiveRoomAsync(archivableRoom.Id);
        Assert.NotNull(archivedRes.ArchivedAt);
        Assert.False(archivedRes.AlreadyArchived);
        Assert.Equal(1, dataSource.TotalOrderCountForRoom(archivableRoom.Id));

        var repeatArchivedRes = await service.ArchiveRoomAsync(archivableRoom.Id);
        Assert.True(repeatArchivedRes.AlreadyArchived);
        Assert.Equal(archivedRes.ArchivedAt, repeatArchivedRes.ArchivedAt);

        var allMyRooms = await service.GetMyRoomsAsync();
        var activeOnly = FriendsOrderService.FilterRoomsForDisplay(allMyRooms, includeArchived: false);
        var withArchived = FriendsOrderService.FilterRoomsForDisplay(allMyRooms, includeArchived: true);
        Assert.DoesNotContain(activeOnly, r => r.Id == archivableRoom.Id);
        Assert.Contains(withArchived, r => r.Id == archivableRoom.Id);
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

        public void SetRoomOrderStatus(string roomId, string status)
        {
            var order = _orders.First(o => string.Equals(o.RoomId, roomId, StringComparison.OrdinalIgnoreCase));
            order.Status = status;
        }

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

        public Task<DeleteRoomOrderItemResult> DeleteOwnRoomOrderItemRpcAsync(string orderItemId)
        {
            var caller = _userProvider();
            var item = _items.First(i => i.Id == orderItemId);
            var order = _orders.First(o => o.Id == item.OrderId);
            var room = _rooms.First(r => r.Id == order.RoomId);

            if (!room.IsOpen)
                throw new FriendsOrderException(FriendsOrderErrorKind.RoomLocked, "room_not_open");
            if (!string.Equals(item.MemberUserId, caller.Id, StringComparison.OrdinalIgnoreCase))
                throw new FriendsOrderException(FriendsOrderErrorKind.Unauthorized, "forbidden_not_item_owner");

            _items.Remove(item);
            var orderItems = _items.Where(i => i.OrderId == order.Id).ToList();
            order.Subtotal = orderItems.Sum(i => i.LineTotal);
            order.TotalAmount = Math.Max(0m, order.Subtotal - order.DiscountAmount);

            return Task.FromResult(new DeleteRoomOrderItemResult
            {
                DeletedItemId = item.Id,
                OrderId = order.Id,
                RoomId = room.Id,
                RemainingItemCount = orderItems.Sum(i => i.Quantity),
                OrderSubtotal = order.Subtotal,
                OrderTotalAmount = order.TotalAmount
            });
        }

        public Task<CancelRoomResult> CancelRoomRpcAsync(string roomId)
        {
            var room = _rooms.First(r => r.Id == roomId);
            room.Status = "cancelled";
            var order = _orders.FirstOrDefault(o => o.RoomId == roomId);
            if (order is not null && order.PaymentStatus == "pending")
            {
                order.PaymentStatus = "cancelled";
            }

            return Task.FromResult(new CancelRoomResult
            {
                RoomId = room.Id,
                Status = room.Status,
                CancelledOrderId = order?.Id ?? string.Empty
            });
        }

        public Task<ArchiveRoomResult> ArchiveRoomRpcAsync(string roomId)
        {
            var room = _rooms.First(r => r.Id == roomId);
            var alreadyArchived = room.ArchivedAt.HasValue;
            if (!alreadyArchived)
            {
                room.ArchivedAt = DateTimeOffset.UtcNow;
            }

            return Task.FromResult(new ArchiveRoomResult
            {
                RoomId = room.Id,
                Status = room.Status,
                ArchivedAt = room.ArchivedAt,
                AlreadyArchived = alreadyArchived
            });
        }

        public Task<DeleteEmptyRoomResult> DeleteEmptyRoomRpcAsync(string roomId)
        {
            var room = _rooms.First(r => r.Id == roomId);
            _members.RemoveAll(m => m.RoomId == roomId);
            _rooms.Remove(room);
            return Task.FromResult(new DeleteEmptyRoomResult
            {
                DeletedRoomId = room.Id,
                RoomCode = room.RoomCode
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
