using CuppaClub.Core;
using CuppaClub.Models;
using CuppaClub.Services;
using Xunit;
using MenuItem = CuppaClub.Models.MenuItem;

namespace CuppaClub.Tests;

public class RewardsAndMenuTests
{
    [Fact]
    public void RewardsBackendApproval_IsEnabledAfterProductionMigration()
    {
        Assert.True(RewardsService.RedeemBackendApproved);
    }

    [Theory]
    [InlineData(50, "+50 poin")]
    [InlineData(-25, "-25 poin")]
    [InlineData(0, "0 poin")]
    public void RewardTransaction_FormatDelta_FormatsSignedValues(long delta, string expected)
    {
        Assert.Equal(expected, RewardTransaction.FormatDelta(delta));
    }

    [Theory]
    [InlineData(".jpg", true)]
    [InlineData(".JPEG", true)]
    [InlineData(".png", true)]
    [InlineData(".webp", false)]
    [InlineData(".gif", false)]
    [InlineData(".exe", false)]
    [InlineData("", false)]
    public void MenuService_IsAllowedPhotoExtension_RejectsUnsupportedFormats(string ext, bool expected)
    {
        Assert.Equal(expected, MenuService.IsAllowedPhotoExtension(ext));
    }

    [Fact]
    public void MenuService_FilterMenuItems_FiltersByQueryCategoryAndAvailability()
    {
        var items = new List<MenuItem>
        {
            new() { Id = "1", Name = "Caramel Oat Latte", Category = "Coffee", IsAvailable = true },
            new() { Id = "2", Name = "Strawberry Cream Matcha", Category = "Non-Coffee", IsAvailable = true },
            new() { Id = "3", Name = "Honey Butter Croissant", Category = "Pastry", IsAvailable = false }
        };

        var onlyAvailable = MenuService.FilterMenuItems(items, "", "Semua", false);
        Assert.Equal(2, onlyAvailable.Count);

        var matcha = MenuService.FilterMenuItems(items, "matcha", "Non-Coffee", false);
        Assert.Single(matcha);
        Assert.Equal("2", matcha[0].Id);

        var pastryAll = MenuService.FilterMenuItems(items, "", "Pastry", true);
        Assert.Single(pastryAll);
        Assert.Equal("3", pastryAll[0].Id);
    }

    [Fact]
    public void DrinkDraftHandoff_IsolatesDraftsPerAuthenticatedAccount()
    {
        AppSession.Clear();
        try
        {
            var userA = new UserProfile { Id = "user-a", DisplayName = "User A" };
            var userB = new UserProfile { Id = "user-b", DisplayName = "User B" };

            AppSession.SetUser(userA);
            DrinkDraftHandoff.ClearPending();
            DrinkDraftHandoff.Publish(new ConfiguredDrinkDraft
            {
                OwnerUserId = userA.Id,
                MenuItemId = "m1",
                ItemNameSnapshot = "Caramel Oat Latte",
                UnitBasePrice = 42000m,
                Quantity = 1
            });
            Assert.Equal(1, DrinkDraftHandoff.PendingCount);

            AppSession.SetUser(userB);
            Assert.Equal(0, DrinkDraftHandoff.PendingCount);

            AppSession.SetUser(userA);
            Assert.Equal(1, DrinkDraftHandoff.PendingCount);
            Assert.True(DrinkDraftHandoff.RemovePendingAt(0));
            Assert.Equal(0, DrinkDraftHandoff.PendingCount);
        }
        finally
        {
            AppSession.SetUser(new UserProfile { Id = "user-a" });
            DrinkDraftHandoff.ClearPending();
            AppSession.SetUser(new UserProfile { Id = "user-b" });
            DrinkDraftHandoff.ClearPending();
            AppSession.Clear();
        }
    }
}
