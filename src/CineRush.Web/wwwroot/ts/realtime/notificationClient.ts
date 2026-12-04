import * as signalR from "@microsoft/signalr";
import { showToast, type ToastTone } from "../components/toast";
import type { BookingRealtimeNotification } from "../types/seatMap";

interface NotificationItemDto {
  id: string;
  type: string;
  title: string;
  message: string;
  linkUrl: string | null;
  isRead: boolean;
  createdAt: string;
}

interface NotificationListResponse {
  unreadCount: number;
  items: NotificationItemDto[];
}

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

function formatRelativeTime(isoDate: string): string {
  const date = new Date(isoDate);
  if (Number.isNaN(date.getTime())) return "";
  const diffSeconds = Math.floor((Date.now() - date.getTime()) / 1000);
  if (diffSeconds < 60) return "Vừa xong";
  if (diffSeconds < 3600) return `${Math.floor(diffSeconds / 60)} phút trước`;
  if (diffSeconds < 86400) return `${Math.floor(diffSeconds / 3600)} giờ trước`;
  return date.toLocaleDateString("vi-VN");
}

function updateBadge(unreadCount: number): void {
  const badge = document.getElementById("notifBadge");
  if (!badge) return;

  if (unreadCount > 0) {
    badge.textContent = unreadCount > 99 ? "99+" : String(unreadCount);
    badge.classList.remove("d-none");
  } else {
    badge.textContent = "0";
    badge.classList.add("d-none");
  }
}

function renderDropdownItems(items: NotificationItemDto[]): void {
  const listEl = document.getElementById("notifDropdownList");
  if (!listEl) return;

  listEl.innerHTML = "";
  if (items.length === 0) {
    const empty = document.createElement("div");
    empty.className = "px-3 py-4 text-center text-secondary small";
    empty.textContent = "Bạn chưa có thông báo nào.";
    listEl.appendChild(empty);
    return;
  }

  for (const item of items) {
    const row = document.createElement(item.linkUrl ? "a" : "button");
    row.className = `list-group-item list-group-item-action text-start px-3 py-2 ${
      item.isRead ? "opacity-75" : "fw-semibold"
    }`;
    if (row instanceof HTMLAnchorElement && item.linkUrl) {
      row.href = item.linkUrl;
    } else if (row instanceof HTMLButtonElement) {
      row.type = "button";
    }

    const header = document.createElement("div");
    header.className = "d-flex justify-content-between align-items-center gap-2";

    const titleSpan = document.createElement("span");
    titleSpan.className = "small";
    titleSpan.textContent = item.title;
    header.appendChild(titleSpan);

    if (!item.isRead) {
      const dot = document.createElement("span");
      dot.className = "rounded-circle bg-danger flex-shrink-0";
      dot.style.width = "8px";
      dot.style.height = "8px";
      header.appendChild(dot);
    }

    const messageDiv = document.createElement("div");
    messageDiv.className = "small text-secondary fw-normal mt-1";
    messageDiv.textContent = item.message;

    const timeDiv = document.createElement("div");
    timeDiv.className = "text-secondary fw-normal mt-1";
    timeDiv.style.fontSize = "0.72rem";
    timeDiv.textContent = formatRelativeTime(item.createdAt);

    row.appendChild(header);
    row.appendChild(messageDiv);
    row.appendChild(timeDiv);

    row.addEventListener("click", () => {
      if (!item.isRead) {
        void fetch(`/api/v1/notifications/${encodeURIComponent(item.id)}/read`, {
          method: "POST",
          credentials: "same-origin",
          keepalive: true,
        }).then(() => {
          void refreshNotificationBell();
        });
      }
    });

    listEl.appendChild(row);
  }
}

async function refreshNotificationBell(): Promise<void> {
  try {
    const res = await fetch("/api/v1/notifications?take=8", {
      credentials: "same-origin",
      headers: { Accept: "application/json" },
    });
    if (!res.ok) return;
    const data = (await res.json()) as NotificationListResponse;
    updateBadge(data.unreadCount);
    renderDropdownItems(data.items);
  } catch {
    // Non-fatal: ignore transient network errors
  }
}

function initNotifications(): void {
  const isAuthenticated = document.body.dataset.authenticated === "true";
  if (!isAuthenticated) return;

  void refreshNotificationBell();

  const markAllBtn = document.getElementById("notifMarkAllBtn");
  markAllBtn?.addEventListener("click", () => {
    void fetch("/api/v1/notifications/read-all", {
      method: "POST",
      credentials: "same-origin",
    }).then((res) => {
      if (res.ok) {
        void refreshNotificationBell();
      }
    });
  });

  const connection = new signalR.HubConnectionBuilder()
    .withUrl("/hubs/notifications")
    .withAutomaticReconnect([0, 2000, 5000, 15000])
    .configureLogging(signalR.LogLevel.Warning)
    .build();

  connection.on("BookingNotification", (notification: BookingRealtimeNotification) => {
    const { title, tone } = mapNotificationTitleAndTone(notification.type);
    showToast(title, localizeMessage(notification), tone, 7000);
    void refreshNotificationBell();
  });

  connection.start().catch(() => {
    // Non-fatal: will retry on next page navigation
  });
}

document.addEventListener("DOMContentLoaded", initNotifications);
