using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using NewsSeoAnalyzer.Data;

#nullable disable

namespace NewsSeoAnalyzer.Migrations
{
    [DbContext(typeof(ApplicationDbContext))]
    [Migration("20260806120000_AddSeoHistoryAndUrlUniqueness")]
    public class AddSeoHistoryAndUrlUniqueness : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ContentSeoScore",
                table: "News",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MetaSeoScore",
                table: "News",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NormalizedUrl",
                table: "News",
                type: "nvarchar(2048)",
                maxLength: 2048,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "StructuredDataSeoScore",
                table: "News",
                type: "int",
                nullable: true);

            migrationBuilder.Sql("""
                WITH ExistingUrls AS
                (
                    SELECT Id, Url,
                           ROW_NUMBER() OVER (
                               PARTITION BY LOWER(CASE WHEN RIGHT(Url, 1) = '/' THEN LEFT(Url, LEN(Url) - 1) ELSE Url END)
                               ORDER BY Id) AS RowNumber
                    FROM News
                )
                UPDATE News
                SET NormalizedUrl = LOWER(
                    CASE WHEN RIGHT(ExistingUrls.Url, 1) = '/'
                         THEN LEFT(ExistingUrls.Url, LEN(ExistingUrls.Url) - 1)
                         ELSE ExistingUrls.Url END)
                FROM News
                INNER JOIN ExistingUrls ON ExistingUrls.Id = News.Id
                WHERE ExistingUrls.RowNumber = 1;
                """);

            migrationBuilder.CreateTable(
                name: "SeoAnalysisHistory",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    NewsId = table.Column<int>(type: "int", nullable: false),
                    TotalScore = table.Column<int>(type: "int", nullable: false),
                    ContentScore = table.Column<int>(type: "int", nullable: false),
                    MetaScore = table.Column<int>(type: "int", nullable: false),
                    StructuredDataScore = table.Column<int>(type: "int", nullable: false),
                    Recommendations = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    AnalyzedDate = table.Column<DateTime>(type: "datetime2", nullable: false)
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
                name: "IX_News_NormalizedUrl",
                table: "News",
                column: "NormalizedUrl",
                unique: true,
                filter: "[NormalizedUrl] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_SeoAnalysisHistory_NewsId",
                table: "SeoAnalysisHistory",
                column: "NewsId");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "SeoAnalysisHistory");
            migrationBuilder.DropIndex(name: "IX_News_NormalizedUrl", table: "News");
            migrationBuilder.DropColumn(name: "ContentSeoScore", table: "News");
            migrationBuilder.DropColumn(name: "MetaSeoScore", table: "News");
            migrationBuilder.DropColumn(name: "NormalizedUrl", table: "News");
            migrationBuilder.DropColumn(name: "StructuredDataSeoScore", table: "News");
        }
    }
}
