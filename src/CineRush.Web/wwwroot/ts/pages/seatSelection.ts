import {
  checkoutPayment,
  createBooking,
  holdSeats,
  previewVoucher,
  releaseSeats,
} from "../api/bookingApi";
import { getFriendlyErrorMessage } from "../api/httpClient";
import { showToast } from "../components/toast";
import { SeatHubClient, type ConnectionStateLabel } from "../realtime/seatHubClient";
import type { BookingFoodItemRequest, SeatStateChange } from "../types/seatMap";
import { formatVnd } from "../utils/format";

interface PersistedWizardState {
  step: number;
  foodQty: Record<string, number>;
  voucherCode: string;
  discountAmount: number;
  bookingId: string | null;
  bookingCode: string | null;
  finalTotal: number | null;
  checkoutIdempotencyKey: string | null;
}

function initBookingWizard(): void {
  const root = document.getElementById("seatSelectionApp");
  if (!root) return;

  const showtimeId = root.dataset.showtimeId ?? "";
  const currentUserId = (root.dataset.currentUserId ?? "").toLowerCase();
  const initialHoldExpires = root.dataset.initialHoldExpires ?? "";
  const storageKey = `cinerush_wizard_${showtimeId}`;

  const selectedIds = new Set<string>();
  const heldIds = new Set<string>();
  const foodQty = new Map<string, number>();

  let currentStep = 1;
  let holdExpiresAtMs: number | null = null;
  let countdownTimer: number | null = null;
  let currentBookingId: string | null = null;
  let currentBookingCode: string | null = null;
  let currentFinalTotal: number | null = null;
  let appliedVoucherCode = "";
  let appliedDiscountAmount = 0;
  let checkoutIdempotencyKey: string | null = null;
  let zoomLevel = 1;

  const seatButtons = Array.from(document.querySelectorAll<HTMLButtonElement>(".seat-btn"));
  const seatById = new Map<string, HTMLButtonElement>(
    seatButtons.map((btn) => [btn.dataset.seatId ?? "", btn])
  );
  const foodCards = Array.from(document.querySelectorAll<HTMLElement>("[data-food-id]"));
  const foodMeta = new Map<string, { name: string; price: number }>();
  for (const card of foodCards) {
    const id = card.dataset.foodId ?? "";
    if (!id || !card.dataset.foodName) continue;
    foodMeta.set(id, {
      name: card.dataset.foodName,
      price: Number(card.dataset.foodPrice ?? 0),
    });
  }

  const stepSections = [
    document.getElementById("wizardStep1") as HTMLElement,
    document.getElementById("wizardStep2") as HTMLElement,
    document.getElementById("wizardStep3") as HTMLElement,
    document.getElementById("wizardStep4") as HTMLElement,
  ];
  const stepIndicators = Array.from(
    document.querySelectorAll<HTMLElement>("[data-step-indicator]")
  );

  const alertBox = document.getElementById("seatAlert") as HTMLDivElement;
  const connectionBanner = document.getElementById("connectionBanner") as HTMLDivElement | null;
  const selectedText = document.getElementById("selectedSeatsText") as HTMLDivElement;
  const selectedFoodSummaryWrap = document.getElementById(
    "selectedFoodSummaryWrap"
  ) as HTMLDivElement;
  const selectedFoodSummary = document.getElementById("selectedFoodSummary") as HTMLDivElement;
  const subtotalText = document.getElementById("subtotalText") as HTMLDivElement;
  const btnHold = document.getElementById("btnHoldSeats") as HTMLButtonElement;
  const btnRelease = document.getElementById("btnReleaseSeats") as HTMLButtonElement;
  const countdownBox = document.getElementById("countdownBox") as HTMLDivElement;
  const countdownText = document.getElementById("countdownText") as HTMLElement;

  const zoomTarget = document.getElementById("seatGridZoomTarget") as HTMLElement | null;
  const btnZoomIn = document.getElementById("btnZoomIn") as HTMLButtonElement | null;
  const btnZoomOut = document.getElementById("btnZoomOut") as HTMLButtonElement | null;
  const btnZoomReset = document.getElementById("btnZoomReset") as HTMLButtonElement | null;
  const btnShareSeatMap = document.getElementById("btnShareSeatMap") as HTMLButtonElement | null;
  const recommendCountSelect = document.getElementById(
    "recommendCountSelect"
  ) as HTMLSelectElement | null;
  const btnRecommendSeats = document.getElementById(
    "btnRecommendSeats"
  ) as HTMLButtonElement | null;

  const btnBackToStep1 = document.getElementById("btnBackToStep1") as HTMLButtonElement;
  const btnSkipFood = document.getElementById("btnSkipFood") as HTMLButtonElement;
  const btnGoToStep3 = document.getElementById("btnGoToStep3") as HTMLButtonElement;
  const btnBackToStep2 = document.getElementById("btnBackToStep2") as HTMLButtonElement;

  const voucherInput = document.getElementById("voucherInput") as HTMLInputElement;
  const btnApplyVoucher = document.getElementById("btnApplyVoucher") as HTMLButtonElement;
  const voucherFeedback = document.getElementById("voucherFeedback") as HTMLDivElement;
  const reviewSeatCodes = document.getElementById("reviewSeatCodes") as HTMLElement;
  const reviewSeatSubtotal = document.getElementById("reviewSeatSubtotal") as HTMLElement;
  const reviewFoodSubtotal = document.getElementById("reviewFoodSubtotal") as HTMLElement;
  const reviewDiscount = document.getElementById("reviewDiscount") as HTMLElement;
  const reviewFinalTotal = document.getElementById("reviewFinalTotal") as HTMLElement;

  const btnCreateBooking = document.getElementById("btnCreateBooking") as HTMLButtonElement;
  const bookingCodeText = document.getElementById("bookingCodeText") as HTMLElement;
  const finalTotalText = document.getElementById("finalTotalText") as HTMLElement;
  const btnPayNow = document.getElementById("btnPayNow") as HTMLButtonElement;

  function saveWizardState(): void {
    try {
      const state: PersistedWizardState = {
        step: currentStep,
        foodQty: Object.fromEntries(foodQty.entries()),
        voucherCode: appliedVoucherCode,
        discountAmount: appliedDiscountAmount,
        bookingId: currentBookingId,
        bookingCode: currentBookingCode,
        finalTotal: currentFinalTotal,
        checkoutIdempotencyKey,
      };
      window.sessionStorage.setItem(storageKey, JSON.stringify(state));
    } catch {
      // Ignore storage restrictions
    }
  }

  function clearWizardState(): void {
    try {
      window.sessionStorage.removeItem(storageKey);
    } catch {
      // Ignore
    }
  }

  function loadWizardState(): PersistedWizardState | null {
    try {
      const raw = window.sessionStorage.getItem(storageKey);
      if (!raw) return null;
      return JSON.parse(raw) as PersistedWizardState;
    } catch {
      return null;
    }
  }

  function showAlert(type: "success" | "danger" | "warning" | "info", message: string): void {
    alertBox.className = `alert alert-${type} py-2 small mb-3`;
    alertBox.textContent = message;
  }

  function hideAlert(): void {
    alertBox.className = "alert d-none py-2 small mb-3";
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

  function setStep(step: number): void {
    currentStep = Math.min(4, Math.max(1, step));
    stepSections.forEach((sec, idx) => {
      sec.classList.toggle("d-none", idx + 1 !== currentStep);
    });
    stepIndicators.forEach((el) => {
      const num = Number(el.dataset.stepIndicator ?? 1);
      el.classList.toggle("is-active", num === currentStep);
      el.classList.toggle("is-done", num < currentStep);
    });
    btnHold.classList.toggle("d-none", currentStep > 1);
    updateSummary();
    saveWizardState();
  }

  function computeSeatSubtotal(): number {
    return seatButtons
      .filter((b) => selectedIds.has(b.dataset.seatId ?? ""))
      .reduce((sum, b) => sum + Number(b.dataset.price ?? 0), 0);
  }

  function computeFoodSubtotal(): number {
    let total = 0;
    for (const [id, qty] of foodQty.entries()) {
      if (qty <= 0) continue;
      const meta = foodMeta.get(id);
      if (meta) total += meta.price * qty;
    }
    return total;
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
    const codes = chosen.map((b) => b.dataset.seatCode ?? "").join(", ");
    selectedText.textContent = chosen.length ? codes : "Chưa chọn ghế";

    const seatSub = computeSeatSubtotal();
    const foodSub = computeFoodSubtotal();
    const gross = seatSub + foodSub;
    const discount = Math.min(appliedDiscountAmount, gross);
    const finalTotal = Math.max(0, gross - discount);

    const foodSummaryLines: string[] = [];
    for (const [id, qty] of foodQty.entries()) {
      if (qty <= 0) continue;
      const meta = foodMeta.get(id);
      if (meta) foodSummaryLines.push(`${meta.name} × ${qty}`);
    }
    selectedFoodSummaryWrap.classList.toggle("d-none", foodSummaryLines.length === 0);
    selectedFoodSummary.textContent = foodSummaryLines.join(", ");

    subtotalText.textContent = formatVnd(finalTotal);
    btnHold.disabled = selectedIds.size === 0;
    btnRelease.classList.toggle("d-none", heldIds.size === 0);

    reviewSeatCodes.textContent = codes || "-";
    reviewSeatSubtotal.textContent = formatVnd(seatSub);
    reviewFoodSubtotal.textContent = formatVnd(foodSub);
    reviewDiscount.textContent = `-${formatVnd(discount)}`;
    reviewFinalTotal.textContent = formatVnd(finalTotal);

    if (currentBookingCode) {
      bookingCodeText.textContent = currentBookingCode;
    }
    if (currentFinalTotal !== null) {
      finalTotalText.textContent = formatVnd(currentFinalTotal);
    }

    document.querySelectorAll<HTMLElement>("[data-food-qty]").forEach((el) => {
      const id = el.dataset.foodQty ?? "";
      el.textContent = String(foodQty.get(id) ?? 0);
    });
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
        currentBookingId = null;
        currentBookingCode = null;
        currentFinalTotal = null;
        clearWizardState();
        setStep(1);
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
      if (currentStep > 1) {
        setStep(1);
      }
    }

    if (anyMySeatLost) {
      showAlert("info", "Sơ đồ ghế vừa cập nhật — một ghế bạn chọn đã có khách khác đặt.");
    }

    updateSummary();
  }

  // Recommend best contiguous seats (center rows & center columns)
  function recommendContiguousSeats(count: number): void {
    const byRow = new Map<string, HTMLButtonElement[]>();
    for (const btn of seatButtons) {
      const row = btn.dataset.rowLabel ?? "";
      const list = byRow.get(row) ?? [];
      list.push(btn);
      byRow.set(row, list);
    }

    const rowKeys = Array.from(byRow.keys()).sort();
    const idealRowIndex = Math.floor(rowKeys.length * 0.6);

    let bestScore = Number.POSITIVE_INFINITY;
    let bestBlock: HTMLButtonElement[] = [];

    rowKeys.forEach((rowKey, rowIdx) => {
      const rowSeats = (byRow.get(rowKey) ?? []).sort(
        (a, b) => Number(a.dataset.colNumber ?? 0) - Number(b.dataset.colNumber ?? 0)
      );
      const centerCol = (rowSeats.length + 1) / 2;

      for (let i = 0; i <= rowSeats.length - count; i++) {
        const block = rowSeats.slice(i, i + count);
        const allFree = block.every((b) => {
          const st = b.dataset.status ?? "Available";
          const mine = b.dataset.heldByMe === "true";
          return st === "Available" || mine;
        });
        if (!allFree) continue;

        const blockCols = block.map((b) => Number(b.dataset.colNumber ?? 0));
        let contiguous = true;
        for (let k = 1; k < blockCols.length; k++) {
          if (blockCols[k] !== blockCols[k - 1] + 1) {
            contiguous = false;
            break;
          }
        }
        if (!contiguous) continue;

        const avgCol = (blockCols[0] + blockCols[blockCols.length - 1]) / 2;
        const score = Math.abs(rowIdx - idealRowIndex) * 2.5 + Math.abs(avgCol - centerCol);
        if (score < bestScore) {
          bestScore = score;
          bestBlock = block;
        }
      }
    });

    if (bestBlock.length === 0) {
      showAlert(
        "warning",
        `Không tìm thấy ${count} ghế liền nhau còn trống. Vui lòng chọn thủ công.`
      );
      return;
    }

    selectedIds.clear();
    for (const b of seatButtons) {
      if (b.dataset.heldByMe === "true") {
        selectedIds.add(b.dataset.seatId ?? "");
      }
    }
    for (const b of bestBlock) {
      selectedIds.add(b.dataset.seatId ?? "");
    }
    seatButtons.forEach(applySeatVisual);
    updateSummary();
    showToast(
      "Đã gợi ý ghế đẹp",
      `Đề xuất ${bestBlock.map((b) => b.dataset.seatCode).join(", ")} ở khu vực trung tâm.`,
      "success"
    );
  }

  // Zoom controls
  function applyZoom(): void {
    if (!zoomTarget) return;
    zoomTarget.style.transform = `scale(${zoomLevel})`;
    if (btnZoomReset) {
      btnZoomReset.textContent = `${Math.round(zoomLevel * 100)}%`;
    }
  }

  btnZoomIn?.addEventListener("click", () => {
    zoomLevel = Math.min(1.4, Number((zoomLevel + 0.15).toFixed(2)));
    applyZoom();
  });
  btnZoomOut?.addEventListener("click", () => {
    zoomLevel = Math.max(0.7, Number((zoomLevel - 0.15).toFixed(2)));
    applyZoom();
  });
  btnZoomReset?.addEventListener("click", () => {
    zoomLevel = 1;
    applyZoom();
  });

  btnRecommendSeats?.addEventListener("click", () => {
    hideAlert();
    const count = Number(recommendCountSelect?.value ?? 2);
    recommendContiguousSeats(Math.min(8, Math.max(1, count)));
  });

  btnShareSeatMap?.addEventListener("click", async () => {
    const chosenCodes = seatButtons
      .filter((b) => selectedIds.has(b.dataset.seatId ?? ""))
      .map((b) => b.dataset.seatCode ?? "")
      .filter(Boolean);
    const url = new URL("/Bookings/ShareSeatMap", window.location.origin);
    url.searchParams.set("showtimeId", showtimeId);
    if (chosenCodes.length > 0) {
      url.searchParams.set("seats", chosenCodes.join(","));
    }
    try {
      await navigator.clipboard.writeText(url.toString());
      showToast(
        "Đã sao chép liên kết",
        "Gửi link này cho bạn bè để cùng xem sơ đồ ghế nhé!",
        "success"
      );
    } catch {
      showAlert("info", `Link chia sẻ: ${url.toString()}`);
    }
  });

  // Hydrate initial seats held by current user + restore persisted wizard state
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

  const saved = loadWizardState();
  if (saved && heldIds.size > 0) {
    for (const [id, qty] of Object.entries(saved.foodQty ?? {})) {
      if (qty > 0) foodQty.set(id, qty);
    }
    appliedVoucherCode = saved.voucherCode ?? "";
    appliedDiscountAmount = saved.discountAmount ?? 0;
    voucherInput.value = appliedVoucherCode;
    currentBookingId = saved.bookingId;
    currentBookingCode = saved.bookingCode;
    currentFinalTotal = saved.finalTotal;
    checkoutIdempotencyKey = saved.checkoutIdempotencyKey;
    const restoredStep = saved.step === 4 && !currentBookingId ? 3 : saved.step;
    setStep(restoredStep);
  } else {
    setStep(1);
  }

  // Seat clicks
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

  // Food stepper buttons
  document.querySelectorAll<HTMLButtonElement>(".food-inc-btn").forEach((btn) => {
    btn.addEventListener("click", () => {
      const id = btn.dataset.foodId ?? "";
      const next = Math.min(20, (foodQty.get(id) ?? 0) + 1);
      foodQty.set(id, next);
      appliedDiscountAmount = 0;
      updateSummary();
      saveWizardState();
    });
  });

  document.querySelectorAll<HTMLButtonElement>(".food-dec-btn").forEach((btn) => {
    btn.addEventListener("click", () => {
      const id = btn.dataset.foodId ?? "";
      const next = Math.max(0, (foodQty.get(id) ?? 0) - 1);
      if (next === 0) {
        foodQty.delete(id);
      } else {
        foodQty.set(id, next);
      }
      appliedDiscountAmount = 0;
      updateSummary();
      saveWizardState();
    });
  });

  // Step 1 -> Hold Seats -> Step 2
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
    showToast(
      "Đã giữ ghế thành công",
      `Ghế của bạn được giữ trong 8 phút. Tiếp tục chọn bắp nước hoặc thanh toán.`,
      "success"
    );
    setStep(2);
  });

  // Release seats -> back to Step 1
  btnRelease.addEventListener("click", async () => {
    if (heldIds.size === 0) return;
    hideAlert();
    const ids = Array.from(heldIds);
    const res = await releaseSeats(showtimeId, ids);
    if (!res.ok) {
      showAlert("danger", getFriendlyErrorMessage(res.error, "Không thể hủy giữ ghế."));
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
    currentBookingId = null;
    currentBookingCode = null;
    currentFinalTotal = null;
    appliedVoucherCode = "";
    appliedDiscountAmount = 0;
    foodQty.clear();
    clearWizardState();
    setStep(1);
    showAlert("info", "Đã hủy giữ ghế. Bạn có thể chọn lại ghế khác.");
  });

  btnBackToStep1.addEventListener("click", () => setStep(1));
  btnSkipFood.addEventListener("click", () => {
    foodQty.clear();
    setStep(3);
  });
  btnGoToStep3.addEventListener("click", () => setStep(3));
  btnBackToStep2.addEventListener("click", () => setStep(2));

  // Step 3: Live Voucher Preview
  btnApplyVoucher.addEventListener("click", async () => {
    const code = voucherInput.value.trim();
    if (!code) {
      appliedVoucherCode = "";
      appliedDiscountAmount = 0;
      voucherFeedback.className = "small mt-2 d-none";
      updateSummary();
      saveWizardState();
      return;
    }

    btnApplyVoucher.disabled = true;
    const subtotal = computeSeatSubtotal() + computeFoodSubtotal();
    const res = await previewVoucher(code, subtotal);
    btnApplyVoucher.disabled = false;

    if (!res.ok || !res.data) {
      appliedVoucherCode = "";
      appliedDiscountAmount = 0;
      voucherFeedback.className = "small mt-2 text-danger";
      voucherFeedback.textContent = getFriendlyErrorMessage(res.error, "Mã ưu đãi không hợp lệ.");
      updateSummary();
      saveWizardState();
      return;
    }

    appliedVoucherCode = res.data.voucherCode;
    appliedDiscountAmount = Number(res.data.discountAmount);
    voucherFeedback.className = "small mt-2 text-success";
    voucherFeedback.textContent = `Áp dụng thành công mã ${res.data.voucherCode}: giảm ${formatVnd(appliedDiscountAmount)}!`;
    updateSummary();
    saveWizardState();
  });

  // Step 3 -> Create Booking -> Step 4
  btnCreateBooking.addEventListener("click", async () => {
    hideAlert();
    if (!checkoutIdempotencyKey) {
      checkoutIdempotencyKey = crypto.randomUUID();
    }

    const foodPayload: BookingFoodItemRequest[] = [];
    for (const [foodItemId, quantity] of foodQty.entries()) {
      if (quantity > 0) foodPayload.push({ foodItemId, quantity });
    }

    const voucherToUse = appliedVoucherCode || voucherInput.value.trim() || null;

    btnCreateBooking.disabled = true;
    const res = await createBooking(
      showtimeId,
      Array.from(heldIds),
      voucherToUse,
      foodPayload,
      checkoutIdempotencyKey
    );
    btnCreateBooking.disabled = false;

    if (!res.ok || !res.data) {
      showAlert("danger", getFriendlyErrorMessage(res.error, "Không thể tạo đơn đặt vé."));
      return;
    }

    currentBookingId = res.data.id;
    currentBookingCode = res.data.bookingCode;
    currentFinalTotal = Number(res.data.totalAmount);
    appliedDiscountAmount = Number(res.data.discountAmount);
    setStep(4);
  });

  // Step 4 -> Pay via IPaymentGateway
  btnPayNow.addEventListener("click", async () => {
    if (!currentBookingId) return;
    hideAlert();

    const selectedMethod =
      document.querySelector<HTMLInputElement>('input[name="paymentMethod"]:checked')?.value ??
      "VietQR";

    btnPayNow.disabled = true;
    btnPayNow.textContent = "Đang xử lý thanh toán...";

    const res = await checkoutPayment(
      currentBookingId,
      selectedMethod,
      `pay-${currentBookingId}-${selectedMethod}`
    );

    if (!res.ok || !res.data) {
      btnPayNow.disabled = false;
      btnPayNow.textContent = "Thanh toán ngay";
      showAlert(
        "danger",
        getFriendlyErrorMessage(res.error, "Thanh toán không thành công. Vui lòng thử lại.")
      );
      return;
    }

    clearWizardState();
    stopCountdown();

    if (res.data.requiresRedirect && res.data.redirectUrl) {
      window.location.href = res.data.redirectUrl;
      return;
    }

    showToast("Đặt vé thành công!", `Mã đơn ${res.data.bookingCode} đã được xác nhận.`, "success");
    window.location.href = `/Bookings/Confirmation/${encodeURIComponent(res.data.bookingId)}`;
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

document.addEventListener("DOMContentLoaded", initBookingWizard);
