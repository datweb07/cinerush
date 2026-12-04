import { Html5Qrcode } from "html5-qrcode";
import { apiRequest, getFriendlyErrorMessage } from "../api/httpClient";
import { escapeHtml } from "../utils/format";

interface CheckInSuccess {
  ticketCode: string;
  bookingCode: string;
  movieTitle: string;
  cinemaName: string;
  auditoriumName: string;
  showtimeStartsAt: string;
  seatCode: string;
  customerName: string;
  checkedInAt: string;
}

function initStaffScanner(): void {
  const root = document.getElementById("staffScannerApp");
  if (!root) return;

  const btnStart = document.getElementById("btnStartCamera") as HTMLButtonElement;
  const btnStop = document.getElementById("btnStopCamera") as HTMLButtonElement;
  const manualForm = document.getElementById("manualCheckInForm") as HTMLFormElement;
  const manualInput = document.getElementById("manualTicketInput") as HTMLInputElement;
  const resultPanel = document.getElementById("scanResultPanel") as HTMLDivElement;
  const historyList = document.getElementById("scanHistoryList") as HTMLUListElement;

  let scanner: Html5Qrcode | null = null;
  let lastScannedValue = "";
  let lastScannedAt = 0;

  function renderResult(ok: boolean, ticket?: CheckInSuccess, errorMessage?: string): void {
    resultPanel.className = `alert ${ok ? "alert-success" : "alert-danger"} shadow-sm`;
    if (ok && ticket) {
      resultPanel.innerHTML = `
        <div class="fw-bold fs-5 mb-1">VÉ HỢP LỆ — ĐÃ SOÁT VÉ</div>
        <div class="small">
          <strong>${escapeHtml(ticket.movieTitle)}</strong> &bull; Ghế <span class="badge text-bg-dark">${escapeHtml(ticket.seatCode)}</span><br/>
          Mã vé: <code>${escapeHtml(ticket.ticketCode)}</code> &bull; Mã đơn: <code>${escapeHtml(ticket.bookingCode)}</code><br/>
          Khách hàng: ${escapeHtml(ticket.customerName)} &bull; ${escapeHtml(ticket.cinemaName)} (${escapeHtml(ticket.auditoriumName)})
        </div>
      `;
      prependHistory(true, `${ticket.ticketCode} — Ghế ${ticket.seatCode} (${ticket.movieTitle})`);
    } else {
      const msg = errorMessage ?? "Vé không hợp lệ hoặc đã được sử dụng.";
      resultPanel.innerHTML = `
        <div class="fw-bold fs-5 mb-1">KHÔNG HỢP LỆ</div>
        <div class="small">${escapeHtml(msg)}</div>
      `;
      prependHistory(false, msg);
    }
  }

  function prependHistory(ok: boolean, text: string): void {
    const li = document.createElement("li");
    li.className =
      "list-group-item d-flex justify-content-between align-items-center small bg-transparent";
    li.innerHTML = `
      <span>
        <span class="badge ${ok ? "text-bg-success" : "text-bg-danger"} me-2">${ok ? "Hợp lệ" : "Từ chối"}</span>
        ${escapeHtml(text)}
      </span>
      <span class="text-secondary">${new Date().toLocaleTimeString("vi-VN")}</span>
    `;
    historyList.prepend(li);
    while (historyList.children.length > 15) {
      historyList.lastElementChild?.remove();
    }
  }

  async function verifyPayload(qrPayloadOrCode: string): Promise<void> {
    const trimmed = qrPayloadOrCode.trim();
    if (!trimmed) return;

    const now = Date.now();
    if (trimmed === lastScannedValue && now - lastScannedAt < 2500) {
      return;
    }
    lastScannedValue = trimmed;
    lastScannedAt = now;

    const res = await apiRequest<CheckInSuccess>("/api/v1/staff/checkin", {
      method: "POST",
      body: { qrPayloadOrCode: trimmed },
    });

    if (res.ok && res.data) {
      renderResult(true, res.data);
    } else {
      renderResult(false, undefined, getFriendlyErrorMessage(res.error, "Không thể xác thực vé."));
    }
  }

  btnStart.addEventListener("click", async () => {
    try {
      scanner = new Html5Qrcode("qrReaderContainer");
      await scanner.start(
        { facingMode: "environment" },
        { fps: 10, qrbox: { width: 240, height: 240 } },
        (decodedText) => {
          void verifyPayload(decodedText);
        },
        () => {
          // Ignore per-frame decode misses
        }
      );
      btnStart.disabled = true;
      btnStop.disabled = false;
    } catch {
      renderResult(
        false,
        undefined,
        "Không thể mở camera trên thiết bị này. Vui lòng cấp quyền camera hoặc nhập mã vé thủ công bên dưới."
      );
    }
  });

  btnStop.addEventListener("click", async () => {
    if (scanner) {
      try {
        await scanner.stop();
        scanner.clear();
      } catch {
        // Ignore stop errors
      }
      scanner = null;
    }
    btnStart.disabled = false;
    btnStop.disabled = true;
  });

  manualForm.addEventListener("submit", (ev) => {
    ev.preventDefault();
    const val = manualInput.value;
    manualInput.value = "";
    void verifyPayload(val);
  });
}

document.addEventListener("DOMContentLoaded", initStaffScanner);
