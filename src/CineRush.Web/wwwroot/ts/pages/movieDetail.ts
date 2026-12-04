interface BootstrapModalInstance {
  show(): void;
}

interface BootstrapGlobal {
  Modal?: new (element: Element) => BootstrapModalInstance;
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
  let selectedCinema = "";

  function applyFilters(): void {
    let totalVisibleCards = 0;

    for (const card of cinemaCards) {
      const cardCinemaId = card.dataset.cinemaId ?? "";
      const cinemaMatches = !selectedCinema || cardCinemaId === selectedCinema;

      const chips = Array.from(card.querySelectorAll<HTMLElement>("[data-showtime-date]"));
      let visibleChips = 0;

      for (const chip of chips) {
        const chipDate = chip.dataset.showtimeDate ?? "";
        const dateMatches = !selectedDate || chipDate === selectedDate;
        const showChip = cinemaMatches && dateMatches;
        chip.classList.toggle("d-none", !showChip);
        if (showChip) visibleChips++;
      }

      const showCard = cinemaMatches && visibleChips > 0;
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
        t.classList.toggle("btn-brand", isActive);
        t.classList.toggle("btn-outline-secondary", !isActive);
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
}

document.addEventListener("DOMContentLoaded", () => {
  initTrailerModal();
  initShowtimeFilters();
});
