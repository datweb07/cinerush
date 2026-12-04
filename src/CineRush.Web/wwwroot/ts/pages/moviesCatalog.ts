import { getMoviesByCursor, suggestMovies } from "../api/movieApi";
import { showToast } from "../components/toast";
import type { MovieSuggestionDto, MovieSummaryDto } from "../types/movie";
import { escapeHtml } from "../utils/format";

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
  const isComingSoon = movie.status === "ComingSoon" || movie.status === 1;
  const genresText = movie.genres.length > 0 ? movie.genres.join(" · ") : "Điện ảnh";
  const formatBadge = movie.format
    ? `<span class="badge text-bg-dark bg-opacity-75 fw-semibold">${escapeHtml(movie.format)}</span>`
    : "";
  const posterHtml = movie.posterUrl
    ? `<img src="${escapeHtml(movie.posterUrl)}" alt="Poster phim ${escapeHtml(movie.title)}" loading="lazy" decoding="async" />`
    : `<div class="cr-poster-fallback">
         <div class="fw-bold fs-6 px-2">${escapeHtml(movie.title)}</div>
         <div class="small text-secondary mt-1">${movie.durationMinutes} phút</div>
       </div>`;

  const releaseDateParts = movie.releaseDate.split("-");
  const formattedDate =
    releaseDateParts.length === 3
      ? `${releaseDateParts[2]}/${releaseDateParts[1]}/${releaseDateParts[0]}`
      : movie.releaseDate;

  return `
    <div class="col">
      <article class="cr-movie-card">
        <div class="cr-movie-poster-wrap">
          ${posterHtml}
          <div class="position-absolute top-0 start-0 p-2 d-flex gap-1">
            <span class="cr-age-badge ${ageBadgeClass(movie.ratingLabel)}">${escapeHtml(movie.ratingLabel)}</span>
            ${formatBadge}
          </div>
          ${isComingSoon ? '<span class="badge text-bg-info position-absolute top-0 end-0 m-2 fw-semibold">Sắp chiếu</span>' : ""}
          <div class="cr-movie-overlay">
            <a href="/phim/${encodeURIComponent(movie.slug)}" class="btn btn-brand btn-sm w-100 cr-touch">
              ${isComingSoon ? "Xem thông tin" : "Mua vé ngay"}
            </a>
          </div>
        </div>
        <div class="cr-movie-body">
          <h3 class="cr-movie-title">
            <a href="/phim/${encodeURIComponent(movie.slug)}">${escapeHtml(movie.title)}</a>
          </h3>
          <div class="small text-secondary mb-1 text-truncate">${escapeHtml(genresText)}</div>
          <div class="small text-secondary mb-3 d-flex align-items-center justify-content-between">
            <span>${movie.durationMinutes} phút</span>
            <span>Khởi chiếu ${escapeHtml(formattedDate)}</span>
          </div>
          <a href="/phim/${encodeURIComponent(movie.slug)}" class="btn ${isComingSoon ? "btn-outline-secondary" : "btn-outline-primary"} btn-sm mt-auto cr-touch">
            ${isComingSoon ? "Chi tiết phim" : "Xem lịch chiếu"}
          </a>
        </div>
      </article>
    </div>
  `;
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
          <div class="fw-semibold text-truncate">${escapeHtml(m.title)}</div>
          <div class="small text-secondary">${escapeHtml(m.format)} &bull; ${m.durationMinutes} phút</div>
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
  initAutocomplete();
  initLoadMore();
});
