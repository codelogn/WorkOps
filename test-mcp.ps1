$baseUrl = "http://127.0.0.1:5837/mcp"
$headers = @{"Authorization"="Bearer JnfOQRgEHHgpXOVyxT1Pda02wrmBWqEM";"Content-Type"="application/json"}

function Test-MCP {
    param(
        [string]$Method,
        [object]$Params,
        [string]$Description
    )
    try {
        $body = @{jsonrpc="2.0"; method=$Method; params=$Params; id=1} | ConvertTo-Json -Compress
        $response = Invoke-RestMethod -Uri $baseUrl -Method POST -Headers $headers -Body $body
        Write-Host "=== $Description ===" -ForegroundColor Cyan
        Write-Host "Method: $Method" -ForegroundColor Yellow
        Write-Host "Result:" -ForegroundColor Green
        $response.result | ConvertTo-Json -Depth 5 | Write-Host
    } catch {
        Write-Host "ERROR in ${Description}: $($_.Exception.Message)" -ForegroundColor Red
    }
    Write-Host "-----------------------------"
}

# 1. Search links
Test-MCP -Method "search_links" -Params @{query=" "} -Description "Search Links"

# 2. Get link (replace with a valid link id if known)
Test-MCP -Method "get_link" -Params @{id=189} -Description "Get Link"

# 3. Add link
Test-MCP -Method "add_link" -Params @{name="Test Link"; url="https://example.com"; tags=@("test")} -Description "Add Link"

# 4. Delete link (replace with a valid link id if known)
Test-MCP -Method "delete_link" -Params @{id=1} -Description "Delete Link"

# 5. List tags
Test-MCP -Method "list_tags" -Params @{} -Description "List Tags"

# 6. Get tag (replace with a valid tag id if known)
Test-MCP -Method "get_tag" -Params @{id=1} -Description "Get Tag"

# 7. Add tag
Test-MCP -Method "add_tag" -Params @{name="TestTag"} -Description "Add Tag"

# 8. Delete tag (replace with a valid tag id if known)
Test-MCP -Method "delete_tag" -Params @{id=1} -Description "Delete Tag"

# 9. Get status
Test-MCP -Method "get_status" -Params @{} -Description "Get Status"

# Add more scenarios as needed following the same pattern
Write-Host "All MCP endpoint tests completed." -ForegroundColor Magenta
