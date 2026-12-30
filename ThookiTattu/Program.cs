using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ThookiTattu.Application;
using ThookiTattu.Domain;
using ThookiTattu.Infrastructure;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddDbContext<HospitalDb>(o => o.UseSqlServer(builder.Configuration.GetConnectionString("Hospital")
    ?? @"Server=(localdb)\MSSQLLocalDB;Database=ThookiTattuHospital;Trusted_Connection=True;TrustServerCertificate=True"));
builder.Services.AddScoped<IHospitalStore>(sp => sp.GetRequiredService<HospitalDb>());
builder.Services.AddScoped<IPasswords, Passwords>();
builder.Services.AddScoped<Hospital>();
builder.Services.AddAuthentication("hospital").AddCookie("hospital", o =>
{
    o.Cookie.Name = "ThookiTattu.Session";
    o.Cookie.SameSite = SameSiteMode.Strict;
    o.ExpireTimeSpan = TimeSpan.FromHours(4);
    o.Events.OnValidatePrincipal = ctx =>
    {
        var staff = ctx.HttpContext.RequestServices.GetRequiredService<Hospital>().User(Actor(ctx.Principal!));
        if (staff == null || !ctx.Principal!.IsInRole(staff.Role) || ctx.Principal.FindFirstValue("stamp") != Stamp(staff))
            ctx.RejectPrincipal();
        return Task.CompletedTask;
    };
    o.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode = 401; return Task.CompletedTask; };
    o.Events.OnRedirectToAccessDenied = ctx => { ctx.Response.StatusCode = 403; return Task.CompletedTask; };
});
builder.Services.AddAuthorization();
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = 429;
    o.AddPolicy("login", context => System.Threading.RateLimiting.RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "local",
        _ => new() { PermitLimit = 12, Window = TimeSpan.FromMinutes(1) }));
});
var app = builder.Build();
using (var scope = app.Services.CreateScope())
    await scope.ServiceProvider.GetRequiredService<HospitalDb>().Database.EnsureCreatedAsync();

app.Use(async (ctx, next) =>
{
    ctx.Response.Headers.CacheControl = "no-store";
    if (ctx.Request.Method != "GET" && ctx.Request.Headers["X-Hospital"] != "1")
    {
        ctx.Response.StatusCode = 403;
        return;
    }
    try { await next(); }
    catch (Exception e) when (e is ValidationException or RuleException)
    { await Results.BadRequest(new { message = e.Message }).ExecuteAsync(ctx); }
    catch (DbUpdateException)
    { await Results.Conflict(new { message = "Duplicate or conflicting record. Refresh and check your entries." }).ExecuteAsync(ctx); }
});
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
var api = app.MapGroup("/api");
api.MapGet("/session", (Hospital h, ClaimsPrincipal user) => new
{
    setup = h.NeedsSetup,
    user = user.Identity?.IsAuthenticated == true ? h.User(Actor(user)) : null
});
api.MapPost("/setup", async (Credentials input, Hospital h, HttpContext ctx) =>
{
    var admin = new Staff { Name = input.Name ?? "", Email = input.Email, Role = "Admin" };
    await h.Save(admin, 0, input.Password, true);
    return await Login(ctx, admin);
}).RequireRateLimiting("login");
api.MapPost("/login", async (Credentials input, Hospital h, HttpContext ctx) =>
{
    if (string.IsNullOrWhiteSpace(input.Email) || string.IsNullOrEmpty(input.Password)) return Results.Unauthorized();
    var staff = h.Authenticate(input.Email, input.Password);
    return staff == null ? Results.Unauthorized() : await Login(ctx, staff);
}).RequireRateLimiting("login");
api.MapPost("/logout", (HttpContext ctx) => ctx.SignOutAsync("hospital")).RequireAuthorization();
api.MapGet("/staff", (Hospital h) => h.List<Staff>()).RequireAuthorization(p => p.RequireRole("Admin"));
api.MapPost("/staff", async (Account input, Hospital h, ClaimsPrincipal user) =>
{
    await h.Save(input.Staff, Actor(user), input.Password);
    return input.Staff;
}).RequireAuthorization(p => p.RequireRole("Admin"));

Records<Patient>("patients", "Reception,Clinician,Finance", "Reception,Clinician");
Records<Vital>("vitals", "Clinician", "Clinician");
Records<Department>("departments", "Reception,Clinician", "Reception");
Records<Doctor>("doctors", "Reception,Clinician", "Reception");
Records<Appointment>("appointments", "Reception,Clinician", "Reception,Clinician");
Records<Consultation>("consultations", "Clinician", "Clinician");
Records<Medicine>("medicines", "Clinician,Pharmacy", "Pharmacy");
Records<Prescription>("prescriptions", "Clinician,Pharmacy", "Clinician");
Records<Bill>("bills", "Finance", "Finance");
Records<Payment>("payments", "Finance", "Finance");
api.MapPost("/dispense/{id:int}", async (int id, Hospital h, ClaimsPrincipal user) =>
{
    var rx = h.List<Prescription>().SingleOrDefault(x => x.Id == id) ?? throw new RuleException("Unknown prescription.");
    rx.Dispensed = true;
    await h.Save(rx, Actor(user));
    return rx;
}).RequireAuthorization(p => p.RequireRole("Admin","Pharmacy"));
app.Run();

void Records<T>(string path, string readers, string writers) where T : class, IRecord
{
    api.MapGet("/" + path, (Hospital h) => h.List<T>()).RequireAuthorization(p => p.RequireRole(("Admin," + readers).Split(',')));
    api.MapPost("/" + path, async (T item, Hospital h, ClaimsPrincipal user) =>
    {
        if (item is Prescription { Dispensed: true }) throw new RuleException("Use the dispensing action.");
        await h.Save(item, Actor(user));
        return item;
    }).RequireAuthorization(p => p.RequireRole(("Admin," + writers).Split(',')));
}
static int Actor(ClaimsPrincipal user) => int.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
static string Stamp(Staff staff) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(staff.PasswordHash)));
static async Task<IResult> Login(HttpContext ctx, Staff staff)
{
    var identity = new ClaimsIdentity(new Claim[] {
        new(ClaimTypes.NameIdentifier, staff.Id.ToString()), new(ClaimTypes.Role, staff.Role), new("stamp", Stamp(staff))
    }, "hospital");
    await ctx.SignInAsync("hospital", new ClaimsPrincipal(identity));
    return Results.Ok(staff);
}
record Credentials(string Email, string Password, string? Name);
record Account(Staff Staff, string? Password);
class Passwords : IPasswords
{
    readonly PasswordHasher<Staff> hasher = new();
    public string Hash(Staff staff, string password) => hasher.HashPassword(staff, password);
    public bool Verify(Staff staff, string password) => hasher.VerifyHashedPassword(staff, staff.PasswordHash, password) != PasswordVerificationResult.Failed;
}
