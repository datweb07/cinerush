import {
  completeMockPayment,
  createBooking,
  holdSeats,
  releaseSeats,
} from "../services/apiClient";
import { SeatHubClient, type ConnectionStateLabel } from "../services/seatHubClient";
import type { SeatLockStrategy, SeatStateChange } from "../types/seatMap";

function initSeatSelection(): void {
  const root = document.getElementById("seatSelectionApp");
  if (!root) return;

  const showtimeId = root.dataset.showtimeId ?? "";
  const currentUserId = (root.dataset.currentUserId ?? "").toLowerCase();
  const initialHoldExpires = root.dataset.initialHoldExpires ?? "";

  const selectedIds = new Set<string>();
  const heldIds = new Set<string>();
  let holdExpiresAtMs: number | null = null;
  let countdownTimer: number | null = null;
  let currentBookingId: string | null = null;
  let checkoutIdempotencyKey: string | null = null;

  const seatButtons = Array.from(document.querySelectorAll<HTMLButtonElement>(".seat-btn"));
  const seatById = new Map<string, HTMLButtonElement>(
    seatButtons.map((btn) => [btn.dataset.seatId ?? "", btn])
  );

  const alertBox = document.getElementById("seatAlert") as HTMLDivElement;
  const selectedText = document.getElementById("selectedSeatsText") as HTMLDivElement;
  const subtotalText = document.getElementById("subtotalText") as HTMLDivElement;
  const btnHold = document.getElementById("btnHoldSeats") as HTMLButtonElement;
  const btnRelease = document.getElementById("btnReleaseSeats") as HTMLButtonElement;
  const checkoutSection = document.getElementById("checkoutSection") as HTMLDivElement;
  const paymentSection = document.getElementById("paymentSection") as HTMLDivElement;
  const countdownBox = document.getElementById("countdownBox") as HTMLDivElement;
  const countdownText = document.getElementById("countdownText") as HTMLElement;
  const realtimeBadge = document.getElementById("realtimeStatusBadge") as HTMLSpanElement;
  const strategySelect = document.getElementById("lockStrategySelect") as HTMLSelectElement;
  const voucherInput = document.getElementById("voucherInput") as HTMLInputElement;
  const bookingCodeText = document.getElementById("bookingCodeText") as HTMLElement;
  const finalTotalText = document.getElementById("finalTotalText") as HTMLElement;
  const btnCreateBooking = document.getElementById("btnCreateBooking") as HTMLButtonElement;
  const btnPaySuccess = document.getElementById("btnPaySuccess") as HTMLButtonElement;
  const btnPayFail = document.getElementById("btnPayFail") as HTMLButtonElement;

  function showAlert(type: "success" | "danger" | "warning" | "info", message: string): void {
    alertBox.className = `alert alert-${type} py-2 small`;
    alertBox.textContent = message;
  }

  function hideAlert(): void {
    alertBox.className = "alert d-none py-2 small";
  }

  function setConnectionBadge(state: ConnectionStateLabel): void {
    if (!realtimeBadge) return;
    if (state === "connected") {
      realtimeBadge.className = "badge bg-success";
      realtimeBadge.textContent = "Live (SignalR)";
    } else if (state === "reconnecting") {
      realtimeBadge.className = "badge bg-warning text-dark";
      realtimeBadge.textContent = "Reconnecting...";
    } else {
      realtimeBadge.className = "badge bg-secondary";
      realtimeBadge.textContent = "Offline";
    }
  }

  function applySeatVisual(btn: HTMLButtonElement): void {
    const seatId = btn.dataset.seatId ?? "";
    const status = btn.dataset.status ?? "Available";
    const heldByMe = btn.dataset.heldByMe === "true";
    const seatType = btn.dataset.seatType ?? "Standard";

    btn.classList.remove(
      "btn-secondary",
      "btn-warning",
      "btn-danger",
      "btn-outline-success",
      "btn-outline-primary",
      "btn-outline-danger",
      "text-dark",
      "disabled"
    );

    if (status === "Sold") {
      btn.classList.add("btn-secondary", "disabled");
      btn.disabled = true;
      return;
    }

    if (status === "Held" && !heldByMe) {
      btn.classList.add("btn-danger", "disabled");
      btn.disabled = true;
      return;
    }

    btn.disabled = false;
    if (heldByMe || selectedIds.has(seatId)) {
      btn.classList.add("btn-warning", "text-dark");
      return;
    }

    if (seatType === "Vip") {
      btn.classList.add("btn-outline-primary");
    } else if (seatType === "Couple") {
      btn.classList.add("btn-outline-danger");
    } else {
      btn.classList.add("btn-outline-success");
    }
  }

  function updateSummary(): void {
    const chosen = seatButtons.filter((b) => selectedIds.has(b.dataset.seatId ?? ""));
    selectedText.textContent = chosen.length
      ? chosen.map((b) => b.dataset.seatCode ?? "").join(", ")
      : "None";

    const total = chosen.reduce((sum, b) => sum + Number(b.dataset.price ?? 0), 0);
    subtotalText.textContent = `${total.toLocaleString()} VND`;

    btnHold.disabled = selectedIds.size === 0;
    const hasHeld = heldIds.size > 0;
    btnRelease.classList.toggle("d-none", !hasHeld);
    checkoutSection.classList.toggle("d-none", !hasHeld);
  }

  function stopCountdown(): void {
    if (countdownTimer !== null) {
      window.clearInterval(countdownTimer);
      countdownTimer = null;
    }
    holdExpiresAtMs = null;
    countdownBox.classList.add("d-none");
  }

  function startCountdown(expiresIso: string): void {
    holdExpiresAtMs = new Date(expiresIso).getTime();
    countdownBox.classList.remove("d-none");

    if (countdownTimer !== null) {
      window.clearInterval(countdownTimer);
    }

    const tick = () => {
      if (holdExpiresAtMs === null) return;
      const diffSec = Math.max(0, Math.floor((holdExpiresAtMs - Date.now()) / 1000));
      const mm = String(Math.floor(diffSec / 60)).padStart(2, "0");
      const ss = String(diffSec % 60).padStart(2, "0");
      countdownText.textContent = `${mm}:${ss}`;

      if (diffSec === 0) {
        stopCountdown();
        heldIds.forEach((id) => {
          selectedIds.delete(id);
          const btn = seatById.get(id);
          if (btn) {
            btn.dataset.status = "Available";
            btn.dataset.heldByMe = "false";
            applySeatVisual(btn);
          }
        });
        heldIds.clear();
        paymentSection.classList.add("d-none");
        updateSummary();
        showAlert("warning", "Your 8-minute hold expired and seats were released automatically.");
      }
    };

    tick();
    countdownTimer = window.setInterval(tick, 500);
  }

  function applyRealtimeChanges(changes: SeatStateChange[]): void {
    let anyMySeatLost = false;

    for (const change of changes) {
      const btn = seatById.get(change.showtimeSeatId);
      if (!btn) continue;

      const isMine =
        change.status === "Held" &&
        !!change.heldByUserId &&
        change.heldByUserId.toLowerCase() === currentUserId;

      btn.dataset.status = change.status;
      btn.dataset.heldByMe = isMine ? "true" : "false";

      if (change.status === "Sold" || (change.status === "Held" && !isMine)) {
        if (selectedIds.has(change.showtimeSeatId) && !heldIds.has(change.showtimeSeatId)) {
          selectedIds.delete(change.showtimeSeatId);
          anyMySeatLost = true;
        }
        heldIds.delete(change.showtimeSeatId);
      } else if (change.status === "Available") {
        if (heldIds.has(change.showtimeSeatId)) {
          heldIds.delete(change.showtimeSeatId);
          selectedIds.delete(change.showtimeSeatId);
          if (change.reason === "HoldExpired") {
            anyMySeatLost = true;
          }
        }
      } else if (isMine) {
        heldIds.add(change.showtimeSeatId);
        selectedIds.add(change.showtimeSeatId);
        if (change.holdExpiresAt) {
          startCountdown(change.holdExpiresAt);
        }
      }

      applySeatVisual(btn);
    }

    if (heldIds.size === 0) {
      stopCountdown();
    }

    if (anyMySeatLost) {
      showAlert("info", "Seat map updated in realtime — another customer updated a seat you selected.");
    }

    updateSummary();
  }

  // Hydrate initial seats already held by the current user on page load
  for (const btn of seatButtons) {
    if (btn.dataset.heldByMe === "true") {
      const id = btn.dataset.seatId ?? "";
      heldIds.add(id);
      selectedIds.add(id);
    }
    applySeatVisual(btn);
  }
  if (heldIds.size > 0 && initialHoldExpires) {
    startCountdown(initialHoldExpires);
  }

  // Click handlers for seat selection
  for (const btn of seatButtons) {
    btn.addEventListener("click", () => {
      if (btn.disabled) return;
      hideAlert();
      const id = btn.dataset.seatId ?? "";

      if (selectedIds.has(id)) {
        selectedIds.delete(id);
      } else {
        if (selectedIds.size >= 8) {
          showAlert("warning", "You can select at most 8 seats per booking.");
          return;
        }
        selectedIds.add(id);
      }
      applySeatVisual(btn);
      updateSummary();
    });
  }

  btnHold.addEventListener("click", async () => {
    hideAlert();
    const strategy = strategySelect.value as SeatLockStrategy;
    const res = await holdSeats(showtimeId, Array.from(selectedIds), strategy);
    if (!res.ok || !res.data) {
      showAlert("danger", `${res.error?.errorCode ?? res.status}: ${res.error?.detail ?? "Failed to hold seats."}`);
      return;
    }

    heldIds.clear();
    for (const id of res.data.showtimeSeatIds) {
      heldIds.add(id);
      const btn = seatById.get(id);
      if (btn) {
        btn.dataset.status = "Held";
        btn.dataset.heldByMe = "true";
        applySeatVisual(btn);
      }
    }
    checkoutIdempotencyKey = crypto.randomUUID();
    startCountdown(res.data.holdExpiresAt);
    showAlert("success", `Held ${res.data.showtimeSeatIds.length} seat(s) via ${res.data.strategyUsed}.`);
    updateSummary();
  });

  btnRelease.addEventListener("click", async () => {
    if (heldIds.size === 0) return;
    hideAlert();
    const ids = Array.from(heldIds);
    const res = await releaseSeats(showtimeId, ids);
    if (!res.ok) {
      showAlert("danger", res.error?.detail ?? "Could not release seats.");
      return;
    }

    for (const id of ids) {
      heldIds.delete(id);
      selectedIds.delete(id);
      const btn = seatById.get(id);
      if (btn) {
        btn.dataset.status = "Available";
        btn.dataset.heldByMe = "false";
        applySeatVisual(btn);
      }
    }
    stopCountdown();
    paymentSection.classList.add("d-none");
    currentBookingId = null;
    showAlert("info", "Released held seats.");
    updateSummary();
  });

  btnCreateBooking.addEventListener("click", async () => {
    hideAlert();
    if (!checkoutIdempotencyKey) {
      checkoutIdempotencyKey = crypto.randomUUID();
    }
    const voucher = voucherInput.value.trim() || null;

    const res = await createBooking(
      showtimeId,
      Array.from(heldIds),
      voucher,
      checkoutIdempotencyKey
    );

    if (!res.ok || !res.data) {
      showAlert("danger", `${res.error?.errorCode ?? res.status}: ${res.error?.detail ?? "Checkout failed."}`);
      return;
    }

    currentBookingId = res.data.id;
    bookingCodeText.textContent = res.data.bookingCode;
    finalTotalText.textContent = `${Number(res.data.totalAmount).toLocaleString()} VND (Discount: ${Number(res.data.discountAmount).toLocaleString()} VND)`;
    paymentSection.classList.remove("d-none");
    const replayNote = res.replayed ? " (replayed safely via Idempotency-Key)" : "";
    showAlert("info", `Pending booking ${res.data.bookingCode} created${replayNote}.`);
  });

  async function handlePayment(succeed: boolean): Promise<void> {
    if (!currentBookingId) return;
    hideAlert();

    const res = await completeMockPayment(
      currentBookingId,
      succeed,
      `pay-${currentBookingId}-${succeed}`
    );

    if (!res.ok || !res.data) {
      showAlert("danger", `${res.error?.errorCode ?? res.status}: ${res.error?.detail ?? "Payment error."}`);
      return;
    }

    if (succeed) {
      stopCountdown();
      showAlert("success", `Booking ${res.data.bookingCode} confirmed! Redirecting to My Bookings...`);
      window.setTimeout(() => {
        window.location.href = "/Bookings/MyBookings";
      }, 1100);
    } else {
      showAlert("warning", "Simulated payment failed. Your seat hold is still active; you may retry.");
    }
  }

  btnPaySuccess.addEventListener("click", () => void handlePayment(true));
  btnPayFail.addEventListener("click", () => void handlePayment(false));

  // Connect SignalR SeatHub for instant realtime updates across tabs/users
  const hubClient = new SeatHubClient(
    showtimeId,
    (payload) => applyRealtimeChanges(payload.changes),
    (state) => setConnectionBadge(state)
  );

  hubClient
    .start()
    .then(() => setConnectionBadge("connected"))
    .catch(() => setConnectionBadge("disconnected"));

  window.addEventListener("beforeunload", () => {
    void hubClient.stop();
  });

  updateSummary();
}

document.addEventListener("DOMContentLoaded", initSeatSelection);
