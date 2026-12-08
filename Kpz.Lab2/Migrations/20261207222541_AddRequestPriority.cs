using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kpz.Lab2.Migrations
{
    /// <inheritdoc />
    public partial class AddRequestPriority : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Priority",
                table: "ServiceRequests",
                type: "nvarchar(10)",
                maxLength: 10,
                nullable: false,
                // Наявні заявки отримують звичайний пріоритет (згенеровано було "").
                defaultValue: "Normal");

            migrationBuilder.CreateIndex(
                name: "IX_ServiceRequests_Status_Priority",
                table: "ServiceRequests",
                columns: new[] { "Status", "Priority" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ServiceRequests_Status_Priority",
                table: "ServiceRequests");

            migrationBuilder.DropColumn(
                name: "Priority",
                table: "ServiceRequests");
        }
    }
}
