using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace ChargebackCore.Data;

// Identity'nin kullanıcı/rol tablolarını (AspNetUsers, AspNetRoles, AspNetUserRoles vb.)
// tutan veritabanı bağlamı. Diğer verilerimiz (transactions, thresholds...) hâlâ JSON
// dosyalarında — bu DbContext SADECE authorization için, kapsamı bilinçli olarak dar tutuldu.
public class ApplicationDbContext : IdentityDbContext<ApplicationUser>
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : base(options)
    {
    }
}
