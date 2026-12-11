using ChargebackCore.Data;
using ChargebackCore.Services;
using ChargebackWeb.Components;
using ChargebackWeb.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();
builder.Services.AddScoped<ToastService>();

// --- Authorization altyapısı ---
// Kullanıcı/rol bilgisi ayrı, küçük bir SQLite veritabanında (users.db) tutuluyor.
// Diğer veriler (transactions, thresholds, api-keys...) hâlâ JSON dosyalarında — bu
// bilinçli bir kapsam daraltması, sadece giriş/yetki için minimum altyapı.
builder.Services.AddCascadingAuthenticationState();

builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlite($"Data Source={SharedDataPaths.UsersDbPath}"));

builder.Services.AddIdentity<ApplicationUser, IdentityRole>(options =>
    {
        // Prototip: gerçek kullanım deneyimini yavaşlatan varsayılan kuralları gevşetiyoruz.
        options.Password.RequireNonAlphanumeric = false;
        options.Password.RequireUppercase = false;
        options.Password.RequireDigit = true;
        options.Password.RequiredLength = 6;
        options.SignIn.RequireConfirmedAccount = false;
    })
    .AddEntityFrameworkStores<ApplicationDbContext>()
    .AddDefaultTokenProviders();

builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/login";
    options.AccessDeniedPath = "/erisim-yok";
    options.ExpireTimeSpan = TimeSpan.FromDays(14);
    options.SlidingExpiration = true;
});

// Login/Ayarlar dışındaki tüm sayfalar giriş yapmış olmayı gerektirir (aşağıdaki
// fallback policy). Belirli sayfalar (Login) [AllowAnonymous] ile bundan muaf tutulur;
// role-özel kısıtlamalar (örn. Ayarlar -> sadece Yönetici) ilgili @page'te tanımlanır.
builder.Services.AddAuthorization(options =>
{
    options.FallbackPolicy = new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();
});

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();

app.UseStaticFiles();
app.UseAntiforgery();

app.UseAuthentication();
app.UseAuthorization();

// İlk açılışta veritabanını oluştur, rolleri ve varsayılan yönetici hesabını tohumla.
using (var scope = app.Services.CreateScope())
{
    await IdentitySeed.EnsureSeededAsync(scope.ServiceProvider);
}

// Login/Logout: bilinçli olarak düz HTTP POST endpoint'leri olarak tanımlandı (Blazor
// interaktif bileşeni değil) — çünkü kimlik doğrulama çerezini yazmak için gerçek bir
// HTTP response gerekir, SignalR devresi üzerinden bu yapılamaz.
app.MapPost("/Account/Login", async (HttpContext ctx, SignInManager<ApplicationUser> signInManager) =>
{
    var form = await ctx.Request.ReadFormAsync();
    var username = form["username"].ToString();
    var password = form["password"].ToString();
    var returnUrl = form["returnUrl"].ToString();

    var result = await signInManager.PasswordSignInAsync(username, password, isPersistent: true, lockoutOnFailure: false);
    if (result.Succeeded)
    {
        return Results.LocalRedirect(string.IsNullOrWhiteSpace(returnUrl) ? "/" : returnUrl);
    }

    return Results.LocalRedirect("/login?error=1");
}).AllowAnonymous();

app.MapPost("/Account/Logout", async (SignInManager<ApplicationUser> signInManager) =>
{
    await signInManager.SignOutAsync();
    return Results.LocalRedirect("/login");
}).AllowAnonymous();

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
