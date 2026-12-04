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

  // Background
  ctx.fillStyle = "#121726";
  ctx.fillRect(0, 0, canvas.width, canvas.height);

  // Left brand stripe
  ctx.fillStyle = "#e50914";
  ctx.fillRect(0, 0, 14, canvas.height);

  // Text content
  ctx.fillStyle = "#e50914";
  ctx.font = "bold 20px system-ui, sans-serif";
  ctx.fillText("CINERUSH E-TICKET", 40, 48);

  ctx.fillStyle = "#ffffff";
  ctx.font = "bold 28px system-ui, sans-serif";
  ctx.fillText(movieTitle.slice(0, 34), 40, 96);

  ctx.fillStyle = "#a6b0c3";
  ctx.font = "16px system-ui, sans-serif";
  ctx.fillText(cinema, 40, 134);
  ctx.fillText(`Suất chiếu: ${showtime}`, 40, 164);

  ctx.fillStyle = "#f5b942";
  ctx.font = "bold 36px system-ui, sans-serif";
  ctx.fillText(`GHẾ ${seatCode}`, 40, 230);

  ctx.fillStyle = "#cbd5e1";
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
  if (root.dataset.hasPendingQr === "true") {
    window.setTimeout(() => {
      window.location.reload();
    }, 3000);
  }
}

document.addEventListener("DOMContentLoaded", initTicketConfirmation);
