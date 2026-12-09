import { getMoviesByCursor, suggestMovies } from "../api/movieApi";
import { showToast } from "../components/toast";
import type { MovieSuggestionDto, MovieSummaryDto } from "../types/movie";
import { escapeHtml } from "../utils/format";

const FILTER_STORAGE_KEY = "cinerush_movie_filters";
const RECENT_STORAGE_KEY = "cinerush_recently_viewed";

interface RecentMovieItem {
  slug: string;
  title: string;
  poster: string;
  meta: string;
}

function ageBadgeClass(label: string): string {
  const norm = (label || "P").trim().toUpperCase();
  switch (norm) {
    case "K":
      return "cr-age-k";
    case "T13":
    case "C13":
      return "cr-age-t13";
    case "T16":
    case "C16":
      return "cr-age-t16";
    case "T18":
    case "C18":
      return "cr-age-t18";
    default:
      return "cr-age-p";
  }
}

function renderMovieCardHtml(movie: MovieSummaryDto): string {
  const primaryGenre = movie.genres.length > 0 ? movie.genres[0] : "Điện ảnh";
  const ratingLabel = (movie.ratingLabel || "P").trim().toUpperCase();
  const metaLine = `${primaryGenre} · ${movie.durationMinutes} phút · ${ratingLabel}`;
  const posterHtml = movie.posterUrl
    ? `<img src="${escapeHtml(movie.posterUrl)}" alt="Poster phim ${escapeHtml(movie.title)}" loading="lazy" decoding="async" />`
    : `<div class="cr-poster-fallback">
         <span class="fw-medium px-2">${escapeHtml(movie.title)}</span>
         <span class="small mt-1">${movie.durationMinutes} phút</span>
       </div>`;

  return `
    <div class="col">
      <article class="cr-movie-card">
        <a href="/phim/${encodeURIComponent(movie.slug)}" class="cr-movie-link">
          <div class="cr-movie-poster-wrap">
            ${posterHtml}
          </div>
          <div class="cr-movie-body">
            <h3 class="cr-movie-title">${escapeHtml(movie.title)}</h3>
            <p class="cr-movie-meta mb-0" title="${escapeHtml(metaLine)}">${escapeHtml(metaLine)}</p>
          </div>
        </a>
      </article>
    </div>
  `;
}

function initFilterPersistence(): void {
  const form = document.getElementById("movieFilterForm") as HTMLFormElement | null;
  const resetBtn = document.getElementById("btnResetMovieFilters") as HTMLButtonElement | null;
  if (!form) return;

  const persistableKeys = ["genre", "ratingLabel", "format", "language", "timeOfDay", "sortBy"];

  // Restore saved filters only when visiting /Movies with no query string
  if (window.location.search === "") {
    try {
      const raw = window.localStorage.getItem(FILTER_STORAGE_KEY);
      if (raw) {
        const saved = JSON.parse(raw) as Record<string, string>;
        const qs = new URLSearchParams();
        for (const key of persistableKeys) {
          if (saved[key]) qs.set(key, saved[key]);
        }
        if (qs.toString().length > 0) {
          window.location.replace(`${window.location.pathname}?${qs.toString()}`);
          return;
        }
      }
    } catch {
      // Ignore storage errors
    }
  }

  form.addEventListener("submit", () => {
    try {
      const data = new FormData(form);
      const saved: Record<string, string> = {};
      for (const key of persistableKeys) {
        const val = String(data.get(key) ?? "").trim();
        if (val) saved[key] = val;
      }
      if (Object.keys(saved).length > 0) {
        window.localStorage.setItem(FILTER_STORAGE_KEY, JSON.stringify(saved));
      } else {
        window.localStorage.removeItem(FILTER_STORAGE_KEY);
      }
    } catch {
      // Ignore storage errors
    }
  });

  if (resetBtn) {
    resetBtn.addEventListener("click", () => {
      try {
        window.localStorage.removeItem(FILTER_STORAGE_KEY);
      } catch {
        // Ignore storage errors
      }
      window.location.href = "/Movies";
    });
  }
}

function initRecentlyViewed(): void {
  const section = document.getElementById("recentlyViewedSection");
  const rail = document.getElementById("recentlyViewedRail");
  const clearBtn = document.getElementById("btnClearRecentlyViewed");
  if (!section || !rail) return;

  try {
    const raw = window.localStorage.getItem(RECENT_STORAGE_KEY);
    if (!raw) return;
    const items = JSON.parse(raw) as RecentMovieItem[];
    if (!Array.isArray(items) || items.length === 0) return;

    rail.innerHTML = items
      .slice(0, 8)
      .map((item) => {
        const posterHtml = item.poster
          ? `<img src="${escapeHtml(item.poster)}" alt="Poster phim ${escapeHtml(item.title)}" loading="lazy" decoding="async" />`
          : `<div class="cr-poster-fallback"><span class="fw-medium px-2">${escapeHtml(item.title)}</span></div>`;
        return `
          <article class="cr-movie-card">
            <a href="/phim/${encodeURIComponent(item.slug)}" class="cr-movie-link">
              <div class="cr-movie-poster-wrap">${posterHtml}</div>
              <div class="cr-movie-body">
                <h3 class="cr-movie-title">${escapeHtml(item.title)}</h3>
                <p class="cr-movie-meta mb-0" title="${escapeHtml(item.meta)}">${escapeHtml(item.meta)}</p>
              </div>
            </a>
          </article>
        `;
      })
      .join("");

    section.classList.remove("d-none");

    if (clearBtn) {
      clearBtn.addEventListener("click", () => {
        window.localStorage.removeItem(RECENT_STORAGE_KEY);
        section.classList.add("d-none");
        rail.innerHTML = "";
      });
    }
  } catch {
    // Ignore storage errors
  }
}

