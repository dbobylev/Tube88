using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bot.Persistence.Migrations
{
    public partial class AddTelegramRequestMessageIds : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "telegram_ack_message_id",
                table: "summary_requests",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "telegram_source_message_id",
                table: "summary_requests",
                type: "integer",
                nullable: true);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "telegram_ack_message_id", table: "summary_requests");
            migrationBuilder.DropColumn(name: "telegram_source_message_id", table: "summary_requests");
        }
    }
}
