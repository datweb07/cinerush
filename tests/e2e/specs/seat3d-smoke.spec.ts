import { test, expect } from "@playwright/test";

test.describe("3D Auditorium WebGL Smoke & 2D Fallback", () => {
  test("1. WebGL2 3D mode renders non-blank canvas within draw-call/triangle budget and handles 20 POV switches", async ({
    page,
  }) => {
    await page.goto("/Account/Login");
    await page.fill('input[name="Email"]', "customer@cinerush.local");
    await page.fill('input[name="Password"]', "Customer@123456");
    await page.click('button[type="submit"]');
    await expect(page).not.toHaveURL(/\/Account\/Login/);

    await page.goto("/Movies");
    await page.locator('a[href^="/phim/"]').first().click();
    const firstShowtime = page.locator('a[href*="/Bookings/SelectSeats"]').first();
    test.skip((await firstShowtime.count()) === 0, "No active showtime seeded.");

    await firstShowtime.click();
    await expect(page.locator("#seatSelectionApp")).toBeVisible();

    const btn3d = page.locator("#btnMode3d");
    test.skip((await btn3d.count()) === 0, "3D feature flag disabled.");

    await btn3d.click();
    const canvas = page.locator("#seat3dStage canvas");
    await expect(canvas).toBeVisible({ timeout: 15000 });

    const box = await canvas.boundingBox();
    expect(box).not.toBeNull();
    expect(box!.width).toBeGreaterThan(250);
    expect(box!.height).toBeGreaterThan(200);

    // Verify draw calls < 60, triangles < 150k, and 20 POV seat transitions without crash
    const perf = await page.evaluate(() => {
      const ctrl = (
        window as unknown as {
          __cinerushSeat3d?: {
            skipIntro(): void;
            flyToSeatByCode(code: string, instant?: boolean): boolean;
            flyToOverview(): void;
            getStats(): { triangles: number; drawCalls: number };
          };
        }
      ).__cinerushSeat3d;

      if (!ctrl) return null;
      ctrl.skipIntro();
      const codes = ["A1", "A4", "B2", "C5", "D4", "E4", "F4", "A2", "B5", "C3"];
      for (let i = 0; i < 20; i++) {
        ctrl.flyToSeatByCode(codes[i % codes.length], true);
      }
      const stats = ctrl.getStats();
      ctrl.flyToOverview();
      return stats;
    });

    expect(perf).not.toBeNull();
    expect(perf!.drawCalls).toBeGreaterThan(0);
    expect(perf!.drawCalls).toBeLessThan(60);
    expect(perf!.triangles).toBeGreaterThan(0);
    expect(perf!.triangles).toBeLessThan(150000);
  });

  test("2. Disabling WebGL2 cleanly falls back to 2D seat map with full booking interactivity", async ({
    page,
  }) => {
    await page.addInitScript(() => {
      const orig = HTMLCanvasElement.prototype.getContext;
      HTMLCanvasElement.prototype.getContext = function (
        this: HTMLCanvasElement,
        type: string,
        ...args: unknown[]
      ) {
        if (type === "webgl2" || type === "webgl") return null;
        return orig.apply(this, [type, ...args] as Parameters<typeof orig>);
      } as typeof HTMLCanvasElement.prototype.getContext;
    });

    await page.goto("/Account/Login");
    await page.fill('input[name="Email"]', "customer@cinerush.local");
    await page.fill('input[name="Password"]', "Customer@123456");
    await page.click('button[type="submit"]');

    await page.goto("/Movies");
    await page.locator('a[href^="/phim/"]').first().click();
    const firstShowtime = page.locator('a[href*="/Bookings/SelectSeats"]').first();
    test.skip((await firstShowtime.count()) === 0, "No active showtime seeded.");

    await firstShowtime.click();
    await expect(page.locator("#seatSelectionApp")).toBeVisible();
    await expect(page.locator("#seat2dWrapper")).toBeVisible();

    const btn3d = page.locator("#btnMode3d");
    if ((await btn3d.count()) > 0) {
      await btn3d.click();
      // Must stay on 2D when WebGL2 is unavailable
      await expect(page.locator("#seat2dWrapper")).toBeVisible();
    }

    const firstAvailSeat = page.locator('.seat[data-state="available"]').first();
    if ((await firstAvailSeat.count()) > 0) {
      await firstAvailSeat.click();
      await expect(firstAvailSeat).toHaveAttribute("data-state", "selected");
      await expect(page.locator("#btnHoldSeats")).toBeEnabled();
    }
  });
});