function initAutocomplete(): void {
  const input = document.getElementById("movieSearchInput") as HTMLInputElement | null;
  const menu = document.getElementById("movieSuggestList") as HTMLDivElement | null;
  if (!input || !menu) return;

  let debounceTimer: number | null = null;
  let activeAbort: AbortController | null = null;
  let activeIndex = -1;
  let items: MovieSuggestionDto[] = [];

  function closeMenu(): void {
    menu!.classList.add("d-none");
    menu!.innerHTML = "";
    input!.setAttribute("aria-expanded", "false");
    activeIndex = -1;
    items = [];
  }

  function highlightActive(): void {
    const links = Array.from(menu!.querySelectorAll<HTMLAnchorElement>(".cr-suggest-item"));
    links.forEach((el, idx) => {
      el.classList.toggle("is-active", idx === activeIndex);
      el.setAttribute("aria-selected", String(idx === activeIndex));
    });
  }

  function renderSuggestions(list: MovieSuggestionDto[]): void {
    items = list;
    activeIndex = -1;
    if (list.length === 0) {
      closeMenu();
      return;
    }

    menu!.innerHTML = list
      .map(
        (m) => `
      <a href="/phim/${encodeURIComponent(m.slug)}" class="cr-suggest-item" role="option" aria-selected="false">
        <div class="flex-grow-1 min-w-0">
          <div class="fw-medium text-truncate">${escapeHtml(m.title)}</div>
          <div class="small text-secondary">${escapeHtml(m.format)} &middot; ${m.durationMinutes} phút</div>
        </div>
        <span class="cr-age-badge ${ageBadgeClass(m.ratingLabel)}">${escapeHtml(m.ratingLabel)}</span>
      </a>`
      )
      .join("");

    menu!.classList.remove("d-none");
    input!.setAttribute("aria-expanded", "true");
  }

  input.addEventListener("input", () => {
    const term = input.value.trim();
    if (debounceTimer !== null) window.clearTimeout(debounceTimer);
    if (activeAbort) activeAbort.abort();

    if (term.length < 2) {
      closeMenu();
      return;
    }

    debounceTimer = window.setTimeout(async () => {
      activeAbort = new AbortController();
      const res = await suggestMovies(term, 6, activeAbort.signal);
      if (res.ok && res.data) {
        renderSuggestions(res.data);
      }
    }, 220);
  });

  input.addEventListener("keydown", (ev) => {
    if (menu.classList.contains("d-none") || items.length === 0) return;

    if (ev.key === "ArrowDown") {
      ev.preventDefault();
      activeIndex = (activeIndex + 1) % items.length;
      highlightActive();
    } else if (ev.key === "ArrowUp") {
      ev.preventDefault();
      activeIndex = (activeIndex - 1 + items.length) % items.length;
      highlightActive();
    } else if (ev.key === "Enter" && activeIndex >= 0) {
      ev.preventDefault();
      const chosen = items[activeIndex];
      if (chosen) {
        window.location.href = `/phim/${encodeURIComponent(chosen.slug)}`;
      }
    } else if (ev.key === "Escape") {
      closeMenu();
    }
  });

  document.addEventListener("click", (ev) => {
    if (!(ev.target instanceof Node)) return;
    if (!input.contains(ev.target) && !menu.contains(ev.target)) {
      closeMenu();
    }
  });
}

function initLoadMore(): void {
  const btn = document.getElementById("btnLoadMoreMovies") as HTMLButtonElement | null;
  const grid = document.getElementById("moviesGrid") as HTMLDivElement | null;
  if (!btn || !grid) return;

  btn.addEventListener("click", async () => {
    const cursor = btn.dataset.nextCursor ?? "";
    if (!cursor) return;

    btn.disabled = true;
    const originalText = btn.textContent ?? "Xem thêm phim";
    btn.textContent = "Đang tải thêm...";

    const res = await getMoviesByCursor({
      cursor,
      status: btn.dataset.status || undefined,
      search: btn.dataset.search || undefined,
      genre: btn.dataset.genre || undefined,
      ratingLabel: btn.dataset.rating || undefined,
      language: btn.dataset.language || undefined,
      format: btn.dataset.format || undefined,
      timeOfDay: btn.dataset.timeOfDay || undefined,
      city: btn.dataset.city || undefined,
      pageSize: 12,
    });

    if (!res.ok || !res.data) {
      btn.disabled = false;
      btn.textContent = originalText;
      showToast("Không thể tải thêm phim", "Vui lòng thử lại sau ít giây.", "warning");
      return;
    }

    for (const movie of res.data.items) {
      grid.insertAdjacentHTML("beforeend", renderMovieCardHtml(movie));
    }

    if (res.data.hasMore && res.data.nextCursor) {
      btn.dataset.nextCursor = res.data.nextCursor;
      btn.disabled = false;
      btn.textContent = originalText;
    } else {
      btn.remove();
    }
  });
}

document.addEventListener("DOMContentLoaded", () => {
  initFilterPersistence();
  initRecentlyViewed();
  initAutocomplete();
  initLoadMore();
});
