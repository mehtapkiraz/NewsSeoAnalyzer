using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NewsSeoAnalyzer.Migrations
{
    /// <inheritdoc />
    public partial class OptimizeDashboardLatestNews : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_News_CreatedDate",
                table: "News",
                column: "CreatedDate",
                descending: new bool[0]);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_News_CreatedDate",
                table: "News");
        }
    }
}
