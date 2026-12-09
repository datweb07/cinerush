# CineRush - Entity Relationship Diagram (ERD)

```mermaid
erDiagram
    USERS ||--o{ REFRESH_TOKENS : "has"
    USERS ||--o{ BOOKINGS : "places"
    USERS ||--o{ MOVIE_REVIEWS : "writes"

    MOVIES ||--o{ MOVIE_GENRES : "tagged"
    GENRES ||--o{ MOVIE_GENRES : "includes"
    MOVIES ||--o{ SHOWTIMES : "scheduled_in"
    MOVIES ||--o{ MOVIE_REVIEWS : "receives"

    CINEMAS ||--o{ AUDITORIUMS : "contains"
    AUDITORIUMS ||--o{ SEATS : "layout"
    AUDITORIUMS ||--o{ SHOWTIMES : "hosts"

    SHOWTIMES ||--o{ SHOWTIME_SEATS : "allocates"
    SEATS ||--o{ SHOWTIME_SEATS : "instantiated_as"

    BOOKINGS ||--o{ SHOWTIME_SEATS : "reserves_or_buys"
    BOOKINGS ||--o{ PAYMENTS : "paid_by"
    BOOKINGS ||--o{ TICKETS : "issues"
    VOUCHERS ||--o{ BOOKINGS : "discounts"

    USERS {
        uuid id PK
        varchar email UK
        varchar full_name
        varchar password_hash
        timestamptz created_at
    }

    REFRESH_TOKENS {
        uuid id PK
        uuid user_id FK
        varchar token_hash UK
        varchar replaced_by_token_hash
        timestamptz expires_at
        timestamptz revoked_at
        timestamptz created_at
    }

    MOVIES {
        uuid id PK
        varchar title
        varchar slug UK
        text synopsis
        varchar director
        text cast_list
        int duration_minutes
        date release_date
        varchar status
        varchar poster_url
        varchar poster_public_id
        varchar rating_label
        timestamptz created_at
    }

    GENRES {
        int id PK
        varchar name UK
        varchar slug UK
    }

    MOVIE_GENRES {
        uuid movie_id PK,FK
        int genre_id PK,FK
    }

    MOVIE_REVIEWS {
        uuid id PK
        uuid movie_id FK
        uuid user_id FK
        int rating
        text comment
        timestamptz created_at
    }

    CINEMAS {
        uuid id PK
        varchar name
        varchar city
        varchar address
        boolean is_active
    }

    AUDITORIUMS {
        uuid id PK
        uuid cinema_id FK
        varchar name
        int total_rows
        int total_cols
    }

    SEATS {
        uuid id PK
        uuid auditorium_id FK
        varchar row_label
        int col_number
        varchar seat_type
        boolean is_active
    }

    SHOWTIMES {
        uuid id PK
        uuid movie_id FK
        uuid auditorium_id FK
        timestamptz starts_at
        timestamptz ends_at
        numeric base_price
        varchar status
    }

    SHOWTIME_SEATS {
        uuid id PK
        uuid showtime_id FK
        uuid seat_id FK
        varchar status
        numeric price
        uuid held_by_user_id FK
        timestamptz hold_expires_at
        uuid booking_id FK
        xid xmin
    }

    VOUCHERS {
        uuid id PK
        varchar code UK
        varchar discount_type
        numeric discount_value
        numeric min_order_amount
        numeric max_discount_amount
        int usage_limit
        int used_count
        timestamptz valid_from
        timestamptz valid_to
        boolean is_active
    }

    BOOKINGS {
        uuid id PK
        varchar booking_code UK
        uuid user_id FK
        uuid showtime_id FK
        uuid voucher_id FK
        varchar status
        numeric subtotal_amount
        numeric discount_amount
        numeric total_amount
        timestamptz expires_at
        timestamptz confirmed_at
        timestamptz cancelled_at
        timestamptz created_at
    }

    PAYMENTS {
        uuid id PK
        uuid booking_id FK
        varchar provider
        varchar provider_tx_id UK
        varchar status
        numeric amount
        timestamptz paid_at
        timestamptz refunded_at
        timestamptz created_at
    }

    TICKETS {
        uuid id PK
        uuid booking_id FK
        uuid showtime_seat_id FK
        varchar ticket_code UK
        varchar qr_payload_hash UK
        varchar qr_image_url
        varchar qr_image_public_id
        varchar status
        timestamptz checked_in_at
        uuid checked_in_by_user_id FK
        timestamptz created_at
    }

    IDEMPOTENCY_RECORDS {
        varchar key PK
        uuid user_id
        varchar request_hash
        int response_status
        text response_body
        timestamptz created_at
        timestamptz expires_at
    }

    PROCESSED_MESSAGES {
        uuid message_id PK
        varchar consumer_name
        timestamptz processed_at
    }
```

## Ghi chú thiết kế cốt lõi

