<#
.SYNOPSIS
    Starts the WinWork remote app development environment.
.DESCRIPTION
    Launches MySQL (Docker), Flask backend, and React frontend in parallel.
    Press Ctrl+C to stop all services.
.NOTES
    Prerequisites: Docker Desktop, Python 3.12+, Node.js 18+, pip, npm
#>

param(
    [switch]$SkipDocker,
    [switch]$SkipBackend,
    [switch]$SkipFrontend,
    [switch]$BuildFrontend
)

$ErrorActionPreference = "Continue"
$ScriptRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$BackendDir = Join-Path (Split-Path $ScriptRoot -Parent) "apps\web"
$FrontendDir = Join-Path $BackendDir "frontend"

# -- Colors --
function Write-Step($msg) { Write-Host "`n>> $msg" -ForegroundColor Cyan }
function Write-Ok($msg)   { Write-Host "  [OK] $msg" -ForegroundColor Green }
function Write-Warn($msg) { Write-Host "  [!!] $msg" -ForegroundColor Yellow }
function Write-Err($msg)  { Write-Host "  [ERR] $msg" -ForegroundColor Red }

# -- Prerequisite checks --
Write-Host "`n+==========================================+" -ForegroundColor Magenta
Write-Host "|   WinWork Dev Environment Launcher       |" -ForegroundColor Magenta
Write-Host "+==========================================+" -ForegroundColor Magenta

Write-Step "Checking prerequisites..."

if (-not $SkipDocker) {
    if (-not (Get-Command docker -ErrorAction SilentlyContinue)) {
        Write-Err "Docker not found. Install Docker Desktop or use -SkipDocker."
        exit 1
    }
    # Check Docker daemon
    $dockerInfo = docker info 2>&1
    if ($LASTEXITCODE -ne 0) {
        Write-Err "Docker daemon is not running. Start Docker Desktop first."
        exit 1
    }
    Write-Ok "Docker"
}

if (-not $SkipBackend) {
    if (-not (Get-Command python -ErrorAction SilentlyContinue)) {
        Write-Err "Python not found. Install Python 3.12+."
        exit 1
    }
    $pyVer = python --version 2>&1
    Write-Ok "Python ($pyVer)"
}

if (-not $SkipFrontend) {
    if (-not (Get-Command node -ErrorAction SilentlyContinue)) {
        Write-Err "Node.js not found. Install Node.js 18+."
        exit 1
    }
    if (-not (Get-Command npm -ErrorAction SilentlyContinue)) {
        Write-Err "npm not found."
        exit 1
    }
    $nodeVer = node --version 2>&1
    Write-Ok "Node.js ($nodeVer)"
}

# -- Track background jobs for cleanup --
$jobs = @()

