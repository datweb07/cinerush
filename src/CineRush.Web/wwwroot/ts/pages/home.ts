import { getMovieDetail } from "../api/movieApi";
import { showToast } from "../components/toast";
import { Store } from "../state/store";
import type { ShowtimeSummaryDto } from "../types/movie";
import { formatDateLabelVi, formatLocalDateKey, formatTimeVi, formatVnd } from "../utils/format";

interface QuickBookState {
  movieId: string;
  cinemaId: string;
  dateKey: string;
  showtimeId: string;
  loading: boolean;
  showtimes: ShowtimeSummaryDto[];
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
      populateSelect(cinemaSelect, "2. Chọn rạp", [], "", true);
      populateSelect(dateSelect, "3. Chọn ngày", [], "", true);
      populateSelect(showtimeSelect, "4. Chọn suất chiếu", [], "", true);
      submitBtn.disabled = true;
      return;
    }

    if (state.loading) {
      populateSelect(cinemaSelect, "Đang tải lịch chiếu...", [], "", true);
      populateSelect(dateSelect, "3. Chọn ngày", [], "", true);
      populateSelect(showtimeSelect, "4. Chọn suất chiếu", [], "", true);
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
    populateSelect(cinemaSelect, "2. Chọn rạp", cinemaItems, state.cinemaId, false);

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
    populateSelect(dateSelect, "3. Chọn ngày", dateItems, state.dateKey, !state.cinemaId);

    const byDate = state.dateKey
      ? byCinema.filter((s) => formatLocalDateKey(s.startsAt) === state.dateKey)
      : [];

    const showtimeItems = byDate.map((st) => ({
      value: st.id,
      label: `${formatTimeVi(st.startsAt)} · ${st.auditoriumName} · Còn ${st.availableSeats} ghế · ${formatVnd(st.basePrice)}`,
    }));
    populateSelect(
      showtimeSelect,
      "4. Chọn suất chiếu",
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

document.addEventListener("DOMContentLoaded", initQuickBookingBar);
