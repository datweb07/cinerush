/* CineRush lightweight vanilla JS enhancements (light-first theme toggle, sticky header hairline, tooltips, cold-start helper) */
(() => {
  "use strict";

  const THEME_KEY = "cinerush_theme";

  function applyTheme(theme) {
    const resolved = theme === "dark" ? "dark" : "light";
    document.documentElement.setAttribute("data-bs-theme", resolved);

    const metaTheme = document.querySelector('meta[name="theme-color"]');
    if (metaTheme) {
      metaTheme.setAttribute("content", resolved === "dark" ? "#131314" : "#ffffff");
    }

    const toggleBtn = document.getElementById("themeToggleBtn");
    if (toggleBtn) {
      const isDark = resolved === "dark";
      toggleBtn.setAttribute("aria-pressed", String(isDark));
      toggleBtn.setAttribute(
        "title",
        isDark ? "Chuyển sang giao diện sáng" : "Chuyển sang giao diện tối"
      );
      const sunIcon = toggleBtn.querySelector("[data-icon-sun]");
      const moonIcon = toggleBtn.querySelector("[data-icon-moon]");
      if (sunIcon) sunIcon.classList.toggle("d-none", !isDark);
      if (moonIcon) moonIcon.classList.toggle("d-none", isDark);
    }
  }

  function initThemeToggle() {
    const current = document.documentElement.getAttribute("data-bs-theme") || "light";
    applyTheme(current);

    const toggleBtn = document.getElementById("themeToggleBtn");
    if (!toggleBtn) return;

    toggleBtn.addEventListener("click", () => {
      const next =
        document.documentElement.getAttribute("data-bs-theme") === "dark" ? "light" : "dark";
      applyTheme(next);
      try {
        window.localStorage.setItem(THEME_KEY, next);
      } catch {
        // Ignore storage restrictions
      }
    });
  }

  function initStickyHeaderBorder() {
    const header = document.getElementById("siteHeader");
    if (!header) return;

    const update = () => {
      header.classList.toggle("is-scrolled", window.scrollY > 4);
    };

    update();
    window.addEventListener("scroll", update, { passive: true });
  }

  function initPromoCopyButtons() {
    document.querySelectorAll("[data-copy-code]").forEach((btn) => {
      btn.addEventListener("click", async () => {
        const code = btn.getAttribute("data-copy-code");
        if (!code) return;
        const originalText = btn.textContent;
        try {
          await navigator.clipboard.writeText(code);
          btn.textContent = "Đã sao chép";
          window.setTimeout(() => {
            btn.textContent = originalText;
          }, 1800);
        } catch {
          btn.textContent = code;
        }
      });
    });
  }

  function initTooltips() {
    if (typeof window.bootstrap === "undefined" || !window.bootstrap.Tooltip) return;
    document.querySelectorAll('[data-bs-toggle="tooltip"]').forEach((el) => {
      new window.bootstrap.Tooltip(el);
    });
  }

  function initColdStartIndicator() {
    const banner = document.getElementById("coldStartBanner");
    if (!banner) return;

    let slowTimer = null;

    function armSlowNavigationNotice() {
      if (slowTimer !== null) window.clearTimeout(slowTimer);
      slowTimer = window.setTimeout(() => {
        banner.classList.remove("d-none");
      }, 2500);
    }

    function clearSlowNotice() {
      if (slowTimer !== null) {
        window.clearTimeout(slowTimer);
        slowTimer = null;
      }
      banner.classList.add("d-none");
    }

    document.addEventListener("click", (ev) => {
      const link = ev.target instanceof Element ? ev.target.closest("a[href]") : null;
      if (!link) return;
      const href = link.getAttribute("href") || "";
      if (
        href.startsWith("#") ||
        href.startsWith("javascript:") ||
        link.hasAttribute("target") ||
        ev.metaKey ||
        ev.ctrlKey
      ) {
        return;
      }
      armSlowNavigationNotice();
    });

    window.addEventListener("pageshow", clearSlowNotice);
  }

  function initCookieConsent() {
    const banner = document.getElementById("cookieConsentBanner");
    const btn = document.getElementById("btnAcceptCookies");
    if (!banner || !btn) return;
    try {
      if (localStorage.getItem("cinerush_cookie_consent") === "1") return;
      banner.classList.remove("d-none");
      btn.addEventListener("click", () => {
        localStorage.setItem("cinerush_cookie_consent", "1");
        banner.classList.add("d-none");
      });
    } catch {
      // Ignore storage errors
    }
  }

  function registerPwaServiceWorker() {
    if ("serviceWorker" in navigator) {
      window.addEventListener("load", () => {
        navigator.serviceWorker.register("/sw.js").catch(() => {
          // Non-fatal
        });
      });
    }
  }

  document.addEventListener("DOMContentLoaded", () => {
    initThemeToggle();
    initStickyHeaderBorder();
    initPromoCopyButtons();
    initTooltips();
    initColdStartIndicator();
    initCookieConsent();
    registerPwaServiceWorker();
  });
})();
