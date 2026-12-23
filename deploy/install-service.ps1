# Mini-MES 를 Windows 서비스로 설치한다. 이미 설치되어 있으면 새 버전으로 바꾼다. (EP17)
# 관리자 PowerShell 에서: powershell -ExecutionPolicy Bypass -File dist\install-service.ps1
#Requires -RunAsAdministrator
param(
    # TrustServerCertificate 는 SQL Server 가 이 PC 에 있을 때만 쓴다
    [string] $Connection = 'Server=localhost\SQLEXPRESS;Database=MiniMES;Integrated Security=True;TrustServerCertificate=True',
    [switch] $Sqlite,
    [string] $WebUrl = 'http://localhost:5090',   # HTTPS 로 바꿨다면 그 주소
    [string] $InstallDir = (Join-Path $env:ProgramFiles 'MiniMES'),
    [string] $DataDir = (Join-Path $env:ProgramData 'MiniMES')
)
$ErrorActionPreference = 'Stop'
$services = @(
    @{ Name = 'MiniMesApi'; Folder = 'Api'; App = 'MiniMes.Api'; Check = 'http://localhost:5080/health' }
    @{ Name = 'MiniMesWeb'; Folder = 'Web'; App = 'MiniMes.Web'; Check = "$WebUrl/login" }
)

function Invoke-Checked([string] $Exe, [string[]] $Arguments) {
    & $Exe @Arguments | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "실패 ($LASTEXITCODE): $Exe $($Arguments[0])" }
}

# 1. 멈추고 파일을 바꾼다. 설정 파일(appsettings.Production.json)은 그대로 둔다.
foreach ($s in $services) {
    if (Get-Service $s.Name -ErrorAction SilentlyContinue) { Stop-Service $s.Name }
    robocopy (Join-Path $PSScriptRoot $s.Folder) (Join-Path $InstallDir $s.Folder) /MIR /XF appsettings.Production.json /R:5 /W:2 /NFL /NDL /NJH /NJS | Out-Null
    if ($LASTEXITCODE -ge 8) { throw "파일을 복사하지 못했습니다: $($s.Folder)" }
}

# 2. 서비스 등록: 전용 계정, 부팅 후 자동 시작, 죽으면 다시 시작
foreach ($s in $services) {
    if (-not (Get-Service $s.Name -ErrorAction SilentlyContinue)) {
        $exe = Join-Path $InstallDir "$($s.Folder)\$($s.App).exe"
        New-Service $s.Name -BinaryPathName "`"$exe`"" -DisplayName "Mini-MES $($s.Folder)" | Out-Null
    }
    Invoke-Checked sc.exe @('config', $s.Name, 'start=', 'delayed-auto', 'obj=', "NT SERVICE\$($s.Name)")
    Invoke-Checked sc.exe @('failure', $s.Name, 'reset=', '86400', 'actions=', 'restart/5000/restart/30000/restart/60000')
    if (-not [Diagnostics.EventLog]::SourceExists($s.App)) { New-EventLog -LogName Application -Source $s.App }
}

# 3. 데이터 폴더: 관리자와 서비스만 (S-1-5-18 = SYSTEM, S-1-5-32-544 = 관리자)
$data = Join-Path $DataDir 'data'
New-Item -ItemType Directory -Force $data | Out-Null
Invoke-Checked icacls.exe @($DataDir, '/setowner', '*S-1-5-32-544', '/T', '/Q')
Invoke-Checked icacls.exe @($DataDir, '/reset', '/T', '/Q')
Invoke-Checked icacls.exe @($DataDir, '/inheritance:r', '/grant:r', '*S-1-5-18:(OI)(CI)F', '*S-1-5-32-544:(OI)(CI)F', '/Q')
Invoke-Checked icacls.exe @($data, '/grant', 'NT SERVICE\MiniMesApi:(OI)(CI)M', '/Q')

# 4. 처음 설치할 때만 설정 파일을 만든다
foreach ($s in $services) {
    $logs = Join-Path $DataDir "logs\$($s.Folder)"
    New-Item -ItemType Directory -Force $logs | Out-Null
    Invoke-Checked icacls.exe @($logs, '/grant', "NT SERVICE\$($s.Name):(OI)(CI)M", '/Q')

    $file = Join-Path $InstallDir "$($s.Folder)\appsettings.Production.json"
    if (Test-Path $file) { continue }
    $settings = [ordered]@{ LogFolder = $logs }
    if ($s.Folder -eq 'Api') {
        $settings.Database = if ($Sqlite) { 'Sqlite' } else { 'SqlServer' }
        $settings.ConnectionStrings = @{ Mes = if ($Sqlite) { "Data Source=$data\minimes.db" } else { $Connection } }
    }
    $settings | ConvertTo-Json | Set-Content $file -Encoding UTF8
    Invoke-Checked icacls.exe @($file, '/inheritance:r', '/grant:r', '*S-1-5-18:F', '*S-1-5-32-544:F', "NT SERVICE\$($s.Name):R", '/Q')
}

# 5. DB 를 관리자 권한으로 준비하고, 서비스에는 읽기와 쓰기만 허용한다
$api = Join-Path $InstallDir 'Api\MiniMes.Api.exe'
Invoke-Checked $api @('migrate')
$config = Get-Content (Join-Path $InstallDir 'Api\appsettings.Production.json') -Raw -Encoding UTF8 | ConvertFrom-Json
if ($config.Database -eq 'SqlServer') { Invoke-Checked $api @('grant', 'NT SERVICE\MiniMesApi') }

# 6. 켜고, 정말 응답하는지 확인한다
foreach ($s in $services) {
    Start-Service $s.Name
    $ok = $false
    for ($i = 0; $i -lt 30 -and -not $ok; $i++) {
        try { $ok = (Invoke-WebRequest $s.Check -UseBasicParsing -TimeoutSec 5).StatusCode -eq 200 }
        catch { Start-Sleep -Seconds 2 }
    }
    if (-not $ok) { throw "$($s.Name) 이(가) 응답하지 않습니다. 로그를 확인하세요: $DataDir\logs" }
    Write-Output "$($s.Name) 실행 중 - $($s.Check)"
}
