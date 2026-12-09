import {
  checkShowtimeOverlap,
  checkoutPayment,
  createBooking,
  extendHoldOnce,
  getCancellationPolicies,
  holdSeats,
  previewVoucher,
  releaseSeats,
} from "../api/bookingApi";
import { getFriendlyErrorMessage } from "../api/httpClient";
import { showToast } from "../components/toast";
import { SeatHubClient, type ConnectionStateLabel } from "../realtime/seatHubClient";
import {
  normalizeSeatType,
  SeatStore,
  type SeatModel,
  type SemanticSeatType,
} from "../state/seatStore";
import type {
  BookingFoodItemRequest,
  SeatEffectiveStatus,
  SeatStateChange,
} from "../types/seatMap";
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

function getTypeLabelVi(seatType: SemanticSeatType): string {
  switch (seatType) {
    case "vip":
      return "VIP";
    case "couple":
      return "Đôi";
    case "accessible":
      return "Hỗ trợ xe lăn";
    default:
      return "Thường";
  }
}

function initBookingWizard(): void {
  const root = document.getElementById("seatSelectionApp");
  if (!root) return;

  const showtimeId = root.dataset.showtimeId ?? "";
  const currentUserId = (root.dataset.currentUserId ?? "").toLowerCase();
  const initialHoldExpires = root.dataset.initialHoldExpires ?? "";
  const seat3dFeatureEnabled = root.dataset.seat3dEnabled === "true";
  const storageKey = `cinerush_wizard_${showtimeId}`;
  const modeStorageKey = "cinerush_seat_mode";

  const seatButtons = Array.from(document.querySelectorAll<HTMLButtonElement>(".seat-btn"));
  const seatById = new Map<string, HTMLButtonElement>();
  const initialModels: SeatModel[] = seatButtons.map((btn) => {
    const id = btn.dataset.seatId ?? "";
    seatById.set(id, btn);
    const rawStatus = btn.dataset.status;
    const status: SeatEffectiveStatus =
      rawStatus === "Sold" || rawStatus === "Held" ? rawStatus : "Available";
    return {
      id,
      code: btn.dataset.seatCode ?? "",
      rowLabel: btn.dataset.rowLabel ?? "",
      colNumber: Number(btn.dataset.colNumber ?? 0),
      seatType: normalizeSeatType(btn.dataset.seatType, btn.dataset.accessible === "true"),
      price: Number(btn.dataset.price ?? 0),
      status,
      heldByMe: btn.dataset.heldByMe === "true",
    };
  });

  // Single source of truth for 2D DOM and Phase 4 3D Canvas
  const seatStore = new SeatStore(initialModels);
  (window as unknown as { __cinerushSeatStore?: SeatStore }).__cinerushSeatStore = seatStore;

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

  // Mobile bottom sheet hooks
  const mobileSheet = document.getElementById("mobileBookingSheet") as HTMLElement | null;
  const mobileSummarySeats = document.getElementById("mobileSummarySeats") as HTMLElement | null;
  const mobileSummaryTotal = document.getElementById("mobileSummaryTotal") as HTMLElement | null;
  const mobileBtnHold = document.getElementById("mobileBtnHoldSeats") as HTMLButtonElement | null;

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

  // Lazy 3D mode & POV card hooks
  const btnMode2d = document.getElementById("btnMode2d") as HTMLButtonElement | null;
  const btnMode3d = document.getElementById("btnMode3d") as HTMLButtonElement | null;
  const seat2dWrapper = document.getElementById("seat2dWrapper") as HTMLElement | null;
  const seat2dZoomGroup = document.getElementById("seat2dZoomGroup") as HTMLElement | null;
  const seat3dWrapper = document.getElementById("seat3dWrapper") as HTMLElement | null;
  const seat3dStage = document.getElementById("seat3dStage") as HTMLElement | null;
  const seat3dLoading = document.getElementById("seat3dLoading") as HTMLElement | null;
  const btnSkip3dIntro = document.getElementById("btnSkip3dIntro") as HTMLButtonElement | null;
  const seat3dTooltip = document.getElementById("seat3dTooltip") as HTMLElement | null;
  const povCard = document.getElementById("seat3dPovCard") as HTMLElement | null;
  const povSeatTitle = document.getElementById("povSeatTitle") as HTMLElement | null;
  const povQualityBadge = document.getElementById("povQualityBadge") as HTMLElement | null;
  const povMetricDist = document.getElementById("povMetricDist") as HTMLElement | null;
  const povMetricFov = document.getElementById("povMetricFov") as HTMLElement | null;
  const povMetricTilt = document.getElementById("povMetricTilt") as HTMLElement | null;
  const btnPovPrevSeat = document.getElementById("btnPovPrevSeat") as HTMLButtonElement | null;
  const btnPovNextSeat = document.getElementById("btnPovNextSeat") as HTMLButtonElement | null;
  const btnPovOverview = document.getElementById("btnPovOverview") as HTMLButtonElement | null;
  const btnPovToggleSelect = document.getElementById(
    "btnPovToggleSelect"
  ) as HTMLButtonElement | null;

  interface LazyPovSeat {
    showtimeSeatId: string;
    seatCode: string;
  }

  interface LazyViewMetrics {
    distanceM: number;
    horizontalFovDeg: number;
    verticalTiltDeg: number;
    label: string;
    tone: "green" | "yellow" | "red";
  }

  interface LazySeat3dController {
    skipIntro(): void;
    setPaused(paused: boolean): void;
    flyToOverview(): void;
    flyToSeatByCode(seatCode: string, instant?: boolean): boolean;
    stepSeat(direction: "left" | "right" | "up" | "down"): boolean;
    getPreviewSeat(): LazyPovSeat | null;
    getStats(): { triangles: number; drawCalls: number };
    dispose(): void;
  }

  function sendSeat3dTelemetry(
    eventType: "open" | "pov_preview" | "fallback",
    reason?: string
  ): void {
    try {
      const payload = JSON.stringify({ eventType, reason: reason ?? null });
      if (typeof navigator.sendBeacon === "function") {
        const blob = new Blob([payload], { type: "application/json" });
        navigator.sendBeacon("/api/v1/system/telemetry/seat3d", blob);
        return;
      }
      void fetch("/api/v1/system/telemetry/seat3d", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: payload,
        keepalive: true,
      });
    } catch {
      // Non-fatal telemetry
    }
  }

  let activeMode: "2d" | "3d" = "2d";
  let seat3dController: LazySeat3dController | null = null;
  let seat3dLoadingPromise: Promise<void> | null = null;
  let activePreviewSeatId: string | null = null;
  let activePreviewMetrics: LazyViewMetrics | null = null;

  const deepLinkSeatCode = new URLSearchParams(window.location.search).get("seat")?.trim() || null;

  function renderPovCard(): void {
    if (!povCard || !activePreviewSeatId || !activePreviewMetrics) {
      povCard?.classList.add("d-none");
      return;
    }
    const model = seatStore.getSeat(activePreviewSeatId);
    if (!model) {
      povCard.classList.add("d-none");
      return;
    }

    const typeLabel = getTypeLabelVi(model.seatType);
    const state = seatStore.getVisualState(model.id);

    if (povSeatTitle) {
      povSeatTitle.textContent = `Ghế ${model.code} · ${typeLabel} · ${formatVnd(model.price)}`;
    }
    if (povQualityBadge) {
      povQualityBadge.textContent = activePreviewMetrics.label;
      povQualityBadge.dataset.tone = activePreviewMetrics.tone;
    }
    if (povMetricDist) povMetricDist.textContent = `${activePreviewMetrics.distanceM} m`;
    if (povMetricFov) povMetricFov.textContent = `${activePreviewMetrics.horizontalFovDeg}°`;
    if (povMetricTilt) povMetricTilt.textContent = `${activePreviewMetrics.verticalTiltDeg}°`;

    if (btnPovToggleSelect) {
      if (state === "sold") {
        btnPovToggleSelect.disabled = true;
        btnPovToggleSelect.textContent = "Đã bán";
      } else if (state === "held") {
        btnPovToggleSelect.disabled = true;
        btnPovToggleSelect.textContent = "Đang có khách giữ";
      } else if (state === "selected") {
        btnPovToggleSelect.disabled = false;
        btnPovToggleSelect.textContent = "Bỏ chọn ghế này";
      } else {
        btnPovToggleSelect.disabled = false;
        btnPovToggleSelect.textContent = "Chọn ghế này";
      }
    }

    povCard.classList.remove("d-none");
  }

  function toggleSeatFrom3d(seatId: string): void {
    hideAlert();
    const res = seatStore.toggleSelect(seatId, 8);
    if (!res.ok && res.reason === "max_limit") {
      showAlert("warning", "Bạn chỉ có thể chọn tối đa 8 ghế trong một lần đặt vé.");
    }
    renderPovCard();
  }

  function hasWebGL2Support(): boolean {
    try {
      const testCanvas = document.createElement("canvas");
      return Boolean(testCanvas.getContext("webgl2"));
    } catch {
      return false;
    }
  }

  function shouldDefaultTo3d(): boolean {
    if (!seat3dFeatureEnabled || !btnMode3d || !seat3dStage) return false;
    if (!hasWebGL2Support()) return false;
    if (window.matchMedia("(prefers-reduced-motion: reduce)").matches) return false;
    const nav = navigator as Navigator & {
      connection?: { saveData?: boolean };
      deviceMemory?: number;
    };
    if (nav.connection?.saveData) return false;
    if (typeof nav.hardwareConcurrency === "number" && nav.hardwareConcurrency < 4) return false;
    if (typeof nav.deviceMemory === "number" && nav.deviceMemory < 4) return false;
    const isDesktop = window.matchMedia("(min-width: 992px)").matches;
    return isDesktop;
  }

  async function setViewMode(mode: "2d" | "3d", persist = true): Promise<void> {
    if (mode === "3d" && (!seat3dFeatureEnabled || !seat3dWrapper || !seat3dStage)) {
      mode = "2d";
    }
    if (mode === "3d" && !hasWebGL2Support()) {
      sendSeat3dTelemetry("fallback", "no_webgl2");
      showToast("Chế độ 2D", "Trình duyệt không hỗ trợ WebGL2 nên hệ thống giữ sơ đồ 2D.", "info");
      mode = "2d";
    }

    activeMode = mode;
    if (persist) {
      try {
        window.localStorage.setItem(modeStorageKey, mode);
      } catch {
        // Ignore
      }
    }

    const is3d = mode === "3d";
    btnMode2d?.classList.toggle("is-active", !is3d);
    btnMode2d?.setAttribute("aria-pressed", String(!is3d));
    btnMode3d?.classList.toggle("is-active", is3d);
    btnMode3d?.setAttribute("aria-pressed", String(is3d));
    seat2dWrapper?.classList.toggle("d-none", is3d);
    seat2dZoomGroup?.classList.toggle("d-none", is3d);
    seat3dWrapper?.classList.toggle("d-none", !is3d);

    if (!is3d) {
      seat3dTooltip?.classList.add("d-none");
      seat3dController?.setPaused(true);
      return;
    }

    if (seat3dController) {
      seat3dController.setPaused(currentStep > 1);
      return;
    }

    if (!seat3dLoadingPromise && seat3dStage) {
      seat3dLoading?.classList.remove("d-none");
      seat3dLoadingPromise = (async () => {
        try {
          const chunkPath = "/js/dist/seat3d/seat3dEntry.js";
          const mod = (await import(/* @vite-ignore */ chunkPath)) as {
            mountSeat3d: (opts: {
              container: HTMLElement;
              showtimeId: string;
              seatStore: SeatStore;
              initialSeatCode?: string | null;
              onIntroStateChange?: (playing: boolean) => void;
              onPreviewSeatChange?: (
                seat: LazyPovSeat | null,
                metrics: LazyViewMetrics | null
              ) => void;
              onSeatDoubleClick?: (seat: LazyPovSeat) => void;
              onSeatHover?: (seat: LazyPovSeat | null, clientX: number, clientY: number) => void;
              onContextLost?: () => void;
            }) => Promise<LazySeat3dController>;
          };

          seat3dController = await mod.mountSeat3d({
            container: seat3dStage,
            showtimeId,
            seatStore,
            initialSeatCode: deepLinkSeatCode,
            onIntroStateChange: (playing) => {
              btnSkip3dIntro?.classList.toggle("d-none", !playing);
            },
            onPreviewSeatChange: (seat, metrics) => {
              activePreviewSeatId = seat?.showtimeSeatId ?? null;
              activePreviewMetrics = metrics;
              seat3dTooltip?.classList.add("d-none");
              if (seat) {
                sendSeat3dTelemetry("pov_preview");
              }
              renderPovCard();
            },
            onSeatDoubleClick: (seat) => {
              toggleSeatFrom3d(seat.showtimeSeatId);
            },
            onSeatHover: (seat, clientX, clientY) => {
              if (!seat3dTooltip || !seat3dWrapper) return;
              if (!seat) {
                seat3dTooltip.classList.add("d-none");
                return;
              }
              const model = seatStore.getSeat(seat.showtimeSeatId);
              if (!model) return;
              const st = seatStore.getVisualState(model.id);
              const statusVi =
                st === "sold"
                  ? "Đã bán"
                  : st === "held"
                    ? "Đang giữ"
                    : st === "selected"
                      ? "Đang chọn"
                      : "Còn trống";
              seat3dTooltip.textContent = `${model.code} · ${getTypeLabelVi(model.seatType)} · ${formatVnd(model.price)} · ${statusVi}`;
              const rect = seat3dWrapper.getBoundingClientRect();
              seat3dTooltip.style.left = `${Math.min(rect.width - 180, Math.max(8, clientX - rect.left + 12))}px`;
              seat3dTooltip.style.top = `${Math.max(8, clientY - rect.top - 36)}px`;
              seat3dTooltip.classList.remove("d-none");
            },
            onContextLost: () => {
              sendSeat3dTelemetry("fallback", "context_lost");
              showToast(
                "Đã chuyển về sơ đồ 2D",
                "Kết nối đồ hoạ 3D bị gián đoạn, bạn có thể tiếp tục chọn ghế trên sơ đồ 2D.",
                "warning"
              );
              void setViewMode("2d", false);
            },
          });
          (
            window as unknown as {
              __cinerushSeat3d?: LazySeat3dController | null;
            }
          ).__cinerushSeat3d = seat3dController;
          sendSeat3dTelemetry("open");
          seat3dLoading?.classList.add("d-none");
        } catch {
          seat3dLoading?.classList.add("d-none");
          sendSeat3dTelemetry("fallback", "load_error");
          showToast(
            "Không thể mở góc nhìn 3D",
            "Hệ thống đã chuyển về sơ đồ ghế 2D để bạn tiếp tục đặt vé.",
            "warning"
          );
          await setViewMode("2d", false);
        } finally {
          seat3dLoadingPromise = null;
        }
      })();
    }
  }

  btnMode2d?.addEventListener("click", () => void setViewMode("2d", true));
  btnMode3d?.addEventListener("click", () => void setViewMode("3d", true));
  btnSkip3dIntro?.addEventListener("click", () => seat3dController?.skipIntro());
  btnPovOverview?.addEventListener("click", () => seat3dController?.flyToOverview());
  btnPovPrevSeat?.addEventListener("click", () => seat3dController?.stepSeat("left"));
  btnPovNextSeat?.addEventListener("click", () => seat3dController?.stepSeat("right"));
  btnPovToggleSelect?.addEventListener("click", () => {
    if (activePreviewSeatId) toggleSeatFrom3d(activePreviewSeatId);
  });

  window.addEventListener("keydown", (ev) => {
    if (activeMode !== "3d" || currentStep !== 1 || !seat3dController || !activePreviewSeatId) {
      return;
    }
    const target = ev.target as HTMLElement | null;
    if (
      target &&
      (target.tagName === "INPUT" || target.tagName === "TEXTAREA" || target.tagName === "SELECT")
    ) {
      return;
    }

    if (ev.key === "Escape") {
      ev.preventDefault();
      seat3dController.flyToOverview();
    } else if (ev.key === "Enter") {
      ev.preventDefault();
      toggleSeatFrom3d(activePreviewSeatId);
    } else if (ev.key === "ArrowLeft") {
      ev.preventDefault();
      seat3dController.stepSeat("left");
    } else if (ev.key === "ArrowRight") {
      ev.preventDefault();
      seat3dController.stepSeat("right");
    } else if (ev.key === "ArrowUp") {
      ev.preventDefault();
      seat3dController.stepSeat("up");
    } else if (ev.key === "ArrowDown") {
      ev.preventDefault();
      seat3dController.stepSeat("down");
    }
  });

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
    if (mobileSheet) {
      mobileSheet.classList.toggle("d-none", currentStep > 1);
    }
    if (seat3dController) {
      seat3dController.setPaused(currentStep > 1 || activeMode !== "3d");
    }
    updateSummary();
    saveWizardState();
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

  function syncSeatButton(seatId: string): void {
    const btn = seatById.get(seatId);
    const seat = seatStore.getSeat(seatId);
    if (!btn || !seat) return;

    const visualState = seatStore.getVisualState(seatId);
    const selectable = seatStore.isSelectable(seatId);

    btn.dataset.status = seat.status;
    btn.dataset.heldByMe = seat.heldByMe ? "true" : "false";
    btn.dataset.state = visualState;
    btn.dataset.type = seat.seatType;
    btn.disabled = !selectable;
    btn.setAttribute("aria-pressed", visualState === "selected" ? "true" : "false");

    const typeLabel = getTypeLabelVi(seat.seatType);
    if (visualState === "sold") {
      btn.setAttribute("aria-label", `Ghế ${seat.code}, đã bán`);
    } else if (visualState === "held") {
      btn.setAttribute("aria-label", `Ghế ${seat.code}, đang có khách giữ`);
    } else if (visualState === "selected") {
      btn.setAttribute(
        "aria-label",
        `Ghế ${seat.code}, loại ${typeLabel}, đang chọn, giá ${formatVnd(seat.price)}`
      );
    } else {
      btn.setAttribute(
        "aria-label",
        `Ghế ${seat.code}, loại ${typeLabel}, còn trống, giá ${formatVnd(seat.price)}`
      );
    }
  }

  function updateSummary(): void {
    const chosen = seatStore.getSelectedSeats();
    const codes = chosen.map((s) => s.code).join(", ");
    selectedText.textContent = chosen.length ? codes : "Chưa chọn ghế";

    const seatSub = seatStore.getSeatSubtotal();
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
    btnHold.disabled = chosen.length === 0;
    btnRelease.classList.toggle("d-none", seatStore.getHeldCount() === 0);

    // Sync mobile bottom sheet
    if (mobileSummarySeats) {
      mobileSummarySeats.textContent = chosen.length
        ? `${chosen.length} ghế: ${codes}`
        : "Chưa chọn ghế";
    }
    if (mobileSummaryTotal) {
      mobileSummaryTotal.textContent = formatVnd(finalTotal);
    }
    if (mobileBtnHold) {
      mobileBtnHold.disabled = chosen.length === 0;
    }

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

  // Subscribe 2D DOM renderer + POV card to SeatStore
  seatStore.subscribe((_store, event) => {
    for (const id of event.changedSeatIds) {
      syncSeatButton(id);
    }
    if (activePreviewSeatId && event.changedSeatIds.includes(activePreviewSeatId)) {
      if (event.reason === "realtime" && !seatStore.isSelectable(activePreviewSeatId)) {
        const seat = seatStore.getSeat(activePreviewSeatId);
        showToast(
          "Ghế vừa được đặt",
          `Ghế ${seat?.code ?? ""} bạn đang xem thử vừa có khách khác giữ hoặc mua.`,
          "warning"
        );
      }
      renderPovCard();
    }
    updateSummary();
  });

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
        seatStore.expireHeld();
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
    const result = seatStore.applyRealtimeChanges(changes, currentUserId);
    if (result.latestHoldExpiresAt) {
      startCountdown(result.latestHoldExpiresAt);
    }

    if (seatStore.getHeldCount() === 0) {
      stopCountdown();
      if (currentStep > 1) {
        setStep(1);
      }
    }

    if (result.anyMySeatLost) {
      showAlert("info", "Sơ đồ ghế vừa cập nhật - một ghế bạn chọn đã có khách khác đặt.");
    }
  }

  // Recommend best contiguous seats (center rows & center columns)
  function recommendContiguousSeats(count: number): void {
    const allSeats = seatStore.getAllSeats();
    const byRow = new Map<string, SeatModel[]>();
    for (const s of allSeats) {
      const list = byRow.get(s.rowLabel) ?? [];
      list.push(s);
      byRow.set(s.rowLabel, list);
    }

    const rowKeys = Array.from(byRow.keys()).sort();
    const idealRowIndex = Math.floor(rowKeys.length * 0.6);

    let bestScore = Number.POSITIVE_INFINITY;
    let bestBlock: SeatModel[] = [];

    rowKeys.forEach((rowKey, rowIdx) => {
      const rowSeats = (byRow.get(rowKey) ?? []).sort((a, b) => a.colNumber - b.colNumber);
      const centerCol = (rowSeats.length + 1) / 2;

      for (let i = 0; i <= rowSeats.length - count; i++) {
        const block = rowSeats.slice(i, i + count);
        const allFree = block.every((s) => seatStore.isSelectable(s.id));
        if (!allFree) continue;

        let contiguous = true;
        for (let k = 1; k < block.length; k++) {
          if (block[k].colNumber !== block[k - 1].colNumber + 1) {
            contiguous = false;
            break;
          }
        }
        if (!contiguous) continue;

        const avgCol = (block[0].colNumber + block[block.length - 1].colNumber) / 2;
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

    seatStore.replaceSelectionWith(bestBlock.map((s) => s.id));
    showToast(
      "Đã gợi ý ghế đẹp",
      `Đề xuất ${bestBlock.map((s) => s.code).join(", ")} ở khu vực trung tâm.`,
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
    const chosenCodes = seatStore
      .getSelectedSeats()
      .map((s) => s.code)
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
        "Gửi liên kết này cho bạn bè để cùng xem sơ đồ ghế.",
        "success"
      );
    } catch {
      showAlert("info", `Liên kết chia sẻ: ${url.toString()}`);
    }
  });

  // Initial sync of all 2D seat buttons
  for (const s of initialModels) {
    syncSeatButton(s.id);
  }
  if (seatStore.getHeldCount() > 0 && initialHoldExpires) {
    startCountdown(initialHoldExpires);
  }

  const saved = loadWizardState();
  if (saved && seatStore.getHeldCount() > 0) {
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
      const result = seatStore.toggleSelect(id, 8);
      if (!result.ok && result.reason === "max_limit") {
        showAlert("warning", "Bạn chỉ có thể chọn tối đa 8 ghế trong một lần đặt vé.");
      }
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

  // Shared Hold Seats handler (desktop sidebar + mobile bottom sheet)
  async function handleHoldSeats(): Promise<void> {
    hideAlert();
    btnHold.disabled = true;
    if (mobileBtnHold) mobileBtnHold.disabled = true;

    const res = await holdSeats(showtimeId, seatStore.getSelectedIds());
    if (!res.ok || !res.data) {
      const hasSelected = seatStore.getSelectedCount() > 0;
      btnHold.disabled = !hasSelected;
      if (mobileBtnHold) mobileBtnHold.disabled = !hasSelected;
      showAlert(
        "danger",
        getFriendlyErrorMessage(res.error, "Không thể giữ ghế. Vui lòng thử lại.")
      );
      return;
    }

    seatStore.markHeld(res.data.showtimeSeatIds);
    checkoutIdempotencyKey = crypto.randomUUID();
    startCountdown(res.data.holdExpiresAt);
    showToast(
      "Đã giữ ghế thành công",
      "Ghế của bạn được giữ trong 8 phút. Tiếp tục chọn bắp nước hoặc thanh toán.",
      "success"
    );
    setStep(2);
  }

  btnHold.addEventListener("click", () => void handleHoldSeats());
  mobileBtnHold?.addEventListener("click", () => void handleHoldSeats());

  // Release seats -> back to Step 1
  btnRelease.addEventListener("click", async () => {
    const ids = seatStore.getHeldIds();
    if (ids.length === 0) return;
    hideAlert();
    const res = await releaseSeats(showtimeId, ids);
    if (!res.ok) {
      showAlert("danger", getFriendlyErrorMessage(res.error, "Không thể hủy giữ ghế."));
      return;
    }

    seatStore.releaseHeld(ids);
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
    const subtotal = seatStore.getSeatSubtotal() + computeFoodSubtotal();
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
      seatStore.getHeldIds(),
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
    seat3dController?.dispose();
    void hubClient.stop();
  });

  if (seat3dFeatureEnabled && btnMode3d) {
    let savedMode: string | null = null;
    try {
      savedMode = window.localStorage.getItem(modeStorageKey);
    } catch {
      savedMode = null;
    }
    if (deepLinkSeatCode || savedMode === "3d" || (savedMode === null && shouldDefaultTo3d())) {
      void setViewMode("3d", false);
    }
  }

  const btnExtendHold = document.getElementById("btnExtendHold") as HTMLButtonElement | null;
  const overlapWarningBanner = document.getElementById(
    "overlapWarningBanner"
  ) as HTMLDivElement | null;
  const cancellationPolicySummary = document.getElementById(
    "cancellationPolicySummary"
  ) as HTMLDivElement | null;

  if (btnExtendHold) {
    btnExtendHold.addEventListener("click", async () => {
      btnExtendHold.disabled = true;
      const res = await extendHoldOnce(showtimeId);
      if (!res.ok || !res.data) {
        showToast(
          "Không thể gia hạn",
          getFriendlyErrorMessage(res.error, "Bạn đã sử dụng lượt gia hạn giữ ghế cho phiên này."),
          "warning"
        );
        return;
      }

      startCountdown(res.data.newHoldExpiresAt);
      btnExtendHold.textContent = "Đã gia hạn";
      showToast(
        "Đã gia hạn giữ ghế",
        `Thời gian giữ ghế được cộng thêm ${res.data.extendedMinutes} phút.`,
        "success"
      );
    });
  }

  if (currentUserId && overlapWarningBanner) {
    void checkShowtimeOverlap(showtimeId).then((res) => {
      if (res.ok && res.data?.hasOverlap && res.data.message) {
        overlapWarningBanner.textContent = res.data.message;
        overlapWarningBanner.classList.remove("d-none");
      }
    });
  }

  if (cancellationPolicySummary) {
    void getCancellationPolicies().then((res) => {
      if (!res.ok || !res.data || res.data.length === 0) {
        cancellationPolicySummary.textContent =
          "Hỗ trợ hủy vé trực tuyến trước giờ chiếu ít nhất 2 giờ.";
        return;
      }
      const lines = res.data.map((t) =>
        t.allowCancellation
          ? `• ${t.name}: hoàn ${t.refundPercentage}%`
          : `• ${t.name}: không hỗ trợ hoàn`
      );
      cancellationPolicySummary.innerHTML = `<div class="fw-medium mb-1">Chính sách hủy &amp; hoàn vé</div>${lines.join("<br />")}`;
    });
  }

  updateSummary();
}

document.addEventListener("DOMContentLoaded", initBookingWizard);
