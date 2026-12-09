import { getMovieDetail, suggestMovies } from "../api/movieApi";
import { showToast } from "../components/toast";
import { Store } from "../state/store";
import type { MovieSuggestionDto, ShowtimeSummaryDto } from "../types/movie";
import {
  escapeHtml,
  formatDateLabelVi,
  formatLocalDateKey,
  formatTimeVi,
  formatVnd,
} from "../utils/format";

interface QuickBookState {
  movieId: string;
  cinemaId: string;
  dateKey: string;
  showtimeId: string;
  loading: boolean;
  showtimes: ShowtimeSummaryDto[];
}

function initHomeSearchAutocomplete(): void {
  const input = document.getElementById("homeSearchInput") as HTMLInputElement | null;
  const list = document.getElementById("homeSuggestList") as HTMLDivElement | null;
  if (!input || !list) return;

  let debounceTimer: number | null = null;
  let activeAbort: AbortController | null = null;
  let activeIdx = -1;
  let items: MovieSuggestionDto[] = [];

  function closeList(): void {
    list!.classList.add("d-none");
    list!.innerHTML = "";
    input!.setAttribute("aria-expanded", "false");
    activeIdx = -1;
    items = [];
  }

  function renderSuggestions(suggestions: MovieSuggestionDto[]): void {
    items = suggestions;
    activeIdx = -1;
    if (suggestions.length === 0) {
      closeList();
      return;
    }

    list!.innerHTML = suggestions
      .map(
        (m, idx) => `
          <a href="/phim/${encodeURIComponent(m.slug)}"
             class="cr-suggest-item"
             role="option"
             data-idx="${idx}"
             aria-selected="false">
            <div class="flex-grow-1 text-truncate">
              <div class="fw-medium text-truncate">${escapeHtml(m.title)}</div>
              <div class="small text-secondary">${escapeHtml(m.ratingLabel || "P")} &middot; ${m.durationMinutes} phút</div>
            </div>
          </a>`
      )
      .join("");
    list!.classList.remove("d-none");
    input!.setAttribute("aria-expanded", "true");
  }

  function setActive(index: number): void {
    const anchors = Array.from(list!.querySelectorAll<HTMLAnchorElement>(".cr-suggest-item"));
    anchors.forEach((el, i) => {
      const isCurrent = i === index;
      el.classList.toggle("is-active", isCurrent);
      el.setAttribute("aria-selected", String(isCurrent));
    });
    activeIdx = index;
  }

  input.addEventListener("input", () => {
    const q = input.value.trim();
    if (debounceTimer !== null) window.clearTimeout(debounceTimer);
    if (activeAbort) activeAbort.abort();

    if (q.length < 2) {
      closeList();
      return;
    }

    debounceTimer = window.setTimeout(async () => {
      activeAbort = new AbortController();
      const res = await suggestMovies(q, 6, activeAbort.signal);
      if (!res.ok || !res.data) {
        closeList();
        return;
      }
      renderSuggestions(res.data);
    }, 220);
  });

  input.addEventListener("keydown", (ev) => {
    if (list.classList.contains("d-none") || items.length === 0) return;

    if (ev.key === "ArrowDown") {
      ev.preventDefault();
      setActive((activeIdx + 1) % items.length);
    } else if (ev.key === "ArrowUp") {
      ev.preventDefault();
      setActive((activeIdx - 1 + items.length) % items.length);
    } else if (ev.key === "Enter" && activeIdx >= 0) {
      ev.preventDefault();
      const chosen = items[activeIdx];
      if (chosen) {
        window.location.href = `/phim/${encodeURIComponent(chosen.slug)}`;
      }
    } else if (ev.key === "Escape") {
      closeList();
    }
  });

  document.addEventListener("click", (ev) => {
    const target = ev.target as Node | null;
    if (!target) return;
    if (!list.contains(target) && target !== input) {
      closeList();
    }
  });
}

