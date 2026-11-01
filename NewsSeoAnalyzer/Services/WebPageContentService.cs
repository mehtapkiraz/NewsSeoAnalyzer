using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using HtmlAgilityPack;
using Microsoft.EntityFrameworkCore;
using NewsSeoAnalyzer.Data;
using NewsSeoAnalyzer.Models;

namespace NewsSeoAnalyzer.Services
{
    // Kaynak haber sayfasındaki görünür Title, Description ve ana Content alanlarını çıkarır.
    public class WebPageContentService
    {
        private readonly IWebPageDownloader _pageDownloader;
        private readonly ApplicationDbContext _context;

        public WebPageContentService(
            HttpClient httpClient,
            ApplicationDbContext context)
        {
            _pageDownloader = new WebPageDownloader(httpClient);
            _context = context;
        }

        // Sayfayı indirir, analiz eder ve bulunan ön yüz içeriğini haber kaydına yazar.
        public async Task FetchAndSaveContentAsync(
            int newsId,
            CancellationToken cancellationToken = default)
        {
            var news = await _context.News
                .FirstOrDefaultAsync(x => x.Id == newsId, cancellationToken);

            if (news == null)
            {
                throw new Exception("İçeriği alınacak haber bulunamadı.");
            }

            if (string.IsNullOrWhiteSpace(news.Url))
            {
                throw new Exception("Haberin URL adresi bulunamadı.");
            }

            var html = await _pageDownloader.DownloadAsync(
                news.Url, cancellationToken: cancellationToken);

            var contentAnalysis = AnalyzeArticleContent(html);
            var content = contentAnalysis.Text;

            if (string.IsNullOrWhiteSpace(content))
            {
                throw new Exception(
                    "Sayfada haber içeriği tespit edilemedi.");
            }

            news.Content = content;

            await _context.SaveChangesAsync(cancellationToken);
        }

        // Haber sitelerindeki yaygın HTML yapılarını deneyerek en güçlü içerik adayını seçer.
        public static ArticleContentAnalysis AnalyzeArticleContent(
            string html)
        {
            var document = new HtmlDocument();
            document.LoadHtml(html);

            var visibleTitle = CleanText(document.DocumentNode.SelectSingleNode("//main//h1 | //article//h1 | //h1")?.InnerText ?? "");
            var visibleDescriptionNode = document.DocumentNode.SelectSingleNode(
                "//*[contains(concat(' ', normalize-space(@class), ' '), ' spot ') or " +
                "contains(translate(@class,'ABCDEFGHIJKLMNOPQRSTUVWXYZ','abcdefghijklmnopqrstuvwxyz'),'lead') or " +
                "contains(translate(@class,'ABCDEFGHIJKLMNOPQRSTUVWXYZ','abcdefghijklmnopqrstuvwxyz'),'summary') or " +
                "contains(translate(@class,'ABCDEFGHIJKLMNOPQRSTUVWXYZ','abcdefghijklmnopqrstuvwxyz'),'description')]");
            var visibleDescription = CleanText(visibleDescriptionNode?.InnerText ?? "");

            RemoveUnwantedNodes(document);

            // İlk olarak doğrudan article etiketi aranır.
            var articleNode =
                document.DocumentNode.SelectSingleNode("//article");

            if (articleNode != null)
            {
                var articleText =
                    ExtractParagraphText(articleNode);

                if (articleText.Length >= 200)
                {
                    return CreateAnalysis(
                        articleNode,
                        articleText,
                        visibleTitle,
                        visibleDescription);
                }
            }

            // Haber sitelerinde sık kullanılan class ve id alanları.
            var possibleContentNodes =
                document.DocumentNode.SelectNodes(
                    "//*[contains(" +
                    "translate(@class," +
                    "'ABCDEFGHIJKLMNOPQRSTUVWXYZ'," +
                    "'abcdefghijklmnopqrstuvwxyz')," +
                    "'article-content')" +
                    " or contains(" +
                    "translate(@class," +
                    "'ABCDEFGHIJKLMNOPQRSTUVWXYZ'," +
                    "'abcdefghijklmnopqrstuvwxyz')," +
                    "'news-content')" +
                    " or contains(" +
                    "translate(@class," +
                    "'ABCDEFGHIJKLMNOPQRSTUVWXYZ'," +
                    "'abcdefghijklmnopqrstuvwxyz')," +
                    "'detail-content')" +
                    " or contains(" +
                    "translate(@class," +
                    "'ABCDEFGHIJKLMNOPQRSTUVWXYZ'," +
                    "'abcdefghijklmnopqrstuvwxyz')," +
                    "'story-content')" +
                    " or contains(" +
                    "translate(@class," +
                    "'ABCDEFGHIJKLMNOPQRSTUVWXYZ'," +
                    "'abcdefghijklmnopqrstuvwxyz')," +
                    "'content-body')" +
                    " or contains(" +
                    "translate(@id," +
                    "'ABCDEFGHIJKLMNOPQRSTUVWXYZ'," +
                    "'abcdefghijklmnopqrstuvwxyz')," +
                    "'article-content')" +
                    " or contains(" +
                    "translate(@id," +
                    "'ABCDEFGHIJKLMNOPQRSTUVWXYZ'," +
                    "'abcdefghijklmnopqrstuvwxyz')," +
                    "'news-content')]");

            if (possibleContentNodes != null)
            {
                var bestContent = string.Empty;
                HtmlNode? bestContentNode = null;

                foreach (var node in possibleContentNodes)
                {
                    var candidate =
                        ExtractParagraphText(node);

                    if (candidate.Length > bestContent.Length)
                    {
                        bestContent = candidate;
                        bestContentNode = node;
                    }
                }

                if (bestContent.Length >= 200 &&
                    bestContentNode != null)
                {
                    return CreateAnalysis(
                        bestContentNode,
                        bestContent,
                        visibleTitle,
                        visibleDescription);
                }
            }

            // Son çare olarak main etiketi kontrol edilir.
            var mainNode =
                document.DocumentNode.SelectSingleNode("//main");

            if (mainNode != null)
            {
                var mainText =
                    ExtractParagraphText(mainNode);

                if (mainText.Length >= 200)
                {
                    return CreateAnalysis(
                        mainNode,
                        mainText,
                        visibleTitle,
                        visibleDescription);
                }
            }

            // Sayfadaki en uzun paragraf grubunu bulmaya çalışır.
            var paragraphNodes =
                document.DocumentNode.SelectNodes("//p");

            if (paragraphNodes == null)
            {
                return new ArticleContentAnalysis { VisibleTitle = visibleTitle, VisibleDescription = visibleDescription };
            }

            var paragraphs = paragraphNodes
                .Select(x => CleanText(x.InnerText))
                .Where(x => x.Length >= 40)
                .ToList();

            return new ArticleContentAnalysis
            {
                Text = string.Join(
                    Environment.NewLine + Environment.NewLine,
                    paragraphs),
                ParagraphCount = paragraphs.Count,
                VisibleTitle = visibleTitle,
                VisibleDescription = visibleDescription
            };
        }

