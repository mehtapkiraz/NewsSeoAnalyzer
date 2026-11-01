using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NewsSeoAnalyzer.Migrations
{
    /// <inheritdoc />
    public partial class AddAiFieldsToNews : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "AiAnalyzedDate",
                table: "News",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AiEvaluation",
                table: "News",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AiKeywords",
                table: "News",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AiMetaDescription",
                table: "News",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AiRecommendations",
                table: "News",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AiSuggestedTitle",
                table: "News",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AiAnalyzedDate",
                table: "News");

            migrationBuilder.DropColumn(
                name: "AiEvaluation",
                table: "News");

            migrationBuilder.DropColumn(
                name: "AiKeywords",
                table: "News");

            migrationBuilder.DropColumn(
                name: "AiMetaDescription",
                table: "News");

            migrationBuilder.DropColumn(
                name: "AiRecommendations",
                table: "News");

            migrationBuilder.DropColumn(
                name: "AiSuggestedTitle",
                table: "News");
        }
    }
}
