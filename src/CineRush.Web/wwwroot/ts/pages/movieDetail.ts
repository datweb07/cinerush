interface BootstrapModalInstance {
  show(): void;
}

interface BootstrapGlobal {
  Modal?: new (element: Element) => BootstrapModalInstance;
}

const RECENT_STORAGE_KEY = "cinerush_recently_viewed";

interface RecentMovieItem {
  slug: string;
  title: string;
  poster: string;
  meta: string;
}

function recordRecentlyViewed(): void {
  const root = document.getElementById("movieDetailRoot");
  if (!root) return;

  const slug = root.dataset.movieSlug?.trim();
  const title = root.dataset.movieTitle?.trim();
  const poster = root.dataset.moviePoster?.trim() ?? "";
  const meta = root.dataset.movieMeta?.trim() ?? "";
  if (!slug || !title) return;

  try {
    const raw = window.localStorage.getItem(RECENT_STORAGE_KEY);
    const prev: RecentMovieItem[] = raw ? (JSON.parse(raw) as RecentMovieItem[]) : [];
    const next = [
      { slug, title, poster, meta },
      ...(Array.isArray(prev) ? prev.filter((item) => item && item.slug !== slug) : []),
    ].slice(0, 8);
    window.localStorage.setItem(RECENT_STORAGE_KEY, JSON.stringify(next));
  } catch {
    // Ignore storage restrictions
  }
}

function initTrailerModal(): void {
  const modalEl = document.getElementById("trailerModal");
  const iframe = document.getElementById("trailerIframe") as HTMLIFrameElement | null;
  const titleEl = document.getElementById("trailerModalLabel");
  if (!modalEl || !iframe) return;

  const triggers = document.querySelectorAll<HTMLButtonElement>("[data-trailer-trigger]");
  triggers.forEach((btn) => {
    btn.addEventListener("click", () => {
      const embedUrl = btn.dataset.trailerUrl;
      if (!embedUrl) return;

      if (titleEl && btn.dataset.trailerTitle) {
        titleEl.textContent = btn.dataset.trailerTitle;
      }

      // Lazy-load YouTube nocookie iframe ONLY on user click
      iframe.src = embedUrl;

      const bs = (window as unknown as { bootstrap?: BootstrapGlobal }).bootstrap;
      if (bs?.Modal) {
        new bs.Modal(modalEl).show();
      }
    });
  });

  // Unload iframe on close so playback stops immediately
  modalEl.addEventListener("hidden.bs.modal", () => {
    iframe.src = "about:blank";
  });
}

function initShowtimeFilters(): void {
  const dateTabs = Array.from(document.querySelectorAll<HTMLButtonElement>(".cr-date-tab"));
  const cinemaSelect = document.getElementById("detailCinemaFilter") as HTMLSelectElement | null;
  const cinemaCards = Array.from(
    document.querySelectorAll<HTMLElement>(".cr-cinema-showtime-card")
  );
  const emptyMsg = document.getElementById("detailNoShowtimeFilterMsg");

  if (cinemaCards.length === 0) return;

  let selectedDate = "";
  let selectedCinema = cinemaSelect?.value ?? "";

  function applyFilters(): void {
    let totalVisibleCards = 0;

    for (const card of cinemaCards) {
      const cardCinemaId = card.dataset.cinemaId ?? "";
      const cinemaMatches = !selectedCinema || cardCinemaId === selectedCinema;

      const formatGroups = Array.from(card.querySelectorAll<HTMLElement>(".cr-format-group"));
      let visibleChipsInCard = 0;

      if (formatGroups.length > 0) {
        for (const group of formatGroups) {
          const chips = Array.from(group.querySelectorAll<HTMLElement>("[data-showtime-date]"));
          let visibleInGroup = 0;
          for (const chip of chips) {
            const chipDate = chip.dataset.showtimeDate ?? "";
            const dateMatches = !selectedDate || chipDate === selectedDate;
            const showChip = cinemaMatches && dateMatches;
            chip.classList.toggle("d-none", !showChip);
            if (showChip) {
              visibleInGroup++;
              visibleChipsInCard++;
            }
          }
          group.classList.toggle("d-none", visibleInGroup === 0);
        }
      } else {
        const chips = Array.from(card.querySelectorAll<HTMLElement>("[data-showtime-date]"));
        for (const chip of chips) {
          const chipDate = chip.dataset.showtimeDate ?? "";
          const dateMatches = !selectedDate || chipDate === selectedDate;
          const showChip = cinemaMatches && dateMatches;
          chip.classList.toggle("d-none", !showChip);
          if (showChip) visibleChipsInCard++;
        }
      }

      const showCard = cinemaMatches && visibleChipsInCard > 0;
      card.classList.toggle("d-none", !showCard);
      if (showCard) totalVisibleCards++;
    }

    if (emptyMsg) {
      emptyMsg.classList.toggle("d-none", totalVisibleCards > 0);
    }
  }

  dateTabs.forEach((tab) => {
    tab.addEventListener("click", () => {
      selectedDate = tab.dataset.dateValue ?? "";
      dateTabs.forEach((t) => {
        const isActive = t === tab;
        t.classList.toggle("is-active", isActive);
        t.setAttribute("aria-selected", String(isActive));
      });
      applyFilters();
    });
  });

  if (cinemaSelect) {
    cinemaSelect.addEventListener("change", () => {
      selectedCinema = cinemaSelect.value;
      applyFilters();
    });
  }

  if (selectedCinema) {
    applyFilters();
  }
}

document.addEventListener("DOMContentLoaded", () => {
  recordRecentlyViewed();
  initTrailerModal();
  initShowtimeFilters();
});
