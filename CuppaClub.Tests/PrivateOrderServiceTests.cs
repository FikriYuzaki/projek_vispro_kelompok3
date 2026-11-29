using System.Text.Json;
using CuppaClub.Core;
using CuppaClub.Models;
using CuppaClub.Services;
using Xunit;

namespace CuppaClub.Tests;

public class PrivateOrderServiceTests
{
    private static UserProfile CreateUser(string id = "user-1", string name = "Nisa") =>
        new() { Id = id, DisplayName = name, Email = $"{name.ToLowerInvariant()}@cuppaclub.test", Role = "customer" };

    [Fact]
    public async Task CreatePrivateOrder_RejectsUnconfiguredUnauthenticatedAndEmptyDrafts()
    {
        var unconfigured = new PrivateOrderService(new FakePrivateOrderDataSource(isConfigured: false), () => CreateUser());
        var unconfEx = await Assert.ThrowsAsync<FriendsOrderException>(() =>
            unconfigured.CreatePrivateOrderAsync(new[]
            {
                new ConfiguredDrinkDraft { OwnerUserId = "user-1", MenuItemId = "m1", ItemNameSnapshot = "Latte", UnitBasePrice = 30000m, Quantity = 1 }
            }));
        Assert.Equal(FriendsOrderErrorKind.Unconfigured, unconfEx.ErrorKind);

        var unauthenticated = new PrivateOrderService(new FakePrivateOrderDataSource(), () => null!);
        var unauthEx = await Assert.ThrowsAsync<FriendsOrderException>(() =>
            unauthenticated.CreatePrivateOrderAsync(new[]
            {
                new ConfiguredDrinkDraft { OwnerUserId = "user-1", MenuItemId = "m1", ItemNameSnapshot = "Latte", UnitBasePrice = 30000m, Quantity = 1 }
            }));
        Assert.Equal(FriendsOrderErrorKind.Unauthenticated, unauthEx.ErrorKind);

        var service = new PrivateOrderService(new FakePrivateOrderDataSource(), () => CreateUser());
        var emptyEx = await Assert.ThrowsAsync<FriendsOrderException>(() =>
            service.CreatePrivateOrderAsync(Array.Empty<ConfiguredDrinkDraft>()));
        Assert.Equal(FriendsOrderErrorKind.InvalidInput, emptyEx.ErrorKind);
    }

    [Fact]
    public async Task CreatePrivateOrder_RejectsForeignDraftAndInvalidPaymentMethod()
    {
        var service = new PrivateOrderService(new FakePrivateOrderDataSource(), () => CreateUser("user-a"));

        var foreignDraft = new ConfiguredDrinkDraft
        {
            OwnerUserId = "user-b",
            MenuItemId = "m1",
            ItemNameSnapshot = "Latte",
            UnitBasePrice = 30000m,
            Quantity = 1
        };

        var authEx = await Assert.ThrowsAsync<FriendsOrderException>(() =>
            service.CreatePrivateOrderAsync(new[] { foreignDraft }));
        Assert.Equal(FriendsOrderErrorKind.Unauthorized, authEx.ErrorKind);

        var ownDraft = new ConfiguredDrinkDraft
        {
            OwnerUserId = "user-a",
            MenuItemId = "m1",
            ItemNameSnapshot = "Latte",
            UnitBasePrice = 30000m,
            Quantity = 1
        };

        var methodEx = await Assert.ThrowsAsync<FriendsOrderException>(() =>
            service.CreatePrivateOrderAsync(new[] { ownDraft }, "invalid_method"));
        Assert.Equal(FriendsOrderErrorKind.InvalidInput, methodEx.ErrorKind);
    }

    [Fact]
    public async Task CreatePrivateOrder_RejectsMoreThanMaxItemsPerCheckout()
    {
        var service = new PrivateOrderService(new FakePrivateOrderDataSource(), () => CreateUser("user-a"));
        var drafts = Enumerable.Range(0, PrivateOrderService.MaxItemsPerCheckout + 1)
            .Select(i => new ConfiguredDrinkDraft
            {
                OwnerUserId = "user-a",
                MenuItemId = $"menu-{i}",
                ItemNameSnapshot = "Latte",
                UnitBasePrice = 30000m,
                Quantity = 1
            })
            .ToArray();

        var ex = await Assert.ThrowsAsync<FriendsOrderException>(() =>
            service.CreatePrivateOrderAsync(drafts));
        Assert.Equal(FriendsOrderErrorKind.InvalidInput, ex.ErrorKind);
    }

