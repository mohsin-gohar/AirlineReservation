using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using AirlineReservation.Data;
using AirlineReservation.DTOs;
using AirlineReservation.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

namespace AirlineReservation.Controllers;

[ApiController, Route("api/auth")]
public class AuthController(ApplicationDbContext db, IPasswordHasher<User> hasher, IConfiguration config) : ControllerBase
{
    private static readonly System.Text.RegularExpressions.Regex PasswordPolicy =
        new(@"^(?=.*[A-Za-z])(?=.*\d).{8,100}$", System.Text.RegularExpressions.RegexOptions.Compiled);

    private static string NormalizeEmail(string? email) => (email ?? string.Empty).Trim().ToLowerInvariant();

    /// <summary>Registers a user and initializes the SkyMiles balance.</summary>
    [HttpPost("register"), EnableRateLimiting("auth")]
    public async Task<ActionResult<TokenResponse>> Register(RegisterRequest request)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        var email = NormalizeEmail(request.Email);
        if (!PasswordPolicy.IsMatch(request.Password ?? string.Empty)) return BadRequest("Password must be at least 8 characters and include a letter and a number.");
        if (await db.Users.AnyAsync(x => x.Email.ToLower() == email)) return Conflict("Email is already registered.");

        var user = new User { Email = email, FirstName = request.FirstName.Trim(), LastName = request.LastName.Trim(), Password = string.Empty, Role = UserRole.RegisteredUser };
        user.PasswordHash = hasher.HashPassword(user, request.Password!);
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return Ok(Token(user));
    }

    /// <summary>Authenticates a registered user.</summary>
    [HttpPost("login"), EnableRateLimiting("auth")]
    public async Task<ActionResult<TokenResponse>> Login(LoginRequest request)
    {
        var email = NormalizeEmail(request.Email);
        var user = await db.Users.SingleOrDefaultAsync(x => x.Email.ToLower() == email);
        if (user is null)
        {
            await Task.Delay(250);
            return Unauthorized("Invalid credentials.");
        }
        if (!string.IsNullOrEmpty(user.PasswordHash))
        {
            if (hasher.VerifyHashedPassword(user, user.PasswordHash, request.Password) == PasswordVerificationResult.Failed)
            {
                await Task.Delay(250);
                return Unauthorized("Invalid credentials.");
            }
        }
        else if (user.Password != request.Password)
        {
            await Task.Delay(250);
            return Unauthorized("Invalid credentials.");
        }
        return Ok(Token(user));
    }

    /// <summary>Issues a limited guest token for read-only endpoints.</summary>
    [HttpPost("guest")]
    public ActionResult<TokenResponse> Guest() => Ok(Token(new User { UserId = 0, Role = UserRole.Guest }));

    private TokenResponse Token(User user)
    {
        var expires = DateTime.UtcNow.AddHours(2);
        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, user.UserId.ToString()),
            new Claim(ClaimTypes.NameIdentifier, user.UserId.ToString()),
            new Claim(ClaimTypes.Role, user.Role.ToString()),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N"))
        };
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(config["Jwt:Key"]!));
        var token = new JwtSecurityToken(
            issuer: config["Jwt:Issuer"] ?? "SkyPulse",
            audience: config["Jwt:Audience"] ?? "SkyPulseApi",
            claims: claims,
            expires: expires,
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
        return new TokenResponse(new JwtSecurityTokenHandler().WriteToken(token), expires, user.Role.ToString());
    }
}

[ApiController, Authorize, Route("api/profile")]
public class UserProfileController(ApplicationDbContext db) : ControllerBase
{
    /// <summary>Returns the authenticated user's profile.</summary>
    [HttpGet]
    public async Task<IActionResult> Get()
    {
        var profile = await db.Users.AsNoTracking()
            .Where(x => x.UserId == Id)
            .Select(x => new { x.UserId, x.Email, x.FirstName, x.LastName, x.Address, x.PhoneNumber, x.PreferredCreditCard, x.SkyMiles, x.Role, x.CreatedAt, x.UpdatedAt })
            .SingleOrDefaultAsync();
        return profile is null ? NotFound() : Ok(profile);
    }

    /// <summary>Updates editable profile fields.</summary>
    [HttpPut]
    public async Task<IActionResult> Update(ProfileUpdateRequest request)
    {
        var user = await db.Users.FindAsync(Id);
        if (user is null) return NotFound();
        user.Address = request.Address ?? user.Address;
        user.PhoneNumber = request.PhoneNumber ?? user.PhoneNumber;
        // Never store a full card number; keep only the last four digits.
        if (!string.IsNullOrWhiteSpace(request.PreferredCreditCardNumber))
            user.PreferredCreditCard = MaskCard(request.PreferredCreditCardNumber);
        user.FirstName = request.FirstName ?? user.FirstName;
        user.LastName = request.LastName ?? user.LastName;
        user.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return Ok(new { user.UserId, user.Email, user.FirstName, user.LastName, user.Address, user.PhoneNumber, user.PreferredCreditCard, user.SkyMiles, user.Role, user.UpdatedAt });
    }

