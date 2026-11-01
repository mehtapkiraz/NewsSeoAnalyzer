using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NewsSeoAnalyzer.Migrations
{
    /// <inheritdoc />
    public partial class ExpandSeoAndPageSpeedMetrics : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "TechnicalScore",
                table: "SeoAnalysisHistory",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<double>(
                name: "CumulativeLayoutShift",
                table: "News",
                type: "float",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "LargestContentfulPaintMs",
                table: "News",
                type: "float",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PageSpeedAccessibilityScore",
                table: "News",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PageSpeedBestPracticesScore",
                table: "News",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PageSpeedPerformanceScore",
                table: "News",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PageSpeedSeoScore",
                table: "News",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "TechnicalSeoScore",
                table: "News",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "TotalBlockingTimeMs",
                table: "News",
                type: "float",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "TechnicalScore",
                table: "SeoAnalysisHistory");

            migrationBuilder.DropColumn(
                name: "CumulativeLayoutShift",
                table: "News");

            migrationBuilder.DropColumn(
                name: "LargestContentfulPaintMs",
                table: "News");

            migrationBuilder.DropColumn(
                name: "PageSpeedAccessibilityScore",
                table: "News");

            migrationBuilder.DropColumn(
                name: "PageSpeedBestPracticesScore",
                table: "News");

            migrationBuilder.DropColumn(
                name: "PageSpeedPerformanceScore",
                table: "News");

            migrationBuilder.DropColumn(
                name: "PageSpeedSeoScore",
                table: "News");

            migrationBuilder.DropColumn(
                name: "TechnicalSeoScore",
                table: "News");

            migrationBuilder.DropColumn(
                name: "TotalBlockingTimeMs",
                table: "News");
        }
    }
}