    [Fact]
    public async Task CreatePrivateOrder_SendsCanonicalDraftPayloadAndIntegratesWithBrewTrackerQueue()
    {
        var fakeDataSource = new FakePrivateOrderDataSource();
        var service = new PrivateOrderService(fakeDataSource, () => CreateUser("user-a"));

        var drafts = new[]
        {
            new ConfiguredDrinkDraft
            {
                OwnerUserId = "user-a",
                MenuItemId = "11111111-1111-1111-1111-111111111111",
                ItemNameSnapshot = "Caramel Oat Latte",
                UnitBasePrice = 42000m,
                OptionsExtraPrice = 8000m,
                Quantity = 2,
                Notes = "Kurangi gula",
                OptionsSnapshot = new List<DrinkOptionSnapshotItem>
                {
                    new() { OptionGroup = "milk", OptionId = "22222222-2222-2222-2222-222222222222", OptionName = "Oat Milk", ExtraPrice = 8000m }
                }
            },
            new ConfiguredDrinkDraft
            {
                OwnerUserId = "user-a",
                MenuItemId = "33333333-3333-3333-3333-333333333333",
                ItemNameSnapshot = "Butter Croissant",
                UnitBasePrice = 28000m,
                Quantity = 1
            }
        };

        var result = await service.CreatePrivateOrderAsync(drafts, "QRIS_SIM");
        Assert.StartsWith("SOLO-", result.OrderNumber, StringComparison.Ordinal);
        Assert.Equal("Waiting", result.Status);
        Assert.Equal("pending", result.PaymentStatus);
        Assert.Equal("qris_sim", result.PaymentMethod);
        Assert.Equal(2, result.ItemCount);

        using var parsed = JsonDocument.Parse(fakeDataSource.LastItemsJson);
        Assert.Equal(JsonValueKind.Array, parsed.RootElement.ValueKind);
        Assert.Equal(2, parsed.RootElement.GetArrayLength());
        Assert.Equal("11111111-1111-1111-1111-111111111111", parsed.RootElement[0].GetProperty("menu_item_id").GetString());
        Assert.Equal(2, parsed.RootElement[0].GetProperty("quantity").GetInt32());
        Assert.Equal("Kurangi gula", parsed.RootElement[0].GetProperty("notes").GetString());

        // Solo orders (room_id IS NULL) are immediately eligible for Live Brew Tracker Staff Queue.
        var soloBrewOrder = new BrewOrder
        {
            Id = result.OrderId,
            OrderNumber = result.OrderNumber,
            CustomerId = "user-a",
            RoomId = string.Empty,
            Status = result.Status,
            PaymentStatus = result.PaymentStatus,
            TotalAmount = result.TotalAmount
        };
        var visible = BrewTrackerService.FilterOrdersForStaffQueue(
            new[] { soloBrewOrder },
            new Dictionary<string, string>());
        Assert.Single(visible);
    }

    [Theory]
    [InlineData("PGRST202 Could not find the function public.create_private_order", FriendsOrderErrorKind.RpcNotDeployed)]
    [InlineData("Could not find the function public.create_private_order in the schema cache", FriendsOrderErrorKind.RpcNotDeployed)]
    [InlineData("empty_private_order", FriendsOrderErrorKind.InvalidInput)]
    [InlineData("too_many_order_items", FriendsOrderErrorKind.InvalidInput)]
    [InlineData("invalid_payment_method", FriendsOrderErrorKind.InvalidInput)]
    [InlineData("invalid_menu_item_id", FriendsOrderErrorKind.InvalidInput)]
    public void MapException_DistinguishesPrivateCheckoutErrors(string serverError, FriendsOrderErrorKind expectedKind)
    {
        var mapped = PrivateOrderService.MapException(new InvalidOperationException(serverError));
        Assert.Equal(expectedKind, mapped.ErrorKind);
        if (expectedKind == FriendsOrderErrorKind.RpcNotDeployed)
        {
            Assert.Contains("create_private_order", mapped.Message, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("join_room_by_code", mapped.Message, StringComparison.OrdinalIgnoreCase);
        }
    }

    private sealed class FakePrivateOrderDataSource : IPrivateOrderDataSource
    {
        public FakePrivateOrderDataSource(bool isConfigured = true)
        {
            IsConfigured = isConfigured;
        }

        public bool IsConfigured { get; }
        public string LastItemsJson { get; private set; } = string.Empty;
        public string LastPaymentMethod { get; private set; } = string.Empty;

        public Task<PrivateOrderResult> CreatePrivateOrderRpcAsync(string itemsJson, string paymentMethod)
        {
            LastItemsJson = itemsJson;
            LastPaymentMethod = paymentMethod;

            using var doc = JsonDocument.Parse(itemsJson);
            var count = doc.RootElement.GetArrayLength();

            return Task.FromResult(new PrivateOrderResult
            {
                OrderId = Guid.NewGuid().ToString(),
                OrderNumber = "SOLO-TEST-001",
                Status = "Waiting",
                PaymentStatus = "pending",
                PaymentMethod = paymentMethod,
                ItemCount = count,
                Subtotal = 128000m,
                TotalAmount = 128000m
            });
        }
    }
}
