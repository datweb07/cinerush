using System.Globalization;
using CineRush.Application.Common.Localization;

namespace CineRush.UnitTests.Localization;

public class JsonMessageLocalizerTests
{
    private static string ResolveWebMessagesDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "src", "CineRush.Web", "messages");
            if (Directory.Exists(candidate))
                return candidate;

            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate src/CineRush.Web/messages directory from test base path.");
    }

    [Fact]
    public void MessageCatalogs_ViAndEn_HaveCompleteKeyParityAndNonEmptyValues()
    {
        var localizer = new JsonMessageLocalizer(ResolveWebMessagesDirectory());
        var vi = localizer.GetCatalog("vi");
        var en = localizer.GetCatalog("en");

        Assert.NotEmpty(vi);
        Assert.NotEmpty(en);

        var missingInEn = vi.Keys.Except(en.Keys, StringComparer.OrdinalIgnoreCase).ToList();
        var missingInVi = en.Keys.Except(vi.Keys, StringComparer.OrdinalIgnoreCase).ToList();

        Assert.True(missingInEn.Count == 0, $"Keys present in messages/vi but missing in messages/en: {string.Join(", ", missingInEn)}");
        Assert.True(missingInVi.Count == 0, $"Keys present in messages/en but missing in messages/vi: {string.Join(", ", missingInVi)}");

        Assert.All(vi, kv => Assert.False(string.IsNullOrWhiteSpace(kv.Value), $"Empty vi value for key '{kv.Key}'"));
        Assert.All(en, kv => Assert.False(string.IsNullOrWhiteSpace(kv.Value), $"Empty en value for key '{kv.Key}'"));
    }

    [Fact]
    public void Localizer_ResolvesVietnameseAndEnglishBasedOnCurrentUICulture()
    {
        var localizer = new JsonMessageLocalizer(ResolveWebMessagesDirectory());
        var originalCulture = CultureInfo.CurrentUICulture;

        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo("vi-VN");
            Assert.Equal("vi", localizer.CurrentLanguage);
            Assert.Equal("Phim đang chiếu", localizer["home.nowShowingTitle"]);
            Assert.Equal("Hệ thống rạp CineRush", localizer["home.cinemasTitle"]);

            CultureInfo.CurrentUICulture = new CultureInfo("en-US");
            Assert.Equal("en", localizer.CurrentLanguage);
            Assert.Equal("Now Showing", localizer["home.nowShowingTitle"]);
            Assert.Equal("CineRush Cinemas", localizer["home.cinemasTitle"]);
            Assert.Equal("3 halls", localizer.Format("home.auditoriumCount", 3));
        }
        finally
        {
            CultureInfo.CurrentUICulture = originalCulture;
        }
    }

    [Fact]
    public void Localizer_UnsupportedLanguage_FallsBackToVietnamese_AndMissingKeyReturnsKey()
    {
        var localizer = new JsonMessageLocalizer(ResolveWebMessagesDirectory());

        Assert.Equal("Phim", localizer.GetForLanguage("fr", "nav.movies"));
        Assert.Equal("vi-VN", JsonMessageLocalizer.ToCultureCode("ja-JP"));
        Assert.Equal("en-US", JsonMessageLocalizer.ToCultureCode("en"));
        Assert.Equal("missing.unknown.key", localizer.GetForLanguage("en", "missing.unknown.key"));
    }
}
