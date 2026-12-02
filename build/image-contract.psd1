# The contract every host image keeps (ADR-1248, ADR-1504): build/image-contract.ps1 requires these of each image,
# beside the settings and labels its Dockerfile.test.ps1 names.
@{
    Environment = @(
        'Logging__Console__FormatterName=json'
        'Logging__Console__FormatterOptions__UseUtcTimestamp=true'
        'Logging__Console__FormatterOptions__TimestampFormat=O'
        'ASPNETCORE_URLS=https://+:8443'
        'Kestrel__Certificates__Default__Path=/etc/ncode-identity/tls/tls.crt'
        'Kestrel__Certificates__Default__KeyPath=/etc/ncode-identity/tls/tls.key'
    )
    Ports       = @('8443/tcp')
    Labels      = @('org.opencontainers.image.licenses=Apache-2.0')
}
