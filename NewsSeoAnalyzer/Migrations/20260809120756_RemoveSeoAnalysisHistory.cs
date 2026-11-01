using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NewsSeoAnalyzer.Migrations
{
    /// <inheritdoc />
    public partial class RemoveSeoAnalysisHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SeoAnalysisHistory");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SeoAnalysisHistory",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    NewsId = table.Column<int>(type: "int", nullable: false),
                    AnalyzedDate = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ContentScore = table.Column<int>(type: "int", nullable: false),
                    MetaScore = table.Column<int>(type: "int", nullable: false),
                    Recommendations = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    StructuredDataScore = table.Column<int>(type: "int", nullable: false),
                    TechnicalScore = table.Column<int>(type: "int", nullable: false),
                    TotalScore = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SeoAnalysisHistory", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SeoAnalysisHistory_News_NewsId",
                        column: x => x.NewsId,
                        principalTable: "News",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SeoAnalysisHistory_NewsId",
                table: "SeoAnalysisHistory",
                column: "NewsId");
        }
    }
}
