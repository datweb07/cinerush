# ADR-009: Secondary Enterprise Cloud Proof via Azure Bicep (Container Apps + PostgreSQL Flexible Server)

- **Status:** Accepted
- **Date:** 2026-11-28
- **Phase:** Phase 10 - Enterprise Cloud Proof (IaC)

## Context

While **Render Free + Supabase/Aiven + CloudAMQP + Cloudinary** provides a permanent **\$0/month** live portfolio demo, .NET backend employers heavily value hands-on experience with **enterprise cloud providers (Azure/AWS)** and **Infrastructure as Code (Bicep/Terraform)**.

## Decision

We provide a complete, repeatable **Azure Bicep** deployment (`deploy/azure/main.bicep`) targeting **Azure Container Apps** (Consumption plan, scale-to-zero `0..2`, automatic HTTPS, `/health/live` & `/health/ready` probes) + **Azure Container Registry** + **Azure Database for PostgreSQL Flexible Server (PG 16, `PG_TRGM`)** + **Log Analytics**, paired with single-command deploy and teardown scripts (`deploy-cloud-proof.ps1`, `teardown-cloud-proof.ps1`).

## Trade-offs

- **Why Azure Bicep over raw Portal clicking:** Reproducible, version-controlled infrastructure that demonstrates IaC discipline and eliminates manual misconfiguration; the exact same `Dockerfile` runs identically on both Render Free and Azure Container Apps without code changes (portability proof!).
- **Cost Control:** Everything is scoped inside a single ephemeral Resource Group (`rg-cinerush-proof`) so `az group delete` guarantees zero orphaned disks, IPs, or registries after capturing portfolio evidence.
