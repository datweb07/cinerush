import { Html5Qrcode } from "html5-qrcode";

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

interface ProblemError {
  title?: string;
  detail?: string;
  errorCode?: string;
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

  function renderResult(ok: boolean, data: CheckInSuccess | ProblemError): void {
    resultPanel.className = `alert ${ok ? "alert-success" : "alert-danger"} shadow-sm`;
    if (ok) {
      const ticket = data as CheckInSuccess;
      resultPanel.innerHTML = `
        <div class="fw-bold fs-5 mb-1">VALID TICKET — CHECKED IN</div>
        <div class="small">
          <strong>${ticket.movieTitle}</strong> &bull; Seat <span class="badge bg-dark">${ticket.seatCode}</span><br/>
          Ticket: <code>${ticket.ticketCode}</code> &bull; Booking: <code>${ticket.bookingCode}</code><br/>
          Customer: ${ticket.customerName} &bull; ${ticket.cinemaName} (${ticket.auditoriumName})
        </div>
      `;
      prependHistory(true, `${ticket.ticketCode} — Seat ${ticket.seatCode} (${ticket.movieTitle})`);
    } else {
      const err = data as ProblemError;
      resultPanel.innerHTML = `
        <div class="fw-bold fs-5 mb-1">CHECK-IN REJECTED (${err.errorCode ?? "ERROR"})</div>
        <div class="small">${err.detail ?? err.title ?? "Invalid ticket."}</div>
      `;
      prependHistory(false, `${err.errorCode ?? "REJECTED"}: ${err.detail ?? "Invalid ticket"}`);
    }
  }

  function prependHistory(ok: boolean, text: string): void {
    const li = document.createElement("li");
    li.className = "list-group-item d-flex justify-content-between align-items-center small";
    li.innerHTML = `
      <span>
        <span class="badge ${ok ? "bg-success" : "bg-danger"} me-2">${ok ? "OK" : "FAIL"}</span>
        ${text}
      </span>
      <span class="text-muted">${new Date().toLocaleTimeString()}</span>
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

    try {
      const res = await fetch("/api/v1/staff/checkin", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ qrPayloadOrCode: trimmed }),
      });
      const body = await res.json();
      renderResult(res.ok, body);
    } catch {
      renderResult(false, { errorCode: "NETWORK_ERROR", detail: "Could not reach check-in server." });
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
    } catch (err) {
      renderResult(false, {
        errorCode: "CAMERA_UNAVAILABLE",
        detail: `Could not open camera (${String(err)}). Use manual ticket code input below.`,
      });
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
