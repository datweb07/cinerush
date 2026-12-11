function renderTicketCanvasAndDownload(card: HTMLElement): void {
  const movieTitle = card.dataset.movieTitle ?? "CineRush";
  const cinema = card.dataset.cinema ?? "";
  const showtime = card.dataset.showtime ?? "";
  const bookingCode = card.dataset.bookingCode ?? "";
  const ticketCode = card.dataset.ticketCode ?? "ticket";
  const seatCode = card.dataset.seatCode ?? "";
  const qrUrl = card.dataset.qrUrl ?? "";

  const canvas = document.createElement("canvas");
  canvas.width = 760;
  canvas.height = 360;
  const ctx = canvas.getContext("2d");
  if (!ctx) return;

  // Printable light-paper e-ticket canvas (always light ivory paper + charcoal ink + royal blue)
  const paperBg = "#fdfdfd";
  const ink = "#0a0a0a";
  const royal = "#134bce";
  const muted = "#525866";

  ctx.fillStyle = paperBg;
  ctx.fillRect(0, 0, canvas.width, canvas.height);

  // Left accent bar
  ctx.fillStyle = ink;
  ctx.fillRect(0, 0, 12, canvas.height);

  // Text content
  ctx.fillStyle = royal;
  ctx.font = "600 18px system-ui, sans-serif";
  ctx.fillText("CINERUSH E-TICKET", 40, 48);

  ctx.fillStyle = ink;
  ctx.font = "600 28px system-ui, sans-serif";
  ctx.fillText(movieTitle.slice(0, 34), 40, 96);

  ctx.fillStyle = muted;
  ctx.font = "16px system-ui, sans-serif";
  ctx.fillText(cinema, 40, 134);
  ctx.fillText(`Suất chiếu: ${showtime}`, 40, 164);

  ctx.fillStyle = ink;
  ctx.font = "600 36px system-ui, sans-serif";
  ctx.fillText(`GHẾ ${seatCode}`, 40, 230);

  ctx.fillStyle = muted;
  ctx.font = "15px monospace";
  ctx.fillText(`Mã đơn: ${bookingCode}`, 40, 282);
  ctx.fillText(`Mã vé : ${ticketCode}`, 40, 310);

  const triggerDownload = () => {
    const link = document.createElement("a");
    link.download = `CineRush-${ticketCode}-${seatCode}.png`;
    link.href = canvas.toDataURL("image/png");
    link.click();
  };

  if (!qrUrl) {
    triggerDownload();
    return;
  }

  const qrImg = new Image();
  qrImg.crossOrigin = "anonymous";
  qrImg.onload = () => {
    ctx.fillStyle = "#ffffff";
    ctx.fillRect(500, 65, 220, 220);
    ctx.drawImage(qrImg, 512, 77, 196, 196);
    triggerDownload();
  };
  qrImg.onerror = () => {
    triggerDownload();
  };
  qrImg.src = qrUrl;
}

function initTicketConfirmation(): void {
  const root = document.getElementById("ticketConfirmationApp");
  if (!root) return;

  const printBtn = document.getElementById("btnPrintTicket");
  printBtn?.addEventListener("click", () => {
    window.print();
  });

  document.querySelectorAll<HTMLButtonElement>("[data-download-ticket-png]").forEach((btn) => {
    btn.addEventListener("click", () => {
      const card = btn.closest<HTMLElement>("[data-ticket-card]");
      if (card) {
        renderTicketCanvasAndDownload(card);
      }
    });
  });

  // If QR codes are still being generated asynchronously by RabbitMQ consumer, refresh once after 3s
  const vatForm = document.getElementById("vatInvoiceForm") as HTMLFormElement | null;
  const vatAlert = document.getElementById("vatInvoiceAlert") as HTMLDivElement | null;
  vatForm?.addEventListener("submit", async (e) => {
    e.preventDefault();
    const bookingId = vatForm.dataset.bookingId ?? "";
    const fd = new FormData(vatForm);
    try {
      const res = await fetch("/api/v1/invoices", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({
          bookingId,
          taxCode: String(fd.get("taxCode") ?? ""),
          companyName: String(fd.get("companyName") ?? ""),
          companyAddress: String(fd.get("companyAddress") ?? ""),
          recipientEmail: String(fd.get("recipientEmail") ?? ""),
        }),
      });
      const data = (await res.json()) as { invoiceNumber?: string; detail?: string };
      if (!res.ok) {
        if (vatAlert) {
          vatAlert.className = "alert alert-danger py-2 small";
          vatAlert.textContent = data.detail ?? "Không thể xuất hóa đơn VAT.";
        }
        return;
      }
      if (vatAlert) {
        vatAlert.className = "alert alert-success py-2 small";
        vatAlert.textContent = `Đã phát hành hóa đơn VAT ${data.invoiceNumber ?? ""}. Bạn có thể bấm "Tải biên nhận / Hóa đơn PDF" phía trên.`;
      }
    } catch {
      if (vatAlert) {
        vatAlert.className = "alert alert-danger py-2 small";
        vatAlert.textContent = "Lỗi kết nối máy chủ khi gửi yêu cầu hóa đơn.";
      }
    }
  });

  if (root.dataset.hasPendingQr === "true") {
    window.setTimeout(() => {
      window.location.reload();
    }, 3000);
  }
}

document.addEventListener("DOMContentLoaded", initTicketConfirmation);