try {
    # -- 1. Docker Compose - MySQL --
    if (-not $SkipDocker) {
        Write-Step "Starting MySQL (Docker Compose)..."
        Push-Location $BackendDir

        # Start only the db service (not the api container)
        $null = cmd /c "docker compose up -d db 2>&1"
        if ($LASTEXITCODE -ne 0) {
            # Fallback to docker-compose (v1)
            $null = cmd /c "docker-compose up -d db 2>&1"
        }

        Write-Ok "MySQL container starting on port 3306"

        # Wait for MySQL to be healthy
        Write-Host "  Waiting for MySQL to be ready..." -ForegroundColor Gray -NoNewline
        $maxWait = 60
        $waited = 0
        while ($waited -lt $maxWait) {
            $health = cmd /c "docker inspect --format={{.State.Health.Status}} winwork-mysql 2>nul"
            if ($health -eq "healthy") {
                Write-Host " ready!" -ForegroundColor Green
                break
            }
            Start-Sleep -Seconds 2
            $waited += 2
            Write-Host "." -NoNewline -ForegroundColor Gray
        }
        if ($waited -ge $maxWait) {
            Write-Warn "MySQL health check timed out after ${maxWait}s - continuing anyway"
        }
        Pop-Location
    }

    # -- 2. Flask Backend --
    if (-not $SkipBackend) {
        Write-Step "Starting Flask backend..."
        Push-Location $BackendDir

        # Create/activate venv if needed
        $venvDir = Join-Path $BackendDir ".venv"
        if (-not (Test-Path $venvDir)) {
            Write-Host "  Creating Python virtual environment..." -ForegroundColor Gray
            python -m venv .venv
        }

        $venvPython = Join-Path $venvDir "Scripts\python.exe"
        $venvPip = Join-Path $venvDir "Scripts\pip.exe"

        # Install dependencies
        Write-Host "  Installing Python dependencies..." -ForegroundColor Gray
        & $venvPip install -r requirements.txt --quiet 2>&1 | Out-Null

        # Set environment for development
        $env:FLASK_ENV = "development"
        $env:FLASK_DEBUG = "1"

        # Start Flask in background
        $backendJob = Start-Job -ScriptBlock {
            param($venvPython, $backendDir)
            Set-Location $backendDir
            & $venvPython wsgi.py
        } -ArgumentList $venvPython, $BackendDir

        $jobs += $backendJob
        Write-Ok "Flask API starting on http://localhost:5000 (Job ID: $($backendJob.Id))"
        Pop-Location

        # Give Flask a moment to start
        Start-Sleep -Seconds 3
    }

    # -- 3. React Frontend --
    if (-not $SkipFrontend) {
        Write-Step "Starting React frontend..."
        Push-Location $FrontendDir

        # Install npm dependencies if node_modules missing
        if (-not (Test-Path (Join-Path $FrontendDir "node_modules"))) {
            Write-Host "  Installing npm dependencies..." -ForegroundColor Gray
            npm install --silent 2>&1 | Out-Null
        }

        if ($BuildFrontend) {
            Write-Step "Building frontend for production..."
            npm run build
            Write-Ok "Production build complete in dist/"
            Pop-Location
        } else {
            # Start Vite dev server in background
            $frontendJob = Start-Job -ScriptBlock {
                param($frontendDir)
                Set-Location $frontendDir
                npm run dev
            } -ArgumentList $FrontendDir

            $jobs += $frontendJob
            Write-Ok "Vite dev server starting on http://localhost:3000 (Job ID: $($frontendJob.Id))"
            Pop-Location

            Start-Sleep -Seconds 3
        }
    }

    # -- Summary --
    Write-Host "`n+==========================================+" -ForegroundColor Green
    Write-Host "|   All services started!                  |" -ForegroundColor Green
    Write-Host "+------------------------------------------+" -ForegroundColor Green
    if (-not $SkipDocker)   { Write-Host "|   MySQL:    localhost:3306               |" -ForegroundColor Green }
    if (-not $SkipBackend)  { Write-Host "|   API:      http://localhost:5000        |" -ForegroundColor Green }
    if (-not $SkipFrontend -and -not $BuildFrontend) {
        Write-Host "|   Web App:  http://localhost:3000        |" -ForegroundColor Green
    }
    Write-Host "+------------------------------------------+" -ForegroundColor Green
    Write-Host "|   Default login: admin / admin123        |" -ForegroundColor Green
    Write-Host "|   Press Ctrl+C to stop all services      |" -ForegroundColor Green
    Write-Host "+==========================================+" -ForegroundColor Green

    # Keep script alive and stream output
    Write-Host "`n-- Streaming service output (Ctrl+C to stop) --`n" -ForegroundColor Gray
    while ($true) {
        foreach ($job in $jobs) {
            $output = Receive-Job -Job $job -ErrorAction SilentlyContinue
            if ($output) { $output | ForEach-Object { Write-Host $_ } }

            if ($job.State -eq "Failed") {
                Write-Err "Job $($job.Id) ($($job.Name)) failed:"
                Receive-Job -Job $job -ErrorAction SilentlyContinue | ForEach-Object { Write-Host "  $_" -ForegroundColor Red }
            }
        }
        Start-Sleep -Seconds 1
    }
}
finally {
    # -- Cleanup --
    Write-Host "`n" -NoNewline
    Write-Step "Shutting down..."

    # Stop background jobs
    foreach ($job in $jobs) {
        if ($job.State -eq "Running") {
            Stop-Job -Job $job -ErrorAction SilentlyContinue
            Write-Ok "Stopped job $($job.Id)"
        }
        Remove-Job -Job $job -Force -ErrorAction SilentlyContinue
    }

    # Stop Docker containers
    if (-not $SkipDocker) {
        Push-Location $BackendDir
        Write-Host "  Stopping Docker containers..." -ForegroundColor Gray
        $null = cmd /c "docker compose stop db 2>&1"
        if ($LASTEXITCODE -ne 0) {
            $null = cmd /c "docker-compose stop db 2>&1"
        }
        Write-Ok "MySQL container stopped"
        Pop-Location
    }

    Write-Host "`nAll services stopped.`n" -ForegroundColor Green
}
