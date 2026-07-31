# MCP Server HTTPS Configuration Guide

## Overview

WinWork now supports HTTPS/TLS encryption for the MCP (Model Context Protocol) server. This enables secure communication between the MCP server and clients, protecting API keys and data in transit.

## Features

- ✅ HTTPS/TLS support with certificate configuration
- ✅ Certificate file browser for easy selection
- ✅ Password-protected certificate support (.pfx/.p12)
- ✅ Automatic Kestrel HTTPS configuration
- ✅ Backward compatible (HTTP still works when HTTPS is disabled)

## Configuration

### Settings Location

1. Open WinWork Settings
2. Navigate to **MCP Server** tab
3. You'll see the following HTTPS options:
   - **Enable HTTPS**: Checkbox to enable/disable HTTPS
   - **Certificate Path**: Path to your .pfx or .p12 certificate file
   - **Certificate Password**: Password for the certificate (if password-protected)

### Creating a Self-Signed Certificate

For testing or local development, you can create a self-signed certificate using PowerShell:

```powershell
# Create a self-signed certificate
$cert = New-SelfSignedCertificate `
    -Subject "CN=localhost" `
    -DnsName "localhost", "127.0.0.1" `
    -KeyAlgorithm RSA `
    -KeyLength 2048 `
    -NotBefore (Get-Date) `
    -NotAfter (Get-Date).AddYears(5) `
    -CertStoreLocation "Cert:\CurrentUser\My" `
    -FriendlyName "WinWork MCP Server Certificate" `
    -HashAlgorithm SHA256 `
    -KeyUsage DigitalSignature, KeyEncipherment, DataEncipherment `
    -TextExtension @("2.5.29.37={text}1.3.6.1.5.5.7.3.1")

# Export to PFX with password
$password = ConvertTo-SecureString -String "YourPasswordHere" -Force -AsPlainText
$certPath = "$env:USERPROFILE\Documents\winwork-mcp-cert.pfx"
Export-PfxCertificate -Cert $cert -FilePath $certPath -Password $password

Write-Host "Certificate created and exported to: $certPath"
Write-Host "Password: YourPasswordHere"
```

### Production Certificate

For production use, obtain a certificate from a trusted Certificate Authority (CA):

1. **Let's Encrypt**: Free, automated certificates (requires domain validation)
2. **Commercial CA**: DigiCert, GlobalSign, etc.
3. **Enterprise CA**: Your organization's internal CA

Export the certificate as .pfx/.p12 format with the private key.

## Setup Steps

1. **Create or obtain a certificate** (see above)

2. **Open WinWork Settings**
   - Navigate to Settings → MCP Server

3. **Configure HTTPS**
   - Check **Enable HTTPS**
   - Click **Browse...** next to Certificate Path
   - Select your .pfx/.p12 certificate file
   - Enter the **Certificate Password** if required

4. **Save Settings**
   - Click **💾 Save MCP Settings**

5. **Start the Server**
   - Check **Enable MCP Server**
   - The server will start with HTTPS on your configured port

## Connection Examples

### HTTPS Connection (default port 5837)

```bash
# Using curl
curl -k https://127.0.0.1:5837/ \
  -H "Authorization: Bearer YOUR_API_KEY" \
  -H "Content-Type: application/json" \
  -d '{"jsonrpc":"2.0","method":"tools/list","id":1}'

# Using PowerShell
$headers = @{
    "Authorization" = "Bearer YOUR_API_KEY"
    "Content-Type" = "application/json"
}
$body = '{"jsonrpc":"2.0","method":"tools/list","id":1}'
Invoke-WebRequest -Uri "https://127.0.0.1:5837/" -Headers $headers -Body $body -SkipCertificateCheck
```

**Note**: Use `-k` (curl) or `-SkipCertificateCheck` (PowerShell) for self-signed certificates.

## Troubleshooting

### Certificate Not Found

**Error**: "Could not find certificate at path..."

**Solution**: 
- Verify the certificate file path is correct
- Ensure the file has a .pfx or .p12 extension
- Check file permissions

### Invalid Password

**Error**: "The specified network password is not correct"

**Solution**:
- Verify the certificate password is correct
- If the certificate has no password, leave the password field empty

### Port Already in Use

**Error**: "Address already in use"

**Solution**:
- Change the port number in settings
- Stop other services using the same port
- Run `Get-NetTCPConnection -LocalPort 5837` to check

### Certificate Validation Failed

**Issue**: Clients reject the certificate

**Solution**:
- For self-signed certificates: Use `-k` flag (curl) or disable certificate validation in client
- For production: Use certificates from trusted CAs
- Add self-signed certificate to client's trusted certificate store

## Security Best Practices

1. **Use Strong Passwords**: Protect certificate files with strong passwords
2. **Secure Storage**: Store certificate files in secure locations with restricted access
3. **Regular Rotation**: Rotate certificates before expiration
4. **Trusted CAs**: Use certificates from trusted CAs for production
5. **API Key Security**: Use strong, randomly generated API keys
6. **Network Isolation**: Bind to 127.0.0.1 for local-only access
7. **Monitor Access**: Review MCP server logs regularly

## Certificate Formats

Supported formats:
- **.pfx** (PKCS#12): Windows standard, includes private key
- **.p12** (PKCS#12): Cross-platform, same as .pfx

Not directly supported (must convert to .pfx):
- **.pem** (PEM): Convert using OpenSSL
- **.cer/.crt** (Certificate only): Need private key

### Converting PEM to PFX

```bash
# Using OpenSSL
openssl pkcs12 -export \
  -out certificate.pfx \
  -inkey private-key.pem \
  -in certificate.pem \
  -passout pass:YourPasswordHere
```

## Technical Details

### Implementation

- **Server**: ASP.NET Core Kestrel
- **TLS Version**: TLS 1.2 and TLS 1.3
- **Certificate Loading**: X509Certificate2 with private key
- **Configuration**: Kestrel ListenOptions.UseHttps()

### Settings Storage

HTTPS settings are persisted in the database:
- `McpServerUseHttps`: Boolean (true/false)
- `McpServerCertPath`: String (file path)
- `McpServerCertPassword`: String (encrypted)

## Support

For issues or questions:
- Check the troubleshooting section above
- Review logs in the application directory
- Refer to the main documentation in `/docs`

---

**Version**: Added in build 32fa46c4 (2025-11-26)
**Status**: Production Ready ✅
