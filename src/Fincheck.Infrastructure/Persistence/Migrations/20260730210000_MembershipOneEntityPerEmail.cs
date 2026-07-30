using Fincheck.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fincheck.Infrastructure.Persistence.Migrations;

/// <summary>
/// Historical: created unique email index for 1:1 mode.
/// Runtime sync via <c>SyncMembershipOneEntityPerUserIndexAsync</c> creates/drops based on Tenancy options.
/// </summary>
[DbContext(typeof(FincheckDbContext))]
[Migration("20260730210000_MembershipOneEntityPerEmail")]
public partial class MembershipOneEntityPerEmail : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Intentionally empty — index ownership moved to runtime Tenancy sync so
        // AllowMultipleEntitiesPerUser=true (production default) does not leave a blocking unique index.
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
    }
}
