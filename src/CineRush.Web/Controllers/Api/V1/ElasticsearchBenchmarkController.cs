using System.Text;
using System.Text.Json;
using Asp.Versioning;
using CineRush.Domain.Constants;
using CineRush.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CineRush.Web.Controllers.Api.V1;

/// <summary>
/// Local-only Elasticsearch benchmark endpoints (Benchmark #4: Postgres FTS/pg_trgm vs Elasticsearch on >=100k rows).
/// Disabled automatically in production when 'Elasticsearch:Url' is empty.
/// </summary>
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/benchmark/elasticsearch")]
[Produces("application/json")]
public sealed class ElasticsearchBenchmarkController : ControllerBase
{
    private const string IndexName = "cinerush_movies";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly CineRushDbContext _db;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IConfiguration _configuration;

    public ElasticsearchBenchmarkController(
        CineRushDbContext db,
        IHttpClientFactory httpClientFactory,
        IConfiguration configuration)
    {
        _db = db;
        _httpClientFactory = httpClientFactory;
        _configuration = configuration;
    }

    [HttpPost("reindex")]
    [Authorize(Policy = AuthPolicies.RequireAdmin)]
    public async Task<IActionResult> ReindexAllMovies(CancellationToken cancellationToken)
    {
        var esUrl = _configuration["Elasticsearch:Url"]?.TrimEnd('/');
        if (string.IsNullOrWhiteSpace(esUrl))
            return Problem(statusCode: 503, title: "Elasticsearch Disabled", detail: "Set Elasticsearch__Url=http://localhost:9200 (local benchmark only).");

        var client = _httpClientFactory.CreateClient("ElasticsearchLocal");

        // Recreate index cleanly with lightweight analyzer mapping
        await client.DeleteAsync($"{esUrl}/{IndexName}", cancellationToken);
        var mappingJson = """
            {
              "settings": { "number_of_shards": 1, "number_of_replicas": 0 },
              "mappings": {
                "properties": {
                  "id": { "type": "keyword" },
                  "title": { "type": "text" },
                  "slug": { "type": "keyword" },
                  "director": { "type": "text" },
                  "castList": { "type": "text" },
                  "status": { "type": "keyword" },
                  "releaseDate": { "type": "date" }
                }
              }
            }
            """;

        using var createRes = await client.PutAsync(
            $"{esUrl}/{IndexName}",
            new StringContent(mappingJson, Encoding.UTF8, "application/json"),
            cancellationToken);
        createRes.EnsureSuccessStatusCode();

        // Stream & bulk-index in batches of 2000 rows to keep memory low
        const int batchSize = 2000;
        var totalIndexed = 0;
        Guid? lastId = null;

        while (true)
        {
            var query = _db.Movies.AsNoTracking().OrderBy(m => m.Id).AsQueryable();
            if (lastId.HasValue)
            {
                var cursor = lastId.Value;
                query = query.Where(m => m.Id.CompareTo(cursor) > 0);
            }

            var batch = await query
                .Take(batchSize)
                .Select(m => new
                {
                    m.Id,
                    m.Title,
                    m.Slug,
                    m.Director,
                    m.CastList,
                    Status = m.Status.ToString(),
                    ReleaseDate = m.ReleaseDate.ToString("yyyy-MM-dd")
                })
                .ToListAsync(cancellationToken);

            if (batch.Count == 0)
                break;

            var sb = new StringBuilder(batch.Count * 220);
            foreach (var doc in batch)
            {
                sb.Append("{\"index\":{\"_index\":\"").Append(IndexName).Append("\",\"_id\":\"").Append(doc.Id).Append("\"}}\n");
                sb.Append(JsonSerializer.Serialize(doc, JsonOptions)).Append('\n');
            }

            using var bulkRes = await client.PostAsync(
                $"{esUrl}/_bulk",
                new StringContent(sb.ToString(), Encoding.UTF8, "application/x-ndjson"),
                cancellationToken);
            bulkRes.EnsureSuccessStatusCode();

            totalIndexed += batch.Count;
            lastId = batch[^1].Id;
        }

        await client.PostAsync($"{esUrl}/{IndexName}/_refresh", null, cancellationToken);
        return Ok(new { index = IndexName, indexedCount = totalIndexed });
    }

    [HttpGet("search")]
    [AllowAnonymous]
    public async Task<IActionResult> Search(
        [FromQuery] string q,
        [FromQuery] int pageSize = 12,
        CancellationToken cancellationToken = default)
    {
        var esUrl = _configuration["Elasticsearch:Url"]?.TrimEnd('/');
        if (string.IsNullOrWhiteSpace(esUrl))
            return Problem(statusCode: 503, title: "Elasticsearch Disabled", detail: "Set Elasticsearch__Url=http://localhost:9200 (local benchmark only).");

        if (string.IsNullOrWhiteSpace(q))
            return BadRequest(new ProblemDetails { Title = "Missing Query", Detail = "Query parameter 'q' is required." });

        pageSize = Math.Clamp(pageSize, 1, 50);
        var client = _httpClientFactory.CreateClient("ElasticsearchLocal");

        var searchPayload = new
        {
            size = pageSize,
            query = new
            {
                multi_match = new
                {
                    query = q.Trim(),
                    fields = new[] { "title^3", "director^2", "castList" },
                    fuzziness = "AUTO"
                }
            }
        };

        using var res = await client.PostAsync(
            $"{esUrl}/{IndexName}/_search",
            new StringContent(JsonSerializer.Serialize(searchPayload, JsonOptions), Encoding.UTF8, "application/json"),
            cancellationToken);

        res.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync(cancellationToken));

        var tookMs = doc.RootElement.GetProperty("took").GetInt64();
        var hitsElem = doc.RootElement.GetProperty("hits");
        var totalHits = hitsElem.GetProperty("total").GetProperty("value").GetInt64();
        var items = hitsElem.GetProperty("hits")
            .EnumerateArray()
            .Select(h => h.GetProperty("_source"))
            .Select(s => new
            {
                id = s.GetProperty("id").GetString(),
                title = s.GetProperty("title").GetString(),
                slug = s.GetProperty("slug").GetString(),
                director = s.GetProperty("director").GetString(),
                releaseDate = s.GetProperty("releaseDate").GetString()
            })
            .ToArray();

        return Ok(new { engine = "Elasticsearch", tookMs, totalHits, items });
    }
}
