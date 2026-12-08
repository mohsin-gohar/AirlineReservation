using System;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using AirlineReservation.Data;
using AirlineReservation.DTOs;
using AirlineReservation.Models;
using AirlineReservation.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

namespace AirlineReservation.Controllers
{
    [ApiController, Route("api/auth")]
public class AuthController(ApplicationDbContext db, IPasswordHasher<User> hasher, IConfiguration config, INotificationDelivery delivery) : ControllerBase
{
    /// <summary>Registers a user and initializes the SkyMiles balance.</summary>
    [HttpPost("register"), EnableRateLimiting("public-lookup")] public async Task<ActionResult<TokenResponse>> Register(RegisterRequest request) { if (!ModelState.IsValid) return ValidationProblem(ModelState); if (await db.Users.AnyAsync(x => x.Email == request.Email)) return Conflict("Email is already registered."); var user=new User { Email=request.Email, FirstName=request.FirstName, LastName=request.LastName, Password=string.Empty, Role=UserRole.RegisteredUser }; user.PasswordHash=hasher.HashPassword(user, request.Password); db.Users.Add(user); await db.SaveChangesAsync(); return Ok(Token(user)); }
    /// <summary>Authenticates a registered user.</summary>
    [HttpPost("login"), EnableRateLimiting("public-lookup")] public async Task<ActionResult<TokenResponse>> Login(LoginRequest request) { var user=await db.Users.SingleOrDefaultAsync(x=>x.Email==request.Email); if(user==null) return Unauthorized("Invalid credentials."); if(string.IsNullOrEmpty(user.PasswordHash) || hasher.VerifyHashedPassword(user,user.PasswordHash,request.Password)==PasswordVerificationResult.Failed) return Unauthorized("Invalid credentials."); return Ok(Token(user)); }
    /// <summary>Issues a limited guest token for read-only endpoints.</summary>
    [HttpPost("guest")] public ActionResult<TokenResponse> Guest() => Ok(Token(new User { UserId=0, Role=UserRole.Guest }));

    [HttpPost("forgot-password"), EnableRateLimiting("public-lookup")]
    public async Task<ActionResult> ForgotPassword(ForgotPasswordRequest request)
    {
        if (request == null || string.IsNullOrWhiteSpace(request.Email)) return BadRequest("Email is required.");
        const string generic = "If an account with that email exists, a password reset link has been sent.";

        var user = await db.Users.SingleOrDefaultAsync(x => x.Email == request.Email);
        // Always return the same response so the endpoint cannot be used to enumerate accounts.
        if (user == null) return Ok(generic);

        // Store a single-use, time-limited reset token, then deliver it through the configured
        // notification transport (SMTP in production, logged preview in development).
        user.PasswordResetKey = $"pwd-reset:{user.UserId}:{Guid.NewGuid():N}";
        user.PasswordResetExpiry = DateTime.UtcNow.AddHours(1);
        await db.SaveChangesAsync();

        try { await delivery.SendPasswordResetAsync(user.Email, user.PasswordResetKey); }
        catch { /* never reveal delivery/account state to the caller */ }

        return Ok(generic);
    }

    [HttpPost("reset-password"), EnableRateLimiting("public-lookup")]
    public async Task<ActionResult<TokenResponse>> ResetPassword(ResetPasswordRequest request)
    {
        if (request == null || string.IsNullOrWhiteSpace(request.Token) || string.IsNullOrWhiteSpace(request.NewPassword))
            return BadRequest("Token and new password are required.");

        var parts = request.Token.Split(':');
        if (parts.Length != 3 || parts[0] != "pwd-reset") return BadRequest("Invalid token format.");

        if (!int.TryParse(parts[1], out int userId)) return BadRequest("Invalid token format.");

        var user = await db.Users.FindAsync(userId);
        if (user == null || user.PasswordResetKey == null || user.PasswordResetExpiry < DateTime.UtcNow)
            return BadRequest("Invalid or expired reset token.");
        if (!string.Equals(user.PasswordResetKey, request.Token, StringComparison.Ordinal))
            return BadRequest("Invalid or expired reset token.");

        if (request.NewPassword.Length < 8)
            return BadRequest("Password must be at least 8 characters.");

        user.Password = string.Empty;
        user.PasswordHash = hasher.HashPassword(user, request.NewPassword);
        user.PasswordResetKey = null;
        user.PasswordResetExpiry = null;
        await db.SaveChangesAsync();

        return Ok(Token(user));
    }


