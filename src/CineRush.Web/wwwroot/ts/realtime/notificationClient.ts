import * as signalR from "@microsoft/signalr";
import { showToast, type ToastTone } from "../components/toast";
import type { BookingRealtimeNotification } from "../types/seatMap";

function mapNotificationTitleAndTone(type: string): { title: string; tone: ToastTone } {
  switch (type) {
    case "BookingConfirmed":
      return { title: "Đặt vé thành công", tone: "success" };
    case "TicketsReady":
      return { title: "Vé điện tử đã sẵn sàng", tone: "success" };
    case "SeatHoldExpired":
      return { title: "Hết thời gian giữ ghế", tone: "warning" };
    default:
      return { title: "Thông báo CineRush", tone: "info" };
  }
}

function localizeMessage(notification: BookingRealtimeNotification): string {
  switch (notification.type) {
    case "BookingConfirmed":
      return `Đơn đặt vé ${notification.bookingCode} đã được xác nhận.`;
    case "TicketsReady":
      return `Vé QR cho đơn ${notification.bookingCode} đã sẵn sàng trong mục Vé của tôi.`;
    case "SeatHoldExpired":
      return "Thời gian giữ ghế đã hết và ghế đã được trả lại sơ đồ.";
    default:
      return notification.message;
  }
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
    const { title, tone } = mapNotificationTitleAndTone(notification.type);
    showToast(title, localizeMessage(notification), tone, 7000);
  });

  connection.start().catch(() => {
    // Non-fatal: will retry on next page navigation
  });
}

document.addEventListener("DOMContentLoaded", initNotifications);
