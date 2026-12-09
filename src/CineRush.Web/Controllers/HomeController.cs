using System.Diagnostics;
using CineRush.Application.Movies.Interfaces;
using CineRush.Web.Models;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace CineRush.Web.Controllers;

public class HomeController : Controller
{
    private readonly IMovieCatalogService _catalogService;
    private readonly IWebHostEnvironment _environment;

    public HomeController(IMovieCatalogService catalogService, IWebHostEnvironment environment)
    {
        _catalogService = catalogService;
        _environment = environment;
    }

    public async Task<IActionResult> Index(CancellationToken cancellationToken = default)
    {
        var homeData = await _catalogService.GetHomePageDataAsync(cancellationToken);
        return View(homeData);
    }

    public IActionResult Privacy() => View();

    [HttpGet("/dev/styleguide")]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult StyleGuide()
    {
        if (!_environment.IsDevelopment())
            return NotFound();

        return View();
    }

    [HttpGet("/Home/StatusCode/{code:int}")]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult StatusCodePage(int code)
    {
        var originalPath = HttpContext.Features.Get<IStatusCodeReExecuteFeature>()?.OriginalPath;
        var (title, description) = code switch
        {
            403 => (
                "Không có quyền truy cập",
                "Tài khoản của bạn chưa được cấp quyền truy cập vào trang này."),
            404 => (
                "Không tìm thấy trang",
                "Đường dẫn bạn truy cập không tồn tại hoặc nội dung đã được di chuyển."),
            503 => (
                "Hệ thống đang bảo trì",
                "CineRush đang nâng cấp hệ thống để phục vụ bạn tốt hơn. Vui lòng quay lại sau ít phút."),
            _ => (
                "Đã xảy ra sự cố",
                "Hệ thống gặp sự cố tạm thời khi xử lý yêu cầu của bạn. Vui lòng thử lại sau.")
        };

        Response.StatusCode = code;
        return View("StatusCode", new StatusCodeViewModel(code, title, description, originalPath));
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