    private TokenResponse Token(User user) { var expires=DateTime.UtcNow.AddHours(2); var claims=new[]{new Claim(ClaimTypes.NameIdentifier,user.UserId.ToString()),new Claim(ClaimTypes.Role,user.Role.ToString())}; var key=new SymmetricSecurityKey(Encoding.UTF8.GetBytes(config["Jwt:Key"]!)); var issuer=config["Jwt:Issuer"]??"SkyPulse"; var audience=config["Jwt:Audience"]??"SkyPulse"; var token=new JwtSecurityToken(issuer:issuer,audience:audience,claims:claims,expires:expires,notBefore:DateTime.UtcNow,signingCredentials:new SigningCredentials(key,SecurityAlgorithms.HmacSha256)); return new TokenResponse(new JwtSecurityTokenHandler().WriteToken(token),expires,user.Role.ToString()); }
}

[ApiController, Authorize, Route("api/profile")]
public class UserProfileController(ApplicationDbContext db) : ControllerBase
{
    /// <summary>Returns the authenticated user's profile (safe DTO; no credentials or raw payment info).</summary>
    [HttpGet] public async Task<IActionResult> Get() => Ok(await db.Users.AsNoTracking().Where(x=>x.UserId==Id).Select(x=>new UserProfileDto(x.UserId,x.Email,x.FirstName,x.LastName,x.Address,x.PhoneNumber,x.SkyMiles,x.Role.ToString(),x.CreatedAt,x.UpdatedAt)).SingleAsync(x=>x.UserId==Id));
    /// <summary>Updates editable profile fields. Never returns the complete User; never stores raw payment card numbers.</summary>
    [HttpPut] public async Task<IActionResult> Update(ProfileUpdateRequest request) { var user=await db.Users.FindAsync(Id); if(user==null)return NotFound();
        if(!string.IsNullOrWhiteSpace(request.FirstName)) user.FirstName=request.FirstName.Trim();
        if(!string.IsNullOrWhiteSpace(request.LastName)) user.LastName=request.LastName.Trim();
        if(request.Address!=null) user.Address=request.Address.Trim();
        if(request.PhoneNumber!=null) user.PhoneNumber=request.PhoneNumber.Trim();
        // PreferredCreditCardNumber is intentionally NOT stored (no raw payment card storage). user.PreferredCreditCard is not mutated.
        user.UpdatedAt=DateTime.UtcNow; await db.SaveChangesAsync();
        return Ok(new UserProfileDto(user.UserId,user.Email,user.FirstName,user.LastName,user.Address,user.PhoneNumber,user.SkyMiles,user.Role.ToString(),user.CreatedAt,user.UpdatedAt)); }
    /// <summary>Returns the user's current SkyMiles balance and history.</summary>
    [HttpGet("skymiles")] public async Task<IActionResult> SkyMiles()=>Ok(new { Balance=(await db.Users.FindAsync(Id))?.SkyMiles, History=await db.SkyMilesTransactions.AsNoTracking().Where(x=>x.UserId==Id).OrderByDescending(x=>x.Date).Select(x=>new SkyMilesTransactionResponse(x.SkyMilesTransactionId,x.MilesChange,x.Reason,x.Date)).ToListAsync() });
    private int Id=>int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
}

[ApiController, Route("api/cities")]
public class CityController(ApplicationDbContext db) : ControllerBase
{
    /// <summary>Resolves all matching city names, including qualifiers.</summary>
    [HttpGet("resolve"), EnableRateLimiting("public-lookup")] public async Task<IActionResult> Resolve(string name)=>Ok(await db.Cities.AsNoTracking().Where(x=>x.CityName.Contains(name))
        .Select(x=>new CityResponse(x.CityId,x.CityName,x.StateOrRegion,x.Country,x.NearestServicedCityId,x.NearestServicedCity!.CityName,x.DistanceToNearestServicedCity)).ToListAsync());
    /// <summary>Returns the nearest serviced city and configured distance.</summary>
    [HttpGet("{id:int}/nearest-serviced"), EnableRateLimiting("public-lookup")] public async Task<IActionResult> Nearest(int id)=>Ok(await db.Cities.AsNoTracking().Where(x=>x.CityId==id)
        .Select(x=>new CityResponse(x.CityId,x.CityName,x.StateOrRegion,x.Country,x.NearestServicedCityId,x.NearestServicedCity!.CityName,x.DistanceToNearestServicedCity)).SingleOrDefaultAsync());
}

[ApiController, Route("api/flights")]
public class FlightSearchController(ApplicationDbContext db, FlightSearchService search) : ControllerBase
{
    /// <summary>Searches operational itineraries (direct + connecting) via the authoritative service.</summary>
    [HttpPost("search"), EnableRateLimiting("public-lookup")]
    public async Task<IActionResult> Search(FlightSearchRequest request)
    {
        // Same rules as the MVC search so both interfaces accept/reject the same requests.
        if (request.DepartureDate.Date < DateTime.Today) return BadRequest("Departure date cannot be in the past.");
        if (request.DepartureDate.Date > DateTime.Today.AddDays(FlightSearchService.MaxSearchHorizonDays)) return BadRequest($"Departure date cannot be further than {FlightSearchService.MaxSearchHorizonDays} days ahead.");
        if (request.ReturnDate.HasValue && request.ReturnDate.Value.Date < request.DepartureDate.Date) return BadRequest("Return date cannot precede departure date.");
        if (request.Adults < 1 || request.Adults > 99) return BadRequest("Adults must be between 1 and 99.");
        if (request.Children is < 0 or > 99) return BadRequest("Children must be between 0 and 99.");
        if (request.Seniors is < 0 or > 99) return BadRequest("Seniors must be between 0 and 99.");
        if (request.Adults + request.Children + request.Seniors > 99) return BadRequest("Total travelers cannot exceed 99.");
        if (!string.IsNullOrWhiteSpace(request.SeatClass)
            && !request.SeatClass.Equals("Economy", StringComparison.OrdinalIgnoreCase)
            && !request.SeatClass.Equals("Business", StringComparison.OrdinalIgnoreCase))
            return BadRequest("Unknown seat class; use Economy or Business.");
        // City identity: a stable CityId is authoritative. Legacy text names remain supported but an
        // ambiguous duplicate name is rejected instead of silently selecting the first database row.
        int originId, destinationId;
        if (request.OriginCityId > 0) originId = request.OriginCityId;
        else
        {
            var originMatches = await db.Cities.AsNoTracking().Where(x => x.CityName == request.Origin).ToListAsync();
            if (originMatches.Count == 0) return BadRequest("Unknown origin city.");
            if (originMatches.Count > 1) return BadRequest("Ambiguous origin city name; specify OriginCityId.");
            originId = originMatches[0].CityId;
        }
        if (request.DestinationCityId > 0) destinationId = request.DestinationCityId;
        else
        {
            var destinationMatches = await db.Cities.AsNoTracking().Where(x => x.CityName == request.Destination).ToListAsync();
            if (destinationMatches.Count == 0) return BadRequest("Unknown destination city.");
            if (destinationMatches.Count > 1) return BadRequest("Ambiguous destination city name; specify DestinationCityId.");
            destinationId = destinationMatches[0].CityId;
        }
        if (originId == destinationId) return BadRequest("Origin and destination must differ.");
        var seatClassId = request.SeatClass.Equals("Business", StringComparison.OrdinalIgnoreCase) ? 2 : 1;
        var travelers = request.Adults + request.Children + request.Seniors;
        var itineraries = await search.SearchAsync(originId, destinationId, request.DepartureDate, request.ReturnDate, seatClassId, travelers, request.Adults, request.Children, request.Seniors);
        var results = itineraries.Select(it => new
        {
            it.IsDirect,
            it.StopCount,
            it.TotalPrice,
            Legs = it.Legs.Select(l => new { l.Flight.FlightNumber, l.Flight.DepartureDate, l.Flight.DepartureTime, l.Flight.ArrivalTime, l.StopoverCity })

        }).ToList();
        return Ok(results);
    }
    /// <summary>Returns public arrival and departure details for a flight date.</summary>
    [HttpGet("{flightNumber}/details"), EnableRateLimiting("public-lookup")] public async Task<IActionResult> Details(string flightNumber,DateTime date)=>Ok(await db.Flights.Where(x=>x.FlightNumber==flightNumber&&x.DepartureDate.Date==date.Date).Select(x=>new{x.FlightNumber,x.DepartureTime,x.ArrivalTime,x.Duration,x.FlightStatus}).SingleOrDefaultAsync());
}

[ApiController, Route("api/routes")]
public class RouteController(ApplicationDbContext db) : ControllerBase
{
    /// <summary>Returns configured connecting route suggestions.</summary>
    [HttpGet("find")] public async Task<IActionResult> Find(int originCityId,int destinationCityId)=>Ok(await db.Routes.Where(x=>x.OriginCityId==originCityId&&x.DestinationCityId==destinationCityId).ToListAsync());
}
}
