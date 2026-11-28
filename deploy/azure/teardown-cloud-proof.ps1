<#
.SYNOPSIS
    Deletes the entire Azure Cloud Proof Resource Group so ZERO ongoing charges occur.
#>
param(
    [string]$ResourceGroup = "rg-cinerush-proof"
)

$ErrorActionPreference = "Stop"

Write-Host "Deleting Azure Resource Group '$ResourceGroup' and ALL contained resources (ACR, Container App, PostgreSQL, Log Analytics)..." -ForegroundColor Yellow
az group delete --name $ResourceGroup --yes

$exists = az group exists --name $ResourceGroup
if ($exists -eq "false") {
    Write-Host "VERIFIED: Resource Group '$ResourceGroup' has been completely deleted (0 remaining billable resources)." -ForegroundColor Green
} else {
    Write-Host "WARNING: Resource Group still reports exists=$exists. Check Azure Portal Cost Management!" -ForegroundColor Red
}
