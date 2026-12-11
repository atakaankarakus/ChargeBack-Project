using Microsoft.AspNetCore.Identity;

namespace ChargebackCore.Data;

// ASP.NET Core Identity'nin standart kullanıcı modeli (IdentityUser) — kullanıcı adı,
// şifre hash'i, e-posta gibi alanları zaten içeriyor. DisplayName, arayüzde
// "Kim giriş yaptı" göstermek için eklediğimiz tek ek alan.
public class ApplicationUser : IdentityUser
{
    public string DisplayName { get; set; } = "";
}
