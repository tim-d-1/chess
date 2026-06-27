# deploy.ps1

[CmdletBinding()]
param (
    [string]$RegistryName = "chessreg",
    [string]$ResourceGroup = "chess",
    [string]$ServerAppName = "chess-api",
    [string]$ClientAppName = "chess-client",
    [string]$Tag = "latest",
    [switch]$SkipClient,
    [switch]$SkipServer
)

$ErrorActionPreference = "Stop"

Write-Host "=== Starting Deployment Pre-flight Checks ===" -ForegroundColor Cyan

if (-not (Get-Command az -ErrorAction SilentlyContinue)) {
    Write-Error "Azure CLI (az) is not installed or not in PATH. Please install it to proceed."
}

Write-Host "Checking Docker status..." -ForegroundColor Gray
& docker info > $null 2>&1
if ($LASTEXITCODE -ne 0) {
    Write-Error "Docker daemon is not running. Please start Docker Desktop and try again."
}
Write-Host "[OK] Docker is running." -ForegroundColor Green

if (-not $SkipServer) {
    Write-Host "Running compilation check on ASP.NET Core Server..." -ForegroundColor Gray
    Push-Location server
    try {
        & dotnet build -c Release
        if ($LASTEXITCODE -ne 0) { Write-Error "Dotnet compilation failed." }
    }
    finally {
        Pop-Location
    }
    Write-Host "[OK] Server compilation check passed." -ForegroundColor Green
}

if (-not $SkipClient) {
    Write-Host "Running compilation & production build check on React client..." -ForegroundColor Gray
    Push-Location client
    try {
        cmd /c npm run build
        if ($LASTEXITCODE -ne 0) { Write-Error "React/TypeScript compilation check failed." }
    }
    finally {
        Pop-Location
    }
    Write-Host "[OK] Client compilation check passed." -ForegroundColor Green
}

Write-Host "=== Pre-flight Checks Passed! ===" -ForegroundColor Green

Write-Host "Authenticating Docker with Azure Container Registry..." -ForegroundColor Gray
& az acr login --name $RegistryName
if ($LASTEXITCODE -ne 0) {
    Write-Error "Failed to login to ACR."
}

Write-Host "Retrieving ACR credentials..." -ForegroundColor Gray
$acrPassword = (& az acr credential show --name $RegistryName --query "passwords[0].value" -o tsv)

if (-not $SkipServer) {
    Write-Host "=== Deploying Server ===" -ForegroundColor Cyan

    $serverImage = "${RegistryName}.azurecr.io/chess-server:${Tag}"
    Write-Host "Building Docker image for server ($serverImage)..." -ForegroundColor Gray
    & docker build --platform linux/amd64 -t $serverImage ./server
    if ($LASTEXITCODE -ne 0) { Write-Error "Server Docker build failed." }

    Write-Host "Pushing server image to ACR..." -ForegroundColor Gray
    & docker push $serverImage
    if ($LASTEXITCODE -ne 0) { Write-Error "Server image push failed." }

    Write-Host "Updating Azure Container App: $ServerAppName..." -ForegroundColor Gray
    & az containerapp update --name $ServerAppName --resource-group $ResourceGroup --image $serverImage
    if ($LASTEXITCODE -ne 0) { Write-Error "Container App update failed." }

    Write-Host "[OK] Server successfully deployed." -ForegroundColor Green
}

if (-not $SkipClient) {
    Write-Host "=== Deploying Client ===" -ForegroundColor Cyan

    $clientImage = "${RegistryName}.azurecr.io/chess-client:${Tag}"
    Write-Host "Building Docker image for client ($clientImage)..." -ForegroundColor Gray
    & docker build --platform linux/amd64 -t $clientImage ./client
    if ($LASTEXITCODE -ne 0) { Write-Error "Client Docker build failed." }

    Write-Host "Pushing client image to ACR..." -ForegroundColor Gray
    & docker push $clientImage
    if ($LASTEXITCODE -ne 0) { Write-Error "Client image push failed." }

    Write-Host "Checking if Client Container App exists..." -ForegroundColor Gray
    $appExists = $null
    $oldEap = $ErrorActionPreference
    $ErrorActionPreference = "SilentlyContinue"
    try {
        $appExists = & az containerapp show --name $ClientAppName --resource-group $ResourceGroup -o json 2>$null
    }
    catch {}
    $ErrorActionPreference = $oldEap

    if (-not $appExists) {
        Write-Host "Client Container App doesn't exist. Creating new container app: $ClientAppName..." -ForegroundColor Yellow
        $envName = (& az containerapp show --name $ServerAppName --resource-group $ResourceGroup --query "properties.environmentId" -o tsv).Split("/")[-1]

        & az containerapp create `
          --name $ClientAppName `
          --resource-group $ResourceGroup `
          --environment $envName `
          --image $clientImage `
          --target-port 80 `
          --ingress external `
          --registry-server "${RegistryName}.azurecr.io" `
          --registry-username $RegistryName `
          --registry-password $acrPassword
    } else {
        Write-Host "Updating Azure Container App: $ClientAppName..." -ForegroundColor Gray
        & az containerapp update --name $ClientAppName --resource-group $ResourceGroup --image $clientImage
    }

    if ($LASTEXITCODE -ne 0) { Write-Error "Client deployment failed." }
    Write-Host "[OK] Client successfully deployed." -ForegroundColor Green
}

Write-Host "=== All Requested Deployments Completed Successfully! ===" -ForegroundColor Green
