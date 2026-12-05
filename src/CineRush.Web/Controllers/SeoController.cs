using System.Text;
using System.Xml.Linq;
using CineRush.Application.Common.Interfaces;
using CineRush.Domain.Enums;
using CineRush.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CineRush.Web.Controllers;

[AllowAnonymous]
public sealed class SeoController : Controller
{
    private readonly CineRushDbContext _db;
    private readonly ICacheService _cache;

    public SeoController(CineRushDbContext db, ICacheService cache)
    {
        _db = db;
        _cache = cache;
    }

    [HttpGet("/robots.txt")]
    [ResponseCache(Duration = 3600)]
    public IActionResult Robots()
    {
        var baseUrl = $"{Request.Scheme}://{Request.Host}";
        var sb = new StringBuilder();
        sb.AppendLine("User-agent: *");
        sb.AppendLine("Allow: /");
        sb.AppendLine("Disallow: /Admin/");
        sb.AppendLine("Disallow: /Staff/");
        sb.AppendLine("Disallow: /Account/");
        sb.AppendLine("Disallow: /Bookings/");
        sb.AppendLine("Disallow: /api/");
        sb.AppendLine($"Sitemap: {baseUrl}/sitemap.xml");
        return Content(sb.ToString(), "text/plain", Encoding.UTF8);
    }

    [HttpGet("/sitemap.xml")]
    public async Task<IActionResult> Sitemap(CancellationToken ct = default)
    {
        var baseUrl = $"{Request.Scheme}://{Request.Host}";
        var xml = await _cache.GetOrCreateAsync(
            $"seo:sitemap:{baseUrl}",
            async token => await BuildSitemapXmlAsync(baseUrl, token),
            TimeSpan.FromMinutes(10),
            ct);

        return Content(xml, "application/xml", Encoding.UTF8);
    }

    private async Task<string> BuildSitemapXmlAsync(string baseUrl, CancellationToken ct)
    {
        XNamespace ns = "http://www.sitemaps.org/schemas/sitemap/0.9";
        var urlset = new XElement(ns + "urlset");

        void AddUrl(string path, string changeFreq, string priority, DateTimeOffset? lastMod = null)
        {
            var el = new XElement(ns + "url",
                new XElement(ns + "loc", $"{baseUrl}{path}"),
                new XElement(ns + "changefreq", changeFreq),
                new XElement(ns + "priority", priority));
            if (lastMod.HasValue)
                el.Add(new XElement(ns + "lastmod", lastMod.Value.UtcDateTime.ToString("yyyy-MM-dd")));
            urlset.Add(el);
        }

        AddUrl("/", "daily", "1.0");
        AddUrl("/Movies", "daily", "0.9");
        AddUrl("/Cinemas", "weekly", "0.8");
        AddUrl("/faq", "monthly", "0.6");
        AddUrl("/lien-he", "monthly", "0.5");

        var movies = await _db.Movies.AsNoTracking()
            .Where(m => m.Status == MovieStatus.NowShowing || m.Status == MovieStatus.ComingSoon)
            .Select(m => new { m.Slug, LastMod = m.UpdatedAt ?? m.CreatedAt })
            .ToListAsync(ct);

        foreach (var m in movies)
            AddUrl($"/phim/{m.Slug}", "daily", "0.8", m.LastMod);

        var cinemas = await _db.Cinemas.AsNoTracking()
            .Where(c => c.IsActive)
            .Select(c => new { c.Id, LastMod = c.UpdatedAt ?? c.CreatedAt })
            .ToListAsync(ct);

        foreach (var c in cinemas)
            AddUrl($"/Cinemas/Details/{c.Id}", "weekly", "0.7", c.LastMod);

        var pages = await _db.CmsPages.AsNoTracking()
            .Where(p => p.IsPublished)
            .Select(p => new { p.Slug, LastMod = p.UpdatedAt ?? p.CreatedAt })
            .ToListAsync(ct);

        foreach (var p in pages)
            AddUrl($"/trang/{p.Slug}", "monthly", "0.5", p.LastMod);

        var doc = new XDocument(new XDeclaration("1.0", "utf-8", "yes"), urlset);
        return doc.ToString();
    }
}
