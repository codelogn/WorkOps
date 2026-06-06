try {
    $response = Invoke-RestMethod -Uri "http://127.0.0.1:5837/mcp" -Method POST `
        -Headers @{"Authorization"="Bearer JnfOQRgEHHgpXOVyxT1Pda02wrmBWqEM";"Content-Type"="application/json"} `
        -Body '{"jsonrpc":"2.0","method":"search_links","params":{"query":"docker"},"id":1}'
    
    Write-Host "=== SEARCH TEST RESULTS ===" -ForegroundColor Cyan
    Write-Host "Query: docker" -ForegroundColor Yellow
    Write-Host "Found: $($response.result.links.Count) links" -ForegroundColor Green
    
    if ($response.result.links.Count -gt 0) {
        Write-Host "`nFirst 3 results:" -ForegroundColor Green
        $response.result.links | Select-Object -First 3 Name, Url | Format-Table -AutoSize
    }
} catch {
    Write-Host "ERROR: $($_.Exception.Message)" -ForegroundColor Red
}
