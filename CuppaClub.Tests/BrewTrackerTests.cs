using System.Text.Json;
using CuppaClub.Core;
using CuppaClub.Features;
using CuppaClub.Models;
using CuppaClub.Services;
using Xunit;

namespace CuppaClub.Tests;

public class BrewTrackerTests
{
    [Theory]
    [InlineData("Waiting", "Preparing", true)]
    [InlineData("Preparing", "Ready", true)]
    [InlineData("Ready", "Completed", true)]
    [InlineData("Waiting", "Ready", false)]
    [InlineData("Waiting", "Completed", false)]
    [InlineData("Preparing", "Waiting", false)]
    [InlineData("Preparing", "Completed", false)]
    [InlineData("Completed", "Waiting", false)]
    [InlineData("", "Preparing", false)]
    public void IsValidStatusTransition_EnforcesStrictSequence(string currentStatus, string nextStatus, bool expected)
    {
        Assert.Equal(expected, BrewTrackerService.IsValidStatusTransition(currentStatus, nextStatus));
    }

    [Fact]
    public void FormatOrderOptions_ArrayOfOptionObjects_HidesRawJsonAndUuids()
    {
        const string json = """
        [
          {"option_group": "size", "option_id": "11111111-1111-1111-1111-111111111111", "option_name": "Large", "extra_price": 5000},
          {"option_group": "milk", "option_id": "22222222-2222-2222-2222-222222222222", "option_name": "Oat Milk", "extra_price": 8000},
          {"option_group": "sugar", "option_id": "33333333-3333-3333-3333-333333333333", "option_name": "Less Sugar", "extra_price": 0}
        ]
        """;

        using var doc = JsonDocument.Parse(json);
        var formatted = BrewTrackerControl.FormatOrderOptions(doc.RootElement);

        Assert.Contains("Large (+", formatted);
        Assert.Contains("Oat Milk (+", formatted);
        Assert.Contains("Less Sugar", formatted);
        Assert.DoesNotContain("option_id", formatted);
        Assert.DoesNotContain("11111111", formatted);
        Assert.DoesNotContain("{", formatted);
    }

    [Fact]
    public void FormatOrderOptions_LegacyObjectAndEmpty_ReturnsReadableOrEmpty()
    {
        using var objDoc = JsonDocument.Parse("{\"Size\":\"Regular\",\"Ice\":\"Normal\"}");
        var objFormatted = BrewTrackerControl.FormatOrderOptions(objDoc.RootElement);
        Assert.Equal("Size: Regular, Ice: Normal", objFormatted);

        using var emptyDoc = JsonDocument.Parse("[]");
        Assert.Equal(string.Empty, BrewTrackerControl.FormatOrderOptions(emptyDoc.RootElement));
    }

    [Theory]
    [InlineData("PGRST202 could not find the function confirm_order_payment_sim", "belum tersedia")]
    [InlineData("forbidden_staff_only", "Hanya Staff atau Admin")]
    [InlineData("order_payment_cancelled", "dibatalkan")]
    [InlineData("order_total_invalid", "Rp0")]
    [InlineData("order_not_found", "tidak ditemukan")]
    [InlineData("room_not_submitted", "belum dikirim")]
    public void FormatPaymentConfirmException_MapsServerErrorsClearly(string raw, string expectedSubstring)
    {
        var msg = BrewTrackerService.FormatPaymentConfirmException(new InvalidOperationException(raw));
        Assert.Contains(expectedSubstring, msg, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ConfirmOrderPaymentSimAsync_RejectsCustomerLocally()
    {
        AppSession.Clear();
        try
        {
            AppSession.SetUser(new UserProfile { Id = "cust-1", DisplayName = "Pelanggan", Role = "customer" });
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
                BrewTrackerService.ConfirmOrderPaymentSimAsync("order-123"));
        }
        finally
        {
            AppSession.Clear();
        }
    }

    [Fact]
    public void FilterOrdersForStaffQueue_HidesOpenAndLockedRooms_ShowsSubmittedAndSolo()
    {
        var orders = new List<BrewOrder>
        {
            new() { Id = "ord-open", RoomId = "room-open", OrderNumber = "GRP-OPEN" },
            new() { Id = "ord-locked", RoomId = "room-locked", OrderNumber = "GRP-LOCKED" },
            new() { Id = "ord-submitted", RoomId = "room-submitted", OrderNumber = "GRP-SUB" },
            new() { Id = "ord-solo", RoomId = null, OrderNumber = "SOLO-001" }
        };

        var roomStatuses = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["room-open"] = "open",
            ["room-locked"] = "locked",
            ["room-submitted"] = "submitted"
        };

        var staffQueue = BrewTrackerService.FilterOrdersForStaffQueue(orders, roomStatuses);

        Assert.Equal(2, staffQueue.Count);
        Assert.Contains(staffQueue, o => o.Id == "ord-submitted");
        Assert.Contains(staffQueue, o => o.Id == "ord-solo");
        Assert.DoesNotContain(staffQueue, o => o.Id == "ord-open");
        Assert.DoesNotContain(staffQueue, o => o.Id == "ord-locked");
    }

    [Fact]
    public void CustomerVisibilitySimulation_PreventsCrossCustomerAccess_AndSupportsRoomMembers()
    {
        var orders = new List<BrewOrder>
        {
            new() { Id = "o1", CustomerId = "cust-a", RoomId = null },
            new() { Id = "o2", CustomerId = "cust-b", RoomId = null },
            new() { Id = "o3", CustomerId = "cust-b", RoomId = "room-shared" },
            new() { Id = "o4", CustomerId = "cust-c", RoomId = "room-other" }
        };
        var memberships = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase)
        {
            ["room-shared"] = new(StringComparer.OrdinalIgnoreCase) { "cust-a", "cust-b" },
            ["room-other"] = new(StringComparer.OrdinalIgnoreCase) { "cust-c" }
        };

        static List<BrewOrder> VisibleToCustomer(
            string customerId,
            IEnumerable<BrewOrder> allOrders,
            Dictionary<string, HashSet<string>> roomMembers) =>
            allOrders.Where(o =>
                string.Equals(o.CustomerId, customerId, StringComparison.OrdinalIgnoreCase) ||
                (!string.IsNullOrWhiteSpace(o.RoomId) &&
                 roomMembers.TryGetValue(o.RoomId, out var members) &&
                 members.Contains(customerId)))
            .ToList();

        var custAVisible = VisibleToCustomer("cust-a", orders, memberships);
        Assert.Equal(2, custAVisible.Count);
        Assert.Contains(custAVisible, o => o.Id == "o1"); // own solo
        Assert.Contains(custAVisible, o => o.Id == "o3"); // shared room
        Assert.DoesNotContain(custAVisible, o => o.Id == "o2"); // cust-b solo hidden
        Assert.DoesNotContain(custAVisible, o => o.Id == "o4"); // foreign room hidden
    }
}