function initQuickBookingBar(): void {
  const form = document.getElementById("quickBookingForm") as HTMLFormElement | null;
  if (!form) return;

  const movieSelect = document.getElementById("qbMovie") as HTMLSelectElement;
  const cinemaSelect = document.getElementById("qbCinema") as HTMLSelectElement;
  const dateSelect = document.getElementById("qbDate") as HTMLSelectElement;
  const showtimeSelect = document.getElementById("qbShowtime") as HTMLSelectElement;
  const submitBtn = document.getElementById("qbSubmit") as HTMLButtonElement;

  const store = new Store<QuickBookState>({
    movieId: "",
    cinemaId: "",
    dateKey: "",
    showtimeId: "",
    loading: false,
    showtimes: [],
  });

  let activeAbort: AbortController | null = null;

  function populateSelect(
    select: HTMLSelectElement,
    placeholder: string,
    items: Array<{ value: string; label: string }>,
    selectedValue: string,
    disabled: boolean
  ): void {
    select.innerHTML = "";
    const defOpt = document.createElement("option");
    defOpt.value = "";
    defOpt.textContent = placeholder;
    select.appendChild(defOpt);

    for (const item of items) {
      const opt = document.createElement("option");
      opt.value = item.value;
      opt.textContent = item.label;
      if (item.value === selectedValue) {
        opt.selected = true;
      }
      select.appendChild(opt);
    }
    select.disabled = disabled || items.length === 0;
  }

  function render(state: QuickBookState): void {
    if (!state.movieId) {
      populateSelect(cinemaSelect, "Chọn rạp", [], "", true);
      populateSelect(dateSelect, "Chọn ngày", [], "", true);
      populateSelect(showtimeSelect, "Chọn suất", [], "", true);
      submitBtn.disabled = true;
      return;
    }

    if (state.loading) {
      populateSelect(cinemaSelect, "Đang tải lịch chiếu...", [], "", true);
      populateSelect(dateSelect, "Chọn ngày", [], "", true);
      populateSelect(showtimeSelect, "Chọn suất", [], "", true);
      submitBtn.disabled = true;
      return;
    }

    if (state.showtimes.length === 0) {
      populateSelect(cinemaSelect, "Chưa có suất chiếu", [], "", true);
      populateSelect(dateSelect, "Chưa có lịch", [], "", true);
      populateSelect(showtimeSelect, "Chưa có suất", [], "", true);
      submitBtn.disabled = true;
      return;
    }

    const cinemaMap = new Map<string, string>();
    for (const st of state.showtimes) {
      if (!cinemaMap.has(st.cinemaId)) {
        cinemaMap.set(st.cinemaId, `${st.cinemaName} (${st.city})`);
      }
    }
    const cinemaItems = Array.from(cinemaMap.entries()).map(([value, label]) => ({ value, label }));
    populateSelect(cinemaSelect, "Chọn rạp", cinemaItems, state.cinemaId, false);

    const byCinema = state.cinemaId
      ? state.showtimes.filter((s) => s.cinemaId === state.cinemaId)
      : [];

    const dateMap = new Map<string, string>();
    for (const st of byCinema) {
      const key = formatLocalDateKey(st.startsAt);
      if (!dateMap.has(key)) {
        dateMap.set(key, formatDateLabelVi(st.startsAt));
      }
    }
    const dateItems = Array.from(dateMap.entries()).map(([value, label]) => ({ value, label }));
    populateSelect(dateSelect, "Chọn ngày", dateItems, state.dateKey, !state.cinemaId);

    const byDate = state.dateKey
      ? byCinema.filter((s) => formatLocalDateKey(s.startsAt) === state.dateKey)
      : [];

    const showtimeItems = byDate.map((st) => ({
      value: st.id,
      label: `${formatTimeVi(st.startsAt)} · ${st.auditoriumName} · Còn ${st.availableSeats} ghế · ${formatVnd(st.basePrice)}`,
    }));
    populateSelect(
      showtimeSelect,
      "Chọn suất",
      showtimeItems,
      state.showtimeId,
      !state.dateKey
    );

    submitBtn.disabled = !state.showtimeId;
  }

  store.subscribe(render);

  movieSelect.addEventListener("change", async () => {
    const movieId = movieSelect.value;
    if (activeAbort) {
      activeAbort.abort();
    }

    if (!movieId) {
      store.setState({
        movieId: "",
        cinemaId: "",
        dateKey: "",
        showtimeId: "",
        loading: false,
        showtimes: [],
      });
      return;
    }

    activeAbort = new AbortController();
    store.setState({
      movieId,
      cinemaId: "",
      dateKey: "",
      showtimeId: "",
      loading: true,
      showtimes: [],
    });

    const res = await getMovieDetail(movieId, activeAbort.signal);
    if (!res.ok || !res.data) {
      store.setState({ loading: false, showtimes: [] });
      showToast("Không thể tải lịch chiếu", "Vui lòng thử chọn lại phim sau ít phút.", "warning");
      return;
    }

    const showtimes = res.data.upcomingShowtimes ?? [];
    const firstCinema = showtimes[0]?.cinemaId ?? "";
    const firstDate = showtimes[0] ? formatLocalDateKey(showtimes[0].startsAt) : "";

    store.setState({
      loading: false,
      showtimes,
      cinemaId: firstCinema,
      dateKey: firstDate,
      showtimeId: "",
    });
  });

  cinemaSelect.addEventListener("change", () => {
    const cinemaId = cinemaSelect.value;
    const { showtimes } = store.getState();
    const firstForCinema = showtimes.find((s) => s.cinemaId === cinemaId);
    store.setState({
      cinemaId,
      dateKey: firstForCinema ? formatLocalDateKey(firstForCinema.startsAt) : "",
      showtimeId: "",
    });
  });

  dateSelect.addEventListener("change", () => {
    store.setState({
      dateKey: dateSelect.value,
      showtimeId: "",
    });
  });

  showtimeSelect.addEventListener("change", () => {
    store.setState({ showtimeId: showtimeSelect.value });
  });

  form.addEventListener("submit", (ev) => {
    ev.preventDefault();
    const { showtimeId } = store.getState();
    if (!showtimeId) return;
    window.location.href = `/Bookings/SelectSeats?showtimeId=${encodeURIComponent(showtimeId)}`;
  });

  render(store.getState());
}

document.addEventListener("DOMContentLoaded", () => {
  initHomeSearchAutocomplete();
  initQuickBookingBar();
});
