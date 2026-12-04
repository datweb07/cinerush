import { completePayment, createBooking, holdSeats, releaseSeats } from "../api/bookingApi";
import { getFriendlyErrorMessage } from "../api/httpClient";
import { SeatHubClient, type ConnectionStateLabel } from "../realtime/seatHubClient";
import type { SeatStateChange } from "../types/seatMap";
import { formatVnd } from "../utils/format";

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
  const connectionBanner = document.getElementById("connectionBanner") as HTMLDivElement | null;
  const voucherInput = document.getElementById("voucherInput") as HTMLInputElement;
  const bookingCodeText = document.getElementById("bookingCodeText") as HTMLElement;
  const finalTotalText = document.getElementById("finalTotalText") as HTMLElement;
  const btnCreateBooking = document.getElementById("btnCreateBooking") as HTMLButtonElement;
  const btnPayNow = document.getElementById("btnPayNow") as HTMLButtonElement;

  function showAlert(type: "success" | "danger" | "warning" | "info", message: string): void {
    alertBox.className = `alert alert-${type} py-2 small`;
    alertBox.textContent = message;
  }

  function hideAlert(): void {
    alertBox.className = "alert d-none py-2 small";
  }

  function setConnectionState(state: ConnectionStateLabel): void {
    if (!connectionBanner) return;
    if (state === "connected") {
      connectionBanner.classList.add("d-none");
    } else if (state === "reconnecting") {
      connectionBanner.className = "alert alert-warning py-2 small mb-3";
      connectionBanner.textContent = "Đang kết nối lại để cập nhật sơ đồ ghế trực tiếp...";
    } else {
      connectionBanner.className = "alert alert-secondary py-2 small mb-3";
      connectionBanner.textContent =
        "Mất kết nối cập nhật trực tiếp. Tải lại trang để xem trạng thái ghế mới nhất.";
    }
  }

  function applySeatVisual(btn: HTMLButtonElement): void {
    const seatId = btn.dataset.seatId ?? "";
    const seatCode = btn.dataset.seatCode ?? "";
    const status = btn.dataset.status ?? "Available";
    const heldByMe = btn.dataset.heldByMe === "true";
    const seatType = btn.dataset.seatType ?? "Standard";
    const price = Number(btn.dataset.price ?? 0);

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
      btn.setAttribute("aria-label", `Ghế ${seatCode}, đã bán`);
      btn.setAttribute("aria-pressed", "false");
      return;
    }

    if (status === "Held" && !heldByMe) {
      btn.classList.add("btn-danger", "disabled");
      btn.disabled = true;
      btn.setAttribute("aria-label", `Ghế ${seatCode}, đang có khách giữ`);
      btn.setAttribute("aria-pressed", "false");
      return;
    }

    btn.disabled = false;
    const isChosen = heldByMe || selectedIds.has(seatId);
    btn.setAttribute("aria-pressed", isChosen ? "true" : "false");

    const typeLabel = seatType === "Vip" ? "VIP" : seatType === "Couple" ? "Đôi" : "Thường";
    if (isChosen) {
      btn.classList.add("btn-warning", "text-dark");
      btn.setAttribute(
        "aria-label",
        `Ghế ${seatCode}, loại ${typeLabel}, đang chọn, giá ${formatVnd(price)}`
      );
      return;
    }

    btn.setAttribute(
      "aria-label",
      `Ghế ${seatCode}, loại ${typeLabel}, còn trống, giá ${formatVnd(price)}`
    );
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
      : "Chưa chọn ghế";

    const total = chosen.reduce((sum, b) => sum + Number(b.dataset.price ?? 0), 0);
    subtotalText.textContent = formatVnd(total);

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

      if (diffSec <= 60 && diffSec > 0) {
        countdownBox.className = "alert alert-danger py-2 small";
      } else {
        countdownBox.className = "alert alert-warning py-2 small";
      }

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
        currentBookingId = null;
        updateSummary();
        showAlert("warning", "Thời gian giữ ghế đã hết. Vui lòng chọn lại ghế của bạn.");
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
      showAlert("info", "Sơ đồ ghế vừa cập nhật — một ghế bạn đang chọn đã có khách khác đặt.");
    }

    updateSummary();
  }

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

  for (const btn of seatButtons) {
    btn.addEventListener("click", () => {
      if (btn.disabled) return;
      hideAlert();
      const id = btn.dataset.seatId ?? "";

      if (selectedIds.has(id)) {
        selectedIds.delete(id);
      } else {
        if (selectedIds.size >= 8) {
          showAlert("warning", "Bạn chỉ có thể chọn tối đa 8 ghế trong một lần đặt vé.");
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
    btnHold.disabled = true;
    const res = await holdSeats(showtimeId, Array.from(selectedIds));
    if (!res.ok || !res.data) {
      btnHold.disabled = false;
      showAlert(
        "danger",
        getFriendlyErrorMessage(res.error, "Không thể giữ ghế. Vui lòng thử lại.")
      );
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
    showAlert(
      "success",
      `Đã giữ ${res.data.showtimeSeatIds.length} ghế cho bạn trong 8 phút. Vui lòng hoàn tất thanh toán.`
    );
    updateSummary();
  });

  btnRelease.addEventListener("click", async () => {
    if (heldIds.size === 0) return;
    hideAlert();
    const ids = Array.from(heldIds);
    const res = await releaseSeats(showtimeId, ids);
    if (!res.ok) {
      showAlert("danger", getFriendlyErrorMessage(res.error, "Không thể bỏ giữ ghế."));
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
    showAlert("info", "Đã hủy giữ ghế. Bạn có thể chọn ghế khác.");
    updateSummary();
  });

  btnCreateBooking.addEventListener("click", async () => {
    hideAlert();
    if (!checkoutIdempotencyKey) {
      checkoutIdempotencyKey = crypto.randomUUID();
    }
    const voucher = voucherInput.value.trim() || null;

    btnCreateBooking.disabled = true;
    const res = await createBooking(
      showtimeId,
      Array.from(heldIds),
      voucher,
      checkoutIdempotencyKey
    );
    btnCreateBooking.disabled = false;

    if (!res.ok || !res.data) {
      showAlert("danger", getFriendlyErrorMessage(res.error, "Không thể xác nhận đơn đặt vé."));
      return;
    }

    currentBookingId = res.data.id;
    bookingCodeText.textContent = res.data.bookingCode;
    const discountNote =
      Number(res.data.discountAmount) > 0
        ? ` (Đã giảm ${formatVnd(Number(res.data.discountAmount))})`
        : "";
    finalTotalText.textContent = `${formatVnd(Number(res.data.totalAmount))}${discountNote}`;
    paymentSection.classList.remove("d-none");
    showAlert(
      "info",
      `Đã tạo đơn ${res.data.bookingCode}. Vui lòng chọn phương thức thanh toán bên dưới.`
    );
  });

  btnPayNow.addEventListener("click", async () => {
    if (!currentBookingId) return;
    hideAlert();
    btnPayNow.disabled = true;
    btnPayNow.textContent = "Đang xử lý thanh toán...";

    const res = await completePayment(currentBookingId, `pay-${currentBookingId}`);
    if (!res.ok || !res.data) {
      btnPayNow.disabled = false;
      btnPayNow.textContent = "Thanh toán ngay";
      showAlert(
        "danger",
        getFriendlyErrorMessage(res.error, "Thanh toán không thành công. Vui lòng thử lại.")
      );
      return;
    }

    stopCountdown();
    showAlert(
      "success",
      `Đặt vé thành công! Mã đơn ${res.data.bookingCode}. Đang chuyển tới Vé của tôi...`
    );
    window.setTimeout(() => {
      window.location.href = "/Bookings/MyBookings";
    }, 1000);
  });

  const hubClient = new SeatHubClient(
    showtimeId,
    (payload) => applyRealtimeChanges(payload.changes),
    (state) => setConnectionState(state)
  );

  hubClient
    .start()
    .then(() => setConnectionState("connected"))
    .catch(() => setConnectionState("disconnected"));

  window.addEventListener("beforeunload", () => {
    void hubClient.stop();
  });

  updateSummary();
}

document.addEventListener("DOMContentLoaded", initSeatSelection);
