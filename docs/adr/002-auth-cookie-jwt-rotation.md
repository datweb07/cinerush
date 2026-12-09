# ADR-002: Dual-Scheme Auth (MVC Cookie + JWT Bearer), Refresh Token Rotation & Unified ProblemDetails

- **Status:** Accepted
- **Date:** 2026-11-27
- **Phase:** Phase 2 - Authentication, RBAC & API Foundation

## Context

CineRush serves two distinct client types from one ASP.NET Core host:
1. **Browser-rendered Razor MVC pages** (with TypeScript modules calling `/api/v1/*` and SignalR `/hubs/*`).
2. **Stateless API / Mobile / Swagger / k6 load-test clients** consuming `/api/v1/*` and `/hubs/*`.

We also need strong protection against refresh token theft and consistent error responses across every API endpoint.

## Decisions

### 1. PolicyScheme (`CineRush.SmartAuth`) Routing Cookie vs JWT Bearer
- Requests carrying `Authorization: Bearer <token>` or `/hubs/*?access_token=...` are authenticated via **JWT Bearer** (`JwtBearerDefaults.AuthenticationScheme`).
- All other requests authenticate via **ASP.NET Core Identity Cookie** (`HttpOnly`, `SameSite=Lax`, CSRF AntiForgery on MVC POST forms).
- Cookie events override `OnRedirectToLogin` and `OnRedirectToAccessDenied`: requests under `/api/*` receive RFC 7807 `ProblemDetails` JSON (`401` / `403`) instead of HTML redirects to `/Account/Login`.
- **Trade-off:** Browser TypeScript calling `/api/v1/*` uses the secure `HttpOnly` cookie (eliminating XSS token exfiltration from `localStorage`), while Swagger, k6, and external clients use JWT Bearer seamlessly with zero duplicate `[Authorize]` attributes.

### 2. Short-Lived JWT (15m) + Hashed Refresh Token Rotation (7d) with Reuse Detection
- Raw refresh tokens (64 random bytes, Base64Url) are returned once to the client; only their **SHA-256 hex digest** is persisted in `refresh_tokens.token_hash`.
- Every `POST /api/v1/auth/refresh` revokes the used token (`replaced_by_token_hash`) and issues a new pair.
- **Reuse Detection:** Presenting an already-revoked refresh token triggers immediate revocation of **all active refresh tokens** belonging to that user and returns `401` (`AUTH_REFRESH_TOKEN_REUSE_DETECTED`).
- **Trade-off:** Requires one PostgreSQL lookup/write on refresh (every 15 minutes), which is negligible compared to normal read traffic, while providing strong defense against token theft and database dumps.

### 3. Unified RFC 7807 `ProblemDetails` via `IExceptionHandler`
- `GlobalExceptionHandler` translates `FluentValidation.ValidationException` (`400`), `DomainException` (`400`/`401`/`403`/`404`/`409`/`423`), and unhandled exceptions (`500`) into consistent `application/problem+json` responses containing `errorCode` and `traceId`, while leaving non-API MVC navigation errors to `/Home/Error`.
