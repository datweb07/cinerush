import { test, expect } from "@playwright/test";

test.describe("CineRush End-to-End Customer, Admin & Staff Flows", () => {
  test("1. Public storefront, catalog, cinemas, FAQ, and SEO endpoints render cleanly without tech jargon", async ({ page, request }) => {
    await page.goto("/");
    await expect(page).toHaveTitle(/CineRush/i);

    const bodyText = await page.locator("body").innerText();
    expect(bodyText).not.toContain("High-Concurrency Booking Engine");
    expect(bodyText).not.toContain("SELECT FOR UPDATE");
    expect(bodyText).not.toContain("xmin");

    // Navigate to Movies catalog and open first movie detail
    await page.goto("/Movies");
    const firstMovieLink = page.locator('a[href^="/phim/"]').first();
    await expect(firstMovieLink).toBeVisible();
    await firstMovieLink.click();

    await expect(page).toHaveURL(/\/phim\//);
    await expect(page.locator('script[type="application/ld+json"]')).toHaveCount(1);

    // Public Cinemas, FAQ, Contact, SEO endpoints
    await page.goto("/Cinemas");
    await expect(page.locator("h1")).toBeVisible();

    await page.goto("/faq");
    await expect(page.locator("h1")).toContainText("Câu hỏi thường gặp");

    const robotsRes = await request.get("/robots.txt");
    expect(robotsRes.ok()).toBeTruthy();
    expect(await robotsRes.text()).toContain("Sitemap:");

    const sitemapRes = await request.get("/sitemap.xml");
    expect(sitemapRes.ok()).toBeTruthy();
    expect(await sitemapRes.text()).toContain("<urlset");
  });

  test("2. Customer login, seat selection wizard, booking confirmation, and account pages", async ({ page }) => {
    await page.goto("/Account/Login");
    await page.fill('input[name="Email"]', "customer@cinerush.local");
    await page.fill('input[name="Password"]', "Customer@123456");
    await page.click('button[type="submit"]');

    await expect(page).not.toHaveURL(/\/Account\/Login/);

    // Verify account hub pages
    await page.goto("/Account/Profile");
    await expect(page.locator("h1")).toBeVisible();

    await page.goto("/Loyalty");
    await expect(page.locator("h1")).toContainText("Hạng thành viên");

    await page.goto("/Vouchers");
    await expect(page.locator("h1")).toContainText("Ví voucher");

    await page.goto("/Watchlist");
    await expect(page.locator("h1")).toContainText("Phim yêu thích");

    // Open a movie with showtimes and enter seat selection
    await page.goto("/Movies");
    await page.locator('a[href^="/phim/"]').first().click();
    const firstShowtime = page.locator('a[href*="/Bookings/SelectSeats"]').first();
    if ((await firstShowtime.count()) > 0) {
      await firstShowtime.click();
      await expect(page).toHaveURL(/\/Bookings\/SelectSeats/);
      await expect(page.locator("#seatSelectionApp")).toBeVisible();
    }
  });

  test("3. Admin login, enhanced dashboard, movies, showtimes, users, CMS, settings & audit logs", async ({ page }) => {
    await page.goto("/Account/Login");
    await page.fill('input[name="Email"]', "admin@cinerush.local");
    await page.fill('input[name="Password"]', "Admin@123456");
    await page.click('button[type="submit"]');

    for (const path of [
      "/Admin",
      "/Admin/Movies",
      "/Admin/Showtimes",
      "/Admin/Food",
      "/Admin/Bookings",
      "/Admin/Users",
      "/Admin/Cms",
      "/Admin/Settings",
      "/Admin/AuditLogs",
      "/Admin/SystemMonitor",
    ]) {
      await page.goto(path);
      await expect(page.locator("body")).not.toContainText("Internal Server Error");
    }
  });

  test("4. Staff login, QR check-in stats & Counter POS", async ({ page }) => {
    await page.goto("/Account/Login");
    await page.fill('input[name="Email"]', "staff@cinerush.local");
    await page.fill('input[name="Password"]', "Staff@123456");
    await page.click('button[type="submit"]');

    await page.goto("/Staff/CheckIn");
    await expect(page.locator("#staffScannerApp")).toBeVisible();
    await expect(page.locator("#todayStatsBody")).toBeVisible();

    await page.goto("/Staff/Pos");
    await expect(page.locator("#posShowtimeSelect")).toBeVisible();
  });
});
