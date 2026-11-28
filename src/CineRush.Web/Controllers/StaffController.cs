using CineRush.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CineRush.Web.Controllers;

[Authorize(Policy = AuthPolicies.RequireStaffOrAdmin)]
public sealed class StaffController : Controller
{
    [HttpGet]
    public IActionResult CheckIn() => View();

    [HttpGet]
    public IActionResult SystemPerformance() => View();
}