    /// <summary>Returns the user's current SkyMiles balance and history.</summary>
    [HttpGet("skymiles")]
    public async Task<IActionResult> SkyMiles()
    {
        var user = await db.Users.FindAsync(Id);
        if (user is null) return NotFound();
        var history = await db.SkyMilesTransactions.AsNoTracking().Where(x => x.UserId == Id).OrderByDescending(x => x.Date).ToListAsync();
        return Ok(new { Balance = user.SkyMiles, History = history });
    }

    private int Id => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    private static string MaskCard(string card)
    {
        var digits = new string(card.Where(char.IsDigit).ToArray());
        return digits.Length <= 4 ? "****" : $"****{digits[^4..]}";
    }
}

[ApiController, Route("api/cities")]
public class CityController(ApplicationDbContext db) : ControllerBase
{
    /// <summary>Resolves all matching city names, including qualifiers.</summary>
    [HttpGet("resolve")]
    public async Task<IActionResult> Resolve(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return BadRequest("Provide a city name to search for.");
        var term = name.Trim();
        return Ok(await db.Cities.AsNoTracking().Where(x => x.CityName.Contains(term)).Take(20).ToListAsync());
    }

    /// <summary>Returns the nearest serviced city and configured distance.</summary>
    [HttpGet("{id:int}/nearest-serviced")]
    public async Task<IActionResult> Nearest(int id)
    {
        var city = await db.Cities.AsNoTracking().Include(x => x.NearestServicedCity).SingleOrDefaultAsync(x => x.CityId == id);
        return city is null ? NotFound() : Ok(city);
    }
}

[ApiController, Route("api/flights")]
public class FlightSearchController(ApplicationDbContext db) : ControllerBase
{
    /// <summary>Searches scheduled flights and validates trip dates and passenger counts.</summary>
    [HttpPost("search")]
    public async Task<IActionResult> Search(FlightSearchRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Origin) || string.IsNullOrWhiteSpace(request.Destination)) return BadRequest("Origin and destination are required.");
        if (request.DepartureDate.Date < DateTime.Today) return BadRequest("Departure date cannot be in the past.");
        if (request.ReturnDate.HasValue && request.ReturnDate.Value.Date < request.DepartureDate.Date) return BadRequest("Return date cannot precede departure date.");
        if (request.Adults < 1 || request.Adults + request.Children + request.Seniors > 9) return BadRequest("Passenger counts must total between 1 and 9 travelers.");

        var flights = await db.Flights.AsNoTracking()
            .Include(x => x.OriginCity)
            .Include(x => x.DestinationCity)
            .Where(x => x.OriginCity.CityName == request.Origin
                        && x.DestinationCity.CityName == request.Destination
                        && x.DepartureDate.Date == request.DepartureDate.Date
                        && x.FlightStatus == FlightStatus.Scheduled)
            .OrderBy(x => x.DepartureTime)
            .Select(x => new { x.FlightId, x.FlightNumber, x.DepartureDate, x.DepartureTime, x.ArrivalTime, x.Duration, x.EconomySeats, x.BusinessSeats, x.TicketPrice })
            .ToListAsync();
        return Ok(flights);
    }

    /// <summary>Returns public arrival and departure details for a flight date.</summary>
    [HttpGet("{flightNumber}/details")]
    public async Task<IActionResult> Details(string flightNumber, DateTime date)
    {
        var details = await db.Flights.AsNoTracking()
            .Where(x => x.FlightNumber == flightNumber && x.DepartureDate.Date == date.Date)
            .Select(x => new { x.FlightNumber, x.DepartureTime, x.ArrivalTime, x.Duration, x.FlightStatus })
            .SingleOrDefaultAsync();
        return details is null ? NotFound() : Ok(details);
    }
}

[ApiController, Route("api/routes")]
public class RouteController(ApplicationDbContext db) : ControllerBase
{
    /// <summary>Returns configured connecting route suggestions.</summary>
    [HttpGet("find")]
    public async Task<IActionResult> Find(int originCityId, int destinationCityId) =>
        Ok(await db.Routes.AsNoTracking().Where(x => x.OriginCityId == originCityId && x.DestinationCityId == destinationCityId).ToListAsync());
}
