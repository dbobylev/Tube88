using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bot.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTelegramChatIdAndDeliveryCompletion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "telegram_chat_id",
                table: "summary_requests",
                type: "bigint",
                nullable: true);

            migrationBuilder.Sql(
                """
                UPDATE summary_requests
                SET telegram_chat_id = CASE
                    WHEN telegram_user_id ~ '^-?[0-9]+$' THEN telegram_user_id::bigint
                    ELSE 0
                END;
                """);

            migrationBuilder.AlterColumn<long>(
                name: "telegram_chat_id",
                table: "summary_requests",
                type: "bigint",
                nullable: false,
                oldClrType: typeof(long),
                oldType: "bigint",
                oldNullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "telegram_chat_id",
                table: "summary_requests");
        }
    }
}