1. **`seats` vs `showtime_seats`:** `seats` là sơ đồ ghế vật lý cố định của phòng chiếu; `showtime_seats` là từng ghế cho một suất chiếu cụ thể với ràng buộc `UNIQUE(showtime_id, seat_id)` và cột hệ thống `xmin` của PostgreSQL làm optimistic concurrency token.
2. **Cloudinary metadata (`poster_public_id`, `qr_image_public_id`):** Lưu `public_id` song song với `url` để có thể xóa/thay thế ảnh sạch sẽ trên Cloudinary khi cập nhật poster hoặc hủy vé.
3. **Chỉ mục hiệu năng (Phase 5):** Migration ban đầu (`InitialCreate`) chỉ tạo PK, FK và Unique constraints cốt lõi; các index tìm kiếm (`pg_trgm`, `tsvector` GIN) và composite covering index sẽ được thêm ở Phase 5 để đo `EXPLAIN ANALYZE` TRƯỚC và SAU một cách trung thực.


---

## Mở rộng Schema (Phases 2–7 - Additive Migrations)

Tất cả các bảng và cột dưới đây được thêm mới hoàn toàn theo hướng cộng thêm (không sửa/xóa migration cũ):

- **Catalog & Cinema Metadata (`AddMovieAndCinemaMetadata`)**: `movies` (+`backdrop_url`, `trailer_url`, `language`, `format`, `is_featured`), `cinemas` (+`phone`, `image_url`, `latitude`, `longitude`, `opening_hours`).
- **F&B & Payment Method (`AddFoodItemsAndPaymentMethod`)**: `food_items`, `order_food_items`, `payments` (+`payment_method`).
- **Account & Notifications (`AddNotificationsProfileAndSessionMetadata`)**: `notifications` (index `ix_notifications_user_read_created`), `users` (+`avatar_url`, `avatar_public_id`, `date_of_birth`), `refresh_tokens` (+`device_info`, `ip_address`).
- **Loyalty, Watchlist, Wallet & Review Moderation (`AddLoyaltyWatchlistUserVouchersAndReviewReports`)**: `favorites`, `membership_tiers`, `loyalty_transactions` (filtered unique index `ux_loyalty_tx_user_idempotency`), `user_vouchers`, `review_reports`, `users` (+`loyalty_points`, `lifetime_loyalty_points`, `membership_tier_id`), `movie_reviews` (+`is_verified_viewer`, `is_hidden`).
- **Admin P0 Operations (`AddAuditLogsAndPricingRules`)**: `audit_logs`, `pricing_rules`.
- **Admin P1 CMS, Settings & Staff Check-In Logs (`AddCmsContactSettingsAndCheckInLogs`)**: `banners`, `cms_pages`, `faqs`, `contact_messages`, `system_settings`, `ticket_check_ins`.


---

## Extended Domain Tables (3D Geometry, Pricing, Wallet, Operations & Privacy)

The following additive tables and columns extend the core schema without modifying or dropping any legacy columns:

- **`auditoriums` (additive columns)**: `experience`, `screen_width_m`, `screen_height_m`, `screen_curvature`, `screen_distance_m`, `row_pitch_m`, `seat_pitch_m`, `riser_height_m`, `aisle_after_columns`, `layout_version`.
- **`seats` (additive column)**: `is_accessible`.
- **`ticket_categories`**: Configurable ticket types (`ADULT`, `STUDENT`, `CHILD`, `SENIOR`, `MEMBER`) with channel availability (`online_enabled`, `pos_enabled`) and `requires_id_check`.
- **`seat_surcharge_rules`**: Priority-ordered surcharges by `seat_type` and `experience` (defaults reproduce VIP x1.25, Couple x2.10).
- **`cancellation_policy_tiers`**: Tiered refund schedule (`min_hours_before_showtime`, `refund_percentage`, `allow_cancellation`).
- **`wallet_accounts` & `wallet_ledger_entries`**: Append-only CineRush store-credit ledger with unique `idempotency_key` and row-level locking (`FOR UPDATE`).
- **`gift_cards`**: Redeemable e-gift cards (`code` unique, `initial_balance`, `remaining_balance`, `expires_at`).
- **`invoice_requests`**: VAT invoice requests (`booking_id` unique, `invoice_number`, `tax_code`, `company_name`, `company_address`, `recipient_email`).
- **`cinema_food_inventories`**: Per-cinema F&B stock tracking (`(cinema_id, food_item_id)` unique, `stock_quantity`, `is_available`).
- **`birthday_rewards`**: Idempotent annual birthday voucher issuance (`(user_id, reward_year)` unique).
- **`seat_blocks`**: Per-showtime maintenance/VIP/internal seat blocks (`showtime_id`, `showtime_seat_id`, `reason`, `is_active`).
- **`cash_shifts`**: Staff POS shift open/close and cash reconciliation (`opening_cash`, `expected_cash`, `actual_cash`, `variance`).
- **`cinema_staff_assignments`**: Cinema-scoped RBAC (`(user_id, cinema_id)` unique, `role_scope`).
- **`notification_preferences`**: Per-channel email/in-app preferences, marketing/cookie consent timestamps, and unique `unsubscribe_token`.
