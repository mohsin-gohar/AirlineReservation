using AirlineReservation.Data;
using AirlineReservation.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AirlineReservation.Areas.Admin.Controllers;

[Area("Admin")]
[AdminAuthorize]
public class UsersController(ApplicationDbContext db, IPasswordHasher<User> hasher) : Controller
{
    public async Task<IActionResult> Index(string? q, UserRole? role, int page = 1)
    {
        const int pageSize = 15;
        page = Math.Max(1, page);

        var query = db.Users.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim().ToLower();
            query = query.Where(u =>
                (u.FirstName != null && u.FirstName.ToLower().Contains(term)) ||
                (u.LastName != null && u.LastName.ToLower().Contains(term)) ||
                u.Email.ToLower().Contains(term));
        }

        if (role.HasValue)
        {
            query = query.Where(u => u.Role == role.Value);
        }

        var totalCount = await query.CountAsync();
        var totalPages = (int)Math.Ceiling(totalCount / (double)pageSize);
        page = Math.Min(page, Math.Max(1, totalPages));

        var users = await query
            .OrderBy(u => u.LastName)
            .ThenBy(u => u.FirstName)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(u => new UserWithStats
            {
                User = u,
                ActiveBookings = db.Bookings.Count(b => b.UserId == u.UserId && b.BookingStatus == BookingStatus.Active)
            })
            .ToListAsync();

        ViewBag.Query = q;
        ViewBag.SelectedRole = role;
        ViewBag.CurrentPage = page;
        ViewBag.TotalPages = totalPages;
        ViewBag.TotalCount = totalCount;

        return View(users);
    }

    [HttpGet]
    public async Task<IActionResult> Details(int id)
    {
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.UserId == id);
        if (user is null) return NotFound();

        var recentBookings = await db.Bookings
            .AsNoTracking()
            .Include(b => b.Flight)
            .Where(b => b.UserId == id)
            .OrderByDescending(b => b.BookingDate)
            .Take(10)
            .ToListAsync();

        ViewBag.RecentBookings = recentBookings;
        return View(user);
    }

    [HttpGet]
    public IActionResult Create() => View(new AdminUserCreateViewModel());

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(AdminUserCreateViewModel model)
    {
        if (!ModelState.IsValid) return View(model);

        var emailClean = model.Email.Trim().ToLower();
        if (await db.Users.AnyAsync(u => u.Email.ToLower() == emailClean))
        {
            ModelState.AddModelError("Email", "An account with this email address already exists.");
            return View(model);
        }

        var user = new User
        {
            FirstName = model.FirstName.Trim(),
            LastName = model.LastName.Trim(),
            Email = emailClean,
            PhoneNumber = model.PhoneNumber?.Trim(),
            Role = model.Role,
            Password = string.Empty,
            CreatedAt = DateTime.UtcNow,
            SkyMiles = 0
        };

        user.PasswordHash = hasher.HashPassword(user, model.Password);
        db.Users.Add(user);
        await db.SaveChangesAsync();

        TempData["Message"] = $"User '{user.Email}' created successfully.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var user = await db.Users.FindAsync(id);
        if (user is null) return NotFound();

        var vm = new AdminUserEditViewModel
        {
            UserId = user.UserId,
            FirstName = user.FirstName,
            LastName = user.LastName,
            Email = user.Email,
            PhoneNumber = user.PhoneNumber,
            Role = user.Role,
            SkyMiles = user.SkyMiles
        };

        return View(vm);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(AdminUserEditViewModel model)
    {
        if (!ModelState.IsValid) return View(model);

        var user = await db.Users.FindAsync(model.UserId);
        if (user is null) return NotFound();

        var currentUserId = HttpContext.Session.GetInt32("UserId");
        if (currentUserId == user.UserId && model.Role != user.Role)
        {
            ModelState.AddModelError("Role", "You cannot change your own role.");
            return View(model);
        }

        // Prevent demoting the last active administrator
        if (user.Role == UserRole.Admin && model.Role != UserRole.Admin)
        {
            var adminCount = await db.Users.CountAsync(u => u.Role == UserRole.Admin);
            if (adminCount <= 1)
            {
                ModelState.AddModelError("Role", "Cannot demote the system's last remaining Administrator.");
                return View(model);
            }
        }

        var emailClean = model.Email.Trim().ToLower();
        if (emailClean != user.Email.ToLower() && await db.Users.AnyAsync(u => u.Email.ToLower() == emailClean && u.UserId != user.UserId))
        {
            ModelState.AddModelError("Email", "Another user with this email address already exists.");
            return View(model);
        }

        user.FirstName = model.FirstName.Trim();
        user.LastName = model.LastName.Trim();
        user.Email = emailClean;
        user.PhoneNumber = model.PhoneNumber?.Trim();
        user.Role = model.Role;
        user.SkyMiles = Math.Max(0, model.SkyMiles);

        await db.SaveChangesAsync();
        TempData["Message"] = $"User '{user.Email}' updated successfully.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AdminResetPassword(int userId, string newPassword)
    {
        if (string.IsNullOrWhiteSpace(newPassword) || newPassword.Length < 8)
        {
            TempData["Error"] = "Password must be at least 8 characters long.";
            return RedirectToAction(nameof(Details), new { id = userId });
        }

        var user = await db.Users.FindAsync(userId);
        if (user is null) return NotFound();

        user.Password = string.Empty;
        user.PasswordHash = hasher.HashPassword(user, newPassword);
        user.PasswordResetKey = null;
        user.PasswordResetExpiry = null;

        await db.SaveChangesAsync();
        TempData["Message"] = $"Password for '{user.Email}' reset successfully.";
        return RedirectToAction(nameof(Details), new { id = userId });
    }
}
