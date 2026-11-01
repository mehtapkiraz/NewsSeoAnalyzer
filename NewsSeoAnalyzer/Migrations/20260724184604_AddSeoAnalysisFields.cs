using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NewsSeoAnalyzer.Migrations
{
    /// <inheritdoc />
    public partial class AddSeoAnalysisFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "SeoAnalyzedDate",
                table: "News",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SeoRecommendations",
                table: "News",
                type: "nvarchar(max)",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "SeoAnalyzedDate",
                table: "News");

            migrationBuilder.DropColumn(
                name: "SeoRecommendations",
                table: "News");
        }
    }
}
