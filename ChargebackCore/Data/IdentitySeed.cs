using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ChargebackCore.Data;

// Uygulama ilk açıldığında: veritabanını oluşturur/migration'ları uygular, "Operatör" ve
// "Yönetici" rollerini tanımlar, ve hiç kullanıcı yoksa (ilk kurulum) varsayılan bir
// yönetici hesabı açar. Şifreyi konsola yazdırıyoruz çünkü prototipte e-posta gönderimi yok.
public static class IdentitySeed
{
    public const string AdminRole = "Yönetici";
    public const string OperatorRole = "Operatör";

    private const string DefaultAdminUserName = "admin";
    private const string DefaultAdminPassword = "Admin123!";

    public static async Task EnsureSeededAsync(IServiceProvider services)
    {
        var db = services.GetRequiredService<ApplicationDbContext>();
        await db.Database.EnsureCreatedAsync();

        var roleManager = services.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var role in new[] { AdminRole, OperatorRole })
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                await roleManager.CreateAsync(new IdentityRole(role));
            }
        }

        var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();
        if (!userManager.Users.Any())
        {
            var admin = new ApplicationUser
            {
                UserName = DefaultAdminUserName,
                Email = "admin@chargemind.local",
                DisplayName = "Yönetici",
                EmailConfirmed = true
            };

            var result = await userManager.CreateAsync(admin, DefaultAdminPassword);
            if (result.Succeeded)
            {
                await userManager.AddToRoleAsync(admin, AdminRole);

                Console.WriteLine("=================================================");
                Console.WriteLine(" İlk kullanıcı otomatik oluşturuldu:");
                Console.WriteLine($"   Kullanıcı adı : {DefaultAdminUserName}");
                Console.WriteLine($"   Şifre         : {DefaultAdminPassword}");
                Console.WriteLine("   Rol           : Yönetici");
                Console.WriteLine(" Giriş yaptıktan sonra bu şifreyi değiştirmen önerilir.");
                Console.WriteLine("=================================================");
            }
        }
    }
}
