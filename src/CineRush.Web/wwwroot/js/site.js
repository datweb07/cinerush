/* CineRush lightweight vanilla JS enhancements (theme toggle, hero slider, tooltips, cold-start helper) */
(() => {
  "use strict";

  const THEME_KEY = "cinerush_theme";

  function applyTheme(theme) {
    const resolved = theme === "light" ? "light" : "dark";
    document.documentElement.setAttribute("data-bs-theme", resolved);

    const toggleBtn = document.getElementById("themeToggleBtn");
    if (toggleBtn) {
      const isDark = resolved === "dark";
      toggleBtn.setAttribute("aria-pressed", String(!isDark));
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
    const current = document.documentElement.getAttribute("data-bs-theme") || "dark";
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

  function initHeroSlider() {
    const slider = document.getElementById("heroSlider");
    if (!slider) return;

    const slides = Array.from(slider.querySelectorAll(".cr-hero-slide"));
    const dots = Array.from(slider.querySelectorAll(".cr-hero-dot"));
    const prevBtn = slider.querySelector("[data-hero-prev]");
    const nextBtn = slider.querySelector("[data-hero-next]");

    if (slides.length <= 1) return;

    let activeIndex = 0;
    let timer = null;
    const reducedMotion = window.matchMedia("(prefers-reduced-motion: reduce)").matches;

    function goTo(index) {
      activeIndex = (index + slides.length) % slides.length;
      slides.forEach((slide, idx) => {
        const isActive = idx === activeIndex;
        slide.classList.toggle("is-active", isActive);
        slide.setAttribute("aria-hidden", String(!isActive));
      });
      dots.forEach((dot, idx) => {
        const isActive = idx === activeIndex;
        dot.classList.toggle("is-active", isActive);
        dot.setAttribute("aria-selected", String(isActive));
      });
    }

    function stopAuto() {
      if (timer !== null) {
        window.clearInterval(timer);
        timer = null;
      }
    }

    function startAuto() {
      if (reducedMotion) return;
      stopAuto();
      timer = window.setInterval(() => goTo(activeIndex + 1), 6500);
    }

    if (prevBtn) {
      prevBtn.addEventListener("click", () => {
        goTo(activeIndex - 1);
        startAuto();
      });
    }
    if (nextBtn) {
      nextBtn.addEventListener("click", () => {
        goTo(activeIndex + 1);
        startAuto();
      });
    }
    dots.forEach((dot, idx) => {
      dot.addEventListener("click", () => {
        goTo(idx);
        startAuto();
      });
    });

    slider.addEventListener("mouseenter", stopAuto);
    slider.addEventListener("mouseleave", startAuto);
    slider.addEventListener("focusin", stopAuto);
    slider.addEventListener("focusout", startAuto);
    slider.addEventListener("keydown", (ev) => {
      if (ev.key === "ArrowLeft") {
        goTo(activeIndex - 1);
        startAuto();
      } else if (ev.key === "ArrowRight") {
        goTo(activeIndex + 1);
        startAuto();
      }
    });

    startAuto();
  }

  function initPromoCopyButtons() {
    document.querySelectorAll("[data-copy-code]").forEach((btn) => {
      btn.addEventListener("click", async () => {
        const code = btn.getAttribute("data-copy-code");
        if (!code) return;
        const originalText = btn.textContent;
        try {
          await navigator.clipboard.writeText(code);
          btn.textContent = "Đã sao chép!";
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
    initHeroSlider();
    initPromoCopyButtons();
    initTooltips();
    initColdStartIndicator();
    initCookieConsent();
    registerPwaServiceWorker();
  });
})();
