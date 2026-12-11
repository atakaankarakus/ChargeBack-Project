using System;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ChargebackCore.Data;

// Uygulama ilk açıldığında: veritabanını oluşturur/migration'ları uygular, "Operatör" ve
// "Yönetici" rollerini tanımlar, ve hiç kullanıcı yoksa (ilk kurulum) rastgele şifreli bir
// yönetici hesabı açar. Şifreyi konsola yazdırıyoruz çünkü prototipte e-posta gönderimi yok.
public static class IdentitySeed
{
    public const string AdminRole = "Yönetici";
    public const string OperatorRole = "Operatör";

    private const string DefaultAdminUserName = "admin";
    private const string LetterChars = "abcdefghjkmnpqrstuvwxyz";
    private const string DigitChars = "23456789";

    // Identity'nin parola politikasını (Program.cs: en az 1 harf + 1 rakam, 6+ karakter)
    // karşılayan, kriptografik olarak güvenli rastgele bir parola üretir (12 karakter).
    // En az bir harf ve bir rakamı baştan garanti edip kalanını karışık dolduruyoruz,
    // sonra karıştırıyoruz ki ilk karakterler hep sabit bir kalıpta olmasın.
    private static string GenerateRandomPassword()
    {
        const string allChars = LetterChars + DigitChars;
        var chars = new char[12];
        chars[0] = LetterChars[RandomNumberGenerator.GetInt32(LetterChars.Length)];
        chars[1] = DigitChars[RandomNumberGenerator.GetInt32(DigitChars.Length)];
        for (var i = 2; i < chars.Length; i++)
        {
            chars[i] = allChars[RandomNumberGenerator.GetInt32(allChars.Length)];
        }

        for (var i = chars.Length - 1; i > 0; i--)
        {
            var j = RandomNumberGenerator.GetInt32(i + 1);
            (chars[i], chars[j]) = (chars[j], chars[i]);
        }

        return new string(chars);
    }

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

            var generatedPassword = GenerateRandomPassword();
            var result = await userManager.CreateAsync(admin, generatedPassword);
            if (result.Succeeded)
            {
                await userManager.AddToRoleAsync(admin, AdminRole);

                Console.WriteLine("=================================================");
                Console.WriteLine(" İlk kullanıcı otomatik oluşturuldu:");
                Console.WriteLine($"   Kullanıcı adı : {DefaultAdminUserName}");
                Console.WriteLine($"   Şifre         : {generatedPassword}");
                Console.WriteLine("   Rol           : Yönetici");
                Console.WriteLine(" Bu şifre sadece bu ilk kurulumda üretildi ve hiçbir yerde saklanmıyor —");
                Console.WriteLine(" not al. Giriş yaptıktan sonra değiştirmen önerilir.");
                Console.WriteLine("=================================================");
            }
        }
    }
}
