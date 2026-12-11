/* CineRush lightweight vanilla JS enhancements (light-first theme toggle, sticky header hairline, tooltips, cold-start helper) */
(() => {
  "use strict";

  const THEME_KEY = "cinerush_theme";
  const THEME_CYCLE = ["light", "dark", "system"];

  function resolveTheme(pref) {
    if (pref === "system") {
      return window.matchMedia && window.matchMedia("(prefers-color-scheme: dark)").matches
        ? "dark"
        : "light";
    }
    return pref === "dark" ? "dark" : "light";
  }

  function applyTheme(pref) {
    const normalizedPref = THEME_CYCLE.includes(pref) ? pref : "light";
    const resolved = resolveTheme(normalizedPref);
    document.documentElement.setAttribute("data-bs-theme", resolved);
    document.documentElement.setAttribute("data-theme-pref", normalizedPref);

    const computedBg =
      window.getComputedStyle(document.documentElement).getPropertyValue("--cr-bg").trim() ||
      (resolved === "dark" ? "#0a0a0a" : "#fdfdfd");

    const metaTheme = document.querySelector('meta[name="theme-color"]');
    if (metaTheme) {
      metaTheme.setAttribute("content", computedBg);
    }

    const toggleBtn = document.getElementById("themeToggleBtn");
    if (toggleBtn) {
      const isDark = resolved === "dark";
      const labelMap = {
        light: "Giao diện: Sáng (nhấn để chuyển Tối)",
        dark: "Giao diện: Tối (nhấn để theo Hệ thống)",
        system: "Giao diện: Theo hệ thống (nhấn để chuyển Sáng)",
      };
      toggleBtn.setAttribute("aria-pressed", String(isDark));
      toggleBtn.setAttribute("data-theme-pref", normalizedPref);
      toggleBtn.setAttribute("title", labelMap[normalizedPref]);
      toggleBtn.setAttribute("aria-label", labelMap[normalizedPref]);
      const sunIcon = toggleBtn.querySelector("[data-icon-sun]");
      const moonIcon = toggleBtn.querySelector("[data-icon-moon]");
      if (sunIcon) sunIcon.classList.toggle("d-none", !isDark);
      if (moonIcon) moonIcon.classList.toggle("d-none", isDark);
    }

    window.dispatchEvent(
      new CustomEvent("cinerush:theme-changed", {
        detail: { theme: resolved, preference: normalizedPref },
      })
    );
  }

  function initThemeToggle() {
    let savedPref = "light";
    try {
      savedPref = window.localStorage.getItem(THEME_KEY) || "light";
    } catch {
      savedPref = "light";
    }
    applyTheme(savedPref);

    if (window.matchMedia) {
      const mq = window.matchMedia("(prefers-color-scheme: dark)");
      mq.addEventListener?.("change", () => {
        const currentPref = document.documentElement.getAttribute("data-theme-pref") || "light";
        if (currentPref === "system") {
          applyTheme("system");
        }
      });
    }

    const toggleBtn = document.getElementById("themeToggleBtn");
    if (!toggleBtn) return;

    toggleBtn.addEventListener("click", () => {
      const currentPref = document.documentElement.getAttribute("data-theme-pref") || "light";
      const nextIdx = (THEME_CYCLE.indexOf(currentPref) + 1) % THEME_CYCLE.length;
      const nextPref = THEME_CYCLE[nextIdx];
      applyTheme(nextPref);
      try {
        window.localStorage.setItem(THEME_KEY, nextPref);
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
