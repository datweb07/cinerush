import * as signalR from "@microsoft/signalr";
import type { BookingRealtimeNotification } from "../types/seatMap";

function showToast(notification: BookingRealtimeNotification): void {
  const container = document.getElementById("realtimeToastContainer");
  if (!container) return;

  const badgeClass =
    notification.type === "BookingConfirmed" || notification.type === "TicketsReady"
      ? "text-bg-success"
      : notification.type === "SeatHoldExpired"
      ? "text-bg-warning"
      : "text-bg-info";

  const toastEl = document.createElement("div");
  toastEl.className = `toast align-items-center ${badgeClass} border-0 show mb-2`;
  toastEl.setAttribute("role", "alert");
  toastEl.innerHTML = `
    <div class="d-flex">
      <div class="toast-body small">
        <strong>${notification.type}</strong>: ${notification.message}
      </div>
      <button type="button" class="btn-close btn-close-white me-2 m-auto" aria-label="Close"></button>
    </div>
  `;

  toastEl.querySelector("button")?.addEventListener("click", () => toastEl.remove());
  container.appendChild(toastEl);
  window.setTimeout(() => toastEl.remove(), 7000);
}

function initNotifications(): void {
  const isAuthenticated = document.body.dataset.authenticated === "true";
  if (!isAuthenticated) return;

  const connection = new signalR.HubConnectionBuilder()
    .withUrl("/hubs/notifications")
    .withAutomaticReconnect([0, 2000, 5000, 15000])
    .configureLogging(signalR.LogLevel.Warning)
    .build();

  connection.on("BookingNotification", (notification: BookingRealtimeNotification) => {
    showToast(notification);
  });

  connection.start().catch(() => {
    // Non-fatal: notifications reconnect automatically on next page interaction
  });
}

document.addEventListener("DOMContentLoaded", initNotifications);
