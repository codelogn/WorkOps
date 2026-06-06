# WinWork MCP Server Configuration Script for VS Code
# This script adds WinWork as an MCP server in VS Code settings

param(
    [Parameter(Mandatory=$true)]
    [string]$ApiKey,
    
    [Parameter(Mandatory=$false)]
    [string]$ServerUrl = "http://127.0.0.1:5837/mcp",
    
    [Parameter(Mandatory=$false)]
    [switch]$UseHttps
)

$settingsPath = "$env:APPDATA\Code\User\settings.json"

# Check if VS Code settings exist
if (-not (Test-Path $settingsPath)) {
    Write-Host "VS Code settings.json not found at: $settingsPath" -ForegroundColor Red
    Write-Host "Please make sure VS Code is installed and has been run at least once." -ForegroundColor Yellow
    exit 1
}

Write-Host "Reading VS Code settings..." -ForegroundColor Cyan

# Read current settings
$settingsContent = Get-Content $settingsPath -Raw
$settings = $settingsContent | ConvertFrom-Json

# Prepare MCP server configuration
$mcpServerConfig = @{
    winwork = @{
        command = "node"
        args = @()
        transport = @{
            type = if ($UseHttps) { "https" } else { "http" }
            url = $ServerUrl
            headers = @{
                Authorization = "Bearer $ApiKey"
                "Content-Type" = "application/json"
            }
        }
    }
}

# Add rejectUnauthorized for HTTPS with self-signed certs
if ($UseHttps) {
    $mcpServerConfig.winwork.transport.rejectUnauthorized = $false
}

# Check if MCP servers config exists
if (-not $settings.PSObject.Properties['github.copilot.chat.mcpServers']) {
    # Create new MCP servers config
    $settings | Add-Member -NotePropertyName 'github.copilot.chat.mcpServers' -NotePropertyValue $mcpServerConfig -Force
    Write-Host "Added new MCP servers configuration" -ForegroundColor Green
} else {
    # Update existing MCP servers config
    if (-not $settings.'github.copilot.chat.mcpServers'.PSObject.Properties['winwork']) {
        $settings.'github.copilot.chat.mcpServers' | Add-Member -NotePropertyName 'winwork' -NotePropertyValue $mcpServerConfig.winwork -Force
        Write-Host "Added WinWork to existing MCP servers" -ForegroundColor Green
    } else {
        $settings.'github.copilot.chat.mcpServers'.winwork = $mcpServerConfig.winwork
        Write-Host "Updated WinWork MCP server configuration" -ForegroundColor Green
    }
}

# Backup original settings
$backupPath = "$settingsPath.backup-$(Get-Date -Format 'yyyyMMdd-HHmmss')"
Copy-Item $settingsPath $backupPath
Write-Host "Backup created: $backupPath" -ForegroundColor Gray

# Save updated settings
$settings | ConvertTo-Json -Depth 10 | Set-Content $settingsPath -Encoding UTF8

Write-Host ""
Write-Host "WinWork MCP Server Configuration Complete!" -ForegroundColor Green
Write-Host ""
Write-Host "Configuration Details:" -ForegroundColor Cyan
Write-Host "  Server Name: winwork" -ForegroundColor White
Write-Host "  URL: $ServerUrl" -ForegroundColor White
$protocol = if ($UseHttps) { "HTTPS" } else { "HTTP" }
Write-Host "  Protocol: $protocol" -ForegroundColor White
Write-Host "  API Key: $($ApiKey.Substring(0, 10))..." -ForegroundColor White
Write-Host ""
Write-Host "Next Steps:" -ForegroundColor Yellow
Write-Host "1. Restart VS Code completely" -ForegroundColor White
Write-Host "2. Open GitHub Copilot Chat" -ForegroundColor White
Write-Host "3. The winwork MCP server should now be available" -ForegroundColor White
Write-Host ""
Write-Host "Test the connection with:" -ForegroundColor Cyan
Write-Host "  @winwork search for links about test" -ForegroundColor Gray
Write-Host ""
Write-Host "Note: Make sure WinWork MCP server is running (check Settings -> MCP Server)" -ForegroundColor Yellow
