import { escapeHtml } from "../utils/format";

export type ToastTone = "success" | "danger" | "warning" | "info";

export function showToast(
  title: string,
  message: string,
  tone: ToastTone = "info",
  durationMs = 6000
): void {
  const container = document.getElementById("realtimeToastContainer");
  if (!container) return;

  const toneClass =
    tone === "success"
      ? "text-bg-success"
      : tone === "danger"
        ? "text-bg-danger"
        : tone === "warning"
          ? "text-bg-warning"
          : "text-bg-dark border border-secondary";

  const toastEl = document.createElement("div");
  toastEl.className = `toast align-items-center ${toneClass} border-0 show mb-2 shadow`;
  toastEl.setAttribute("role", "status");
  toastEl.setAttribute("aria-live", "polite");
  toastEl.innerHTML = `
    <div class="d-flex">
      <div class="toast-body small">
        <div class="fw-semibold">${escapeHtml(title)}</div>
        <div>${escapeHtml(message)}</div>
      </div>
      <button type="button" class="btn-close ${tone === "warning" ? "" : "btn-close-white"} me-2 m-auto" aria-label="Đóng thông báo"></button>
    </div>
  `;

  toastEl.querySelector("button")?.addEventListener("click", () => toastEl.remove());
  container.appendChild(toastEl);
  window.setTimeout(() => toastEl.remove(), durationMs);
}
