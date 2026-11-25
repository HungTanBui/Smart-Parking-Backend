<#
.SYNOPSIS
    Simulates Smart Parking IoT slot sensor telemetry via the REST API (through API Gateway or Parking service).
.DESCRIPTION
    Publishes either a single slot sensor reading, a batch simulation, or periodic loop events while authenticating
    with a valid Admin/Manager/Staff JWT token.
.EXAMPLE
    .\scripts\simulate-sensors.ps1 -Token $jwt -LotCode "bai-xe-nguyen-hue" -SlotCode "G-A01" -Occupied $true
.EXAMPLE
    .\scripts\simulate-sensors.ps1 -Token $jwt -LotCode "bai-xe-nguyen-hue" -BatchCount 5
#>
param(
    [Parameter(Mandatory = $true)]
    [string]$Token,

    [string]$BaseUrl = "http://localhost:8080",

    [string]$LotCode = "bai-xe-nguyen-hue",

    [string]$SlotCode = "",

    [Nullable[bool]]$Occupied = $null,

    [int]$BatchCount = 0,

    [int]$FloorNumber = -1,

    [int]$RepeatCount = 1,

    [int]$DelaySeconds = 3
)

$headers = @{
    Authorization = "Bearer $Token"
    "Content-Type" = "application/json"
}

for ($i = 1; $i -le $RepeatCount; $i++) {
    if ($BatchCount -gt 0 -or [string]::IsNullOrWhiteSpace($SlotCode)) {
        $count = if ($BatchCount -gt 0) { $BatchCount } else { 5 }
        $body = @{
            lotCode     = $LotCode
            floorNumber = if ($FloorNumber -ge 0) { $FloorNumber } else { $null }
            count       = $count
            occupied    = $Occupied
        } | ConvertTo-Json

        $url = "$($BaseUrl.TrimEnd('/'))/api/v1/sensors/simulate-batch"
        $resp = Invoke-RestMethod -Uri $url -Method Post -Headers $headers -Body $body
        Write-Host "[$i/$RepeatCount] Batch simulated: $($resp.data.simulatedCount) slots in '$($resp.data.lotCode)'."
    }
    else {
        $occ = if ($null -ne $Occupied) { $Occupied } else { ($i % 2 -eq 1) }
        $body = @{
            lotCode  = $LotCode
            slotCode = $SlotCode
            occupied = $occ
        } | ConvertTo-Json

        $url = "$($BaseUrl.TrimEnd('/'))/api/v1/sensors/simulate"
        $resp = Invoke-RestMethod -Uri $url -Method Post -Headers $headers -Body $body
        Write-Host "[$i/$RepeatCount] $($resp.data.topic) occupied=$occ -> reason=$($resp.data.reason), applied=$($resp.data.applied)."
    }

    if ($i -lt $RepeatCount) {
        Start-Sleep -Seconds $DelaySeconds
    }
}
