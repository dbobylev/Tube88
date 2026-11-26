using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bot.Persistence.Migrations
{
    public partial class AddVideoMetadata : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "channel_title",
                table: "summary_requests",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "video_title",
                table: "summary_requests",
                type: "text",
                nullable: true);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "channel_title", table: "summary_requests");
            migrationBuilder.DropColumn(name: "video_title", table: "summary_requests");
        }
    }
}
