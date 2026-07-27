using Microsoft.AspNetCore.Identity;

namespace Fincheck.Infrastructure.Identity;

public class ApplicationUser : IdentityUser
{
    public string? DisplayName { get; set; }
    public Guid? DefaultTenantId { get; set; }
}
