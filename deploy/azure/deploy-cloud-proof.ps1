<#
.SYNOPSIS
    Deploys CineRush Phase 10 Cloud Proof to Azure Container Apps + Azure Database for PostgreSQL using Bicep.
.DESCRIPTION
    ALWAYS verify your Azure for Students ($100 credit) or Azure Free Account eligibility BEFORE running.
    Immediately after capturing portfolio screenshots, run ./teardown-cloud-proof.ps1 to delete all resources!
#>
param(
    [string]$ResourceGroup = "rg-cinerush-proof",
    [string]$Location = "southeastasia",
    [string]$UniqueSuffix = ("cr" + (Get-Random -Minimum 1000 -Maximum 9999))
)

$ErrorActionPreference = "Stop"

Write-Host "=================================================================" -ForegroundColor Yellow
Write-Host "  CineRush Phase 10 - Azure Cloud Proof Deployment (Bicep IaC)" -ForegroundColor Yellow
Write-Host "=================================================================" -ForegroundColor Yellow
Write-Host "REMINDER: Verify your Azure for Students / Free Tier credit status first!" -ForegroundColor Cyan
Write-Host "After capturing screenshots, run: ./deploy/azure/teardown-cloud-proof.ps1 -ResourceGroup $ResourceGroup" -ForegroundColor Cyan

$confirm = Read-Host "Type 'YES' to proceed with provisioning in Resource Group '$ResourceGroup' ($Location)"
if ($confirm -ne "YES") {
    Write-Host "Aborted by user." -ForegroundColor Red
    exit 0
}

# Verify Azure CLI login
az account show --query "{Subscription:name, Id:id, User:user.name}" -o table

# Generate strong ephemeral secrets for this cloud proof run
$pgPassword = "Cr#" + [Convert]::ToBase64String((1..16 | ForEach-Object { Get-Random -Maximum 256 })).Replace("/", "A").Replace("+", "B").Substring(0, 16) + "9!"
$jwtSecret = [Convert]::ToBase64String((1..40 | ForEach-Object { Get-Random -Maximum 256 }))
$webhookSecret = [Convert]::ToBase64String((1..24 | ForEach-Object { Get-Random -Maximum 256 }))

Write-Host "`n[1/4] Creating Resource Group '$ResourceGroup' in '$Location'..." -ForegroundColor Green
az group create --name $ResourceGroup --location $Location -o none

Write-Host "[2/4] Provisioning ACR, Log Analytics, Container Apps Env, and PostgreSQL 16 via Bicep..." -ForegroundColor Green
$bootstrapOut = az deployment group create `
    --resource-group $ResourceGroup `
    --template-file deploy/azure/main.bicep `
    --parameters uniqueSuffix=$UniqueSuffix pgAdminPassword=$pgPassword jwtSecretKey=$jwtSecret mockWebhookSecret=$webhookSecret useAcrImage=false `
    --query "properties.outputs" -o json | ConvertFrom-Json

$acrName = $bootstrapOut.acrName.value
$acrServer = $bootstrapOut.acrLoginServer.value
$imageTag = "${acrServer}/cinerush-web:proof"

Write-Host "[3/4] Building & pushing CineRush multi-stage Docker image in Azure (az acr build)..." -ForegroundColor Green
az acr build --registry $acrName --image cinerush-web:proof --file Dockerfile .

Write-Host "[4/4] Updating Azure Container App to run '$imageTag' with /health probes..." -ForegroundColor Green
$finalOut = az deployment group create `
    --resource-group $ResourceGroup `
    --template-file deploy/azure/main.bicep `
    --parameters uniqueSuffix=$UniqueSuffix pgAdminPassword=$pgPassword jwtSecretKey=$jwtSecret mockWebhookSecret=$webhookSecret containerImage=$imageTag useAcrImage=true `
    --query "properties.outputs" -o json | ConvertFrom-Json

$appUrl = $finalOut.appUrl.value

Write-Host "`n=================================================================" -ForegroundColor Green
Write-Host "  AZURE CLOUD PROOF DEPLOYED SUCCESSFULLY!" -ForegroundColor Green
Write-Host "=================================================================" -ForegroundColor Green
Write-Host "App URL:        $appUrl"
Write-Host "Health Ready:   $appUrl/health/ready"
Write-Host "Swagger UI:     $appUrl/swagger"
Write-Host "PostgreSQL:     $($finalOut.postgresHost.value)"
Write-Host "ACR Registry:   $acrServer"
Write-Host "`nNext steps:" -ForegroundColor Yellow
Write-Host "  1. Open $appUrl/health/ready and $appUrl/swagger to verify live HTTPS deployment."
Write-Host "  2. Capture screenshots in Azure Portal (Resource Group, Container App, PostgreSQL, live URL)."
Write-Host "  3. IMMEDIATELY teardown to prevent billing:"
Write-Host "     ./deploy/azure/teardown-cloud-proof.ps1 -ResourceGroup $ResourceGroup" -ForegroundColor Red
