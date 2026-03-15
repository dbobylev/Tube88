using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Bot.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddLastRequestLogView : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE VIEW vw_last_request_log AS
                SELECT
                    level,
                    component,
                    message,
                    details_json
                FROM trace_logs t
                WHERE t.trace_id = (
                    SELECT trace_id
                    FROM summary_requests s
                    ORDER BY created_at DESC
                    LIMIT 1
                )
                ORDER BY id;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP VIEW IF EXISTS vw_last_request_log;
                """);
        }
    }
}