        private static ArticleContentAnalysis CreateAnalysis(
            HtmlNode containerNode,
            string text,
            string visibleTitle,
            string visibleDescription)
        {
            var paragraphCount = containerNode
                .SelectNodes(".//p")?
                .Count(x => CleanText(x.InnerText).Length >= 20) ?? 0;

            var headingCount = containerNode
                .SelectNodes(".//h2 | .//h3")?
                .Count ?? 0;

            var linkCount = containerNode
                .SelectNodes(".//a[@href]")?
                .Count ?? 0;

            var imageNodes = containerNode
                .SelectNodes(".//img")?
                .ToList() ?? new List<HtmlNode>();

            var imagesWithAltCount = imageNodes.Count(x =>
                !string.IsNullOrWhiteSpace(
                    x.GetAttributeValue(
                        "alt",
                        string.Empty)));

            return new ArticleContentAnalysis
            {
                Text = text,
                VisibleTitle = visibleTitle,
                VisibleDescription = visibleDescription,
                ParagraphCount = paragraphCount,
                HeadingCount = headingCount,
                LinkCount = linkCount,
                ImageCount = imageNodes.Count,
                ImagesWithAltCount = imagesWithAltCount
            };
        }

        private static string ExtractParagraphText(
            HtmlNode containerNode)
        {
            var paragraphNodes =
                containerNode.SelectNodes(".//p");

            if (paragraphNodes == null)
            {
                return CleanText(containerNode.InnerText);
            }

            var paragraphs = paragraphNodes
                .Select(x => CleanText(x.InnerText))
                .Where(x => x.Length >= 20)
                .ToList();

            return string.Join(
                Environment.NewLine + Environment.NewLine,
                paragraphs);
        }

        // Menü, reklam, script ve benzeri ana haber metnine ait olmayan düğümleri temizler.
        private static void RemoveUnwantedNodes(
            HtmlDocument document)
        {
            var unwantedNodes =
                document.DocumentNode.SelectNodes(
                    "//script | //style | //noscript | //nav | " +
                    "//footer | //header | //form | //button | " +
                    "//aside | //iframe");

            if (unwantedNodes == null)
            {
                return;
            }

            foreach (var node in unwantedNodes.ToList())
            {
                node.Remove();
            }
        }

        private static string CleanText(string? text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return string.Empty;
            }

            var cleanText = WebUtility.HtmlDecode(text);

            cleanText = Regex.Replace(
                cleanText,
                @"\s+",
                " ");

            return cleanText.Trim();
        }
    }
}
