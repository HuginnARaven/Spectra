using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Spectra.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AllowUnlimitedAnalyticsRetentionDays : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_SubscriptionPlan_AnalyticsRetentionDays_Min",
                table: "SubscriptionPlans");

            migrationBuilder.AddCheckConstraint(
                name: "CK_SubscriptionPlan_AnalyticsRetentionDays_Min",
                table: "SubscriptionPlans",
                sql: "\"AnalyticsRetentionDays\" >= -1");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_SubscriptionPlan_AnalyticsRetentionDays_Min",
                table: "SubscriptionPlans");

            migrationBuilder.AddCheckConstraint(
                name: "CK_SubscriptionPlan_AnalyticsRetentionDays_Min",
                table: "SubscriptionPlans",
                sql: "\"AnalyticsRetentionDays\" >= 0");
        }
    }
}
