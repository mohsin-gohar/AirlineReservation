using AirlineReservation.Areas.Admin.Controllers;
using AirlineReservation.Data;
using AirlineReservation.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;

namespace AirlineReservation.Tests;

public class Phase33AdminUsersTests
{
    private static ApplicationDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        var db = new ApplicationDbContext(options);
        db.Users.AddRange(
            new User { UserId = 1, FirstName = "Alice", LastName = "Admin", Email = "admin@skypulse.com", Role = UserRole.Admin, Password = "", PasswordHash = "hash1" },
            new User { UserId = 2, FirstName = "Bob", LastName = "Clerk", Email = "clerk@skypulse.com", Role = UserRole.Clerk, Password = "", PasswordHash = "hash2" },
            new User { UserId = 3, FirstName = "Charlie", LastName = "Customer", Email = "charlie@example.com", Role = UserRole.RegisteredUser, Password = "", PasswordHash = "hash3" }
        );
        db.SaveChanges();
        return db;
    }

    private static UsersController CreateController(ApplicationDbContext db, int currentUserId = 1)
    {
        var hasher = new PasswordHasher<User>();
        var controller = new UsersController(db, hasher);
        var httpContext = new DefaultHttpContext();
        httpContext.Session = new FakeSession();
        httpContext.Session.SetInt32("UserId", currentUserId);
        httpContext.Session.SetInt32("UserRole", (int)UserRole.Admin);

        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        controller.TempData = new TempDataDictionary(httpContext, new FakeTempDataProvider());
        return controller;
    }

    [Fact]
    public async Task Index_ReturnsPaginatedUserList()
    {
        await using var db = CreateDb();
        var controller = CreateController(db);

        var result = await controller.Index(null, null, 1);

        var viewResult = Assert.IsType<ViewResult>(result);
        var model = Assert.IsAssignableFrom<IEnumerable<UserWithStats>>(viewResult.Model);
        Assert.Equal(3, model.Count());
    }

    [Fact]
    public async Task Index_SearchFilter_FiltersByNameOrEmail()
    {
        await using var db = CreateDb();
        var controller = CreateController(db);

        var result = await controller.Index("Charlie", null, 1);

        var viewResult = Assert.IsType<ViewResult>(result);
        var model = Assert.IsAssignableFrom<IEnumerable<UserWithStats>>(viewResult.Model);
        Assert.Single(model);
        Assert.Equal("Charlie", model.First().User.FirstName);
    }

    [Fact]
    public async Task Create_ValidUser_SavesToDatabase()
    {
        await using var db = CreateDb();
        var controller = CreateController(db);

        var dto = new AdminUserCreateViewModel
        {
            FirstName = "David",
            LastName = "NewUser",
            Email = "david@example.com",
            Password = "SecurePass123!",
            Role = UserRole.RegisteredUser
        };

        var result = await controller.Create(dto);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(UsersController.Index), redirect.ActionName);

        var user = await db.Users.SingleOrDefaultAsync(u => u.Email == "david@example.com");
        Assert.NotNull(user);
        Assert.Equal("David", user.FirstName);
    }

    [Fact]
    public async Task Edit_CannotDemoteLastAdmin()
    {
        await using var db = CreateDb();
        var controller = CreateController(db, currentUserId: 2); // Logged in as clerk/admin #2

        var dto = new AdminUserEditViewModel
        {
            UserId = 1,
            FirstName = "Alice",
            LastName = "Admin",
            Email = "admin@skypulse.com",
            Role = UserRole.RegisteredUser // Try to demote the single admin
        };

        var result = await controller.Edit(dto);

        var viewResult = Assert.IsType<ViewResult>(result);
        Assert.False(controller.ModelState.IsValid);
        Assert.True(controller.ModelState.ContainsKey("Role"));
    }

    [Fact]
    public async Task AdminResetPassword_UpdatesUserPasswordHash()
    {
        await using var db = CreateDb();
        var controller = CreateController(db);

        var result = await controller.AdminResetPassword(3, "BrandNewPass123!");

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(UsersController.Details), redirect.ActionName);

        var user = await db.Users.FindAsync(3);
        Assert.NotNull(user);
        var hasher = new PasswordHasher<User>();
        Assert.NotEqual(PasswordVerificationResult.Failed, hasher.VerifyHashedPassword(user, user.PasswordHash!, "BrandNewPass123!"));
    }
}
