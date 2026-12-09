# CineRush - High-Concurrency Cinema Ticket Booking System (.NET 10 LTS)

[![CI/CD](https://img.shields.io/badge/CI%2FCD-GitHub%20Actions-2088FF?logo=githubactions&logoColor=white)](./.github/workflows/ci-cd.yml)
[![.NET 10 LTS](https://img.shields.io/badge/.NET-10.0%20LTS-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![PostgreSQL 16](https://img.shields.io/badge/PostgreSQL-16-4169E1?logo=postgresql&logoColor=white)](https://www.postgresql.org/)
[![Valkey / Redis](https://img.shields.io/badge/Valkey%20%2F%20Redis-Cache%20%26%20Backplane-DC382D?logo=redis&logoColor=white)](https://valkey.io/)
[![RabbitMQ](https://img.shields.io/badge/RabbitMQ-Async%20Queue%20%2B%20DLQ-FF6600?logo=rabbitmq&logoColor=white)](https://www.rabbitmq.com/)

**CineRush** is a production-styled, full-stack cinema ticket booking platform built with **ASP.NET Core (.NET 10 LTS)**, **Clean Architecture**, **PostgreSQL**, **Valkey/Redis**, **RabbitMQ**, **SignalR**, **TypeScript (`esbuild`)**, **OpenTelemetry / Prometheus / Grafana**, and **Testcontainers** - engineered to survive flash-sale concurrency spikes and **\$0 free-tier cloud constraints** (cold starts, connection poolers, ephemeral disks, and blocked SMTP ports).

### Customer - Minimalist Landing & Quick Booking
![CineRush Customer Home](./docs/screenshots/01-home-minimalist.png)
