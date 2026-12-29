# Mini-MES 배포 안내

학습용 프로젝트입니다. 실제 공장에 쓰기 전에는 보안 점검을 따로 받으세요.

## 1. 배포 파일 만들기

```bash
powershell -ExecutionPolicy Bypass -File deploy\publish.ps1
```

`dist` 폴더에 `Api`(서버), `Web`(웹 화면), `Wpf`(PC 앱), `Simulator`(설비 시뮬레이터)가 만들어집니다.
서버 PC 에는 ASP.NET Core 10 런타임, WPF 를 쓰는 PC 에는 .NET 10 Desktop 런타임이 필요합니다.
보안 수정이 런타임 업데이트로 배포되므로, 항상 최신 10.0.x 버전을 설치하세요.

## 2. 첫 관리자 만들기

기본 계정이나 기본 비밀번호는 없습니다. 서버 PC 에서 직접 만듭니다. (비밀번호는 10자 이상)

```bash
dist\Api\MiniMes.Api.exe user add admin 홍길동 Manager
```

| 명령 | 하는 일 |
|---|---|
| `user add <아이디> <이름> <Manager 또는 Operator>` | 사용자 추가 |
| `user password <아이디>` | 비밀번호 변경 (쓰던 로그인은 바로 끊김) |
| `user disable <아이디>` | 계정 차단 (쓰던 로그인은 바로 끊김) |
| `equipment add <설비 코드> <이름>` | MES 에 직접 연결하는 설비 등록 (키 16자 이상) |
| `equipment key <설비 코드>` | 설비 키 변경 (연결된 설비도 바로 막힘) |
| `equipment disable <설비 코드>` | 설비 차단 |
| `migrate` | DB 만들기, 새 버전에 맞게 고치기 |
| `grant <Windows 계정>` | 서비스 계정에 읽기·쓰기만 허용 (SQL Server) |
| `import <SQLite 파일>` | SQLite 데이터를 비어 있는 SQL Server DB 로 옮기기 |
| `backup <파일>` | DB 를 고치지 않고 지금 그대로 백업 (서버가 켜져 있어도 가능) |

## 3. 직접 실행 (시험용)

```bash
powershell -ExecutionPolicy Bypass -File dist\start.ps1
```

이 PC 에서 http://localhost:5090 을 엽니다.

## 4. Windows 서비스로 설치 (계속 켜 둘 때)

관리자 PowerShell 에서 실행합니다. 기본값은 이 PC 에 설치한 SQL Server Express(`localhost\SQLEXPRESS`)이고, Windows 로그인으로 접속하므로 비밀번호가 없습니다.

```powershell
powershell -ExecutionPolicy Bypass -File dist\install-service.ps1
```

SQLite 를 계속 쓰려면 `-Sqlite`, 다른 SQL Server 를 쓰려면 `-Connection "<연결 문자열>"` 을 붙입니다.
다른 PC 의 SQL Server 에는 `TrustServerCertificate=True` 를 쓰지 말고 올바른 인증서를 설치하세요. 그 서버에서는 서비스가 이 PC 의 컴퓨터 계정으로 접속하므로 권한도 따로 주어야 합니다.

| 항목 | 위치 |
|---|---|
| 프로그램 | `C:\Program Files\MiniMES` |
| 설정 | 프로그램 폴더의 `Api`, `Web` 안 `appsettings.Production.json` (관리자와 서비스만 읽음) |
| 로그 | `C:\ProgramData\MiniMES\logs` (날짜별, 31개 보관) |
| 서비스 | `MiniMesApi`, `MiniMesWeb` (전용 계정, 자동 시작, 죽으면 다시 시작) |

- 설치한 뒤의 관리 명령은 관리자 PowerShell 에서 `C:\Program Files\MiniMES\Api\MiniMes.Api.exe` 로 실행합니다.
- 업데이트: 서비스를 멈추고 백업한 뒤 새 `dist` 의 같은 스크립트를 다시 실행합니다. 설정 파일은 그대로 둡니다. 웹 주소를 HTTPS 로 바꿨다면 `-WebUrl https://서버이름:포트` 를 붙입니다.
- 상태 확인: http://localhost:5080/health 가 정상이면 200 과 `ok`, DB 에 연결할 수 없으면 503 입니다.
- 일일 보고서를 날마다 엑셀로 저장하려면 `Api` 의 `appsettings.Production.json` 에 `"ReportFolder": "C:\\ProgramData\\MiniMES\\data\\reports"` 를 넣고 `MiniMesApi` 서비스를 다시 시작합니다. 관리자와 서비스만 읽을 수 있는 폴더입니다. 다른 폴더를 쓰려면 서비스 계정(`NT SERVICE\MiniMesApi`)에 쓰기 권한을 주세요.
- 제거: `dist\uninstall-service.ps1`. 데이터와 로그, 설정은 지우지 않습니다.
- PC 를 한 번 다시 켜서 자동으로 시작되는지 꼭 확인하세요.

### 쓰던 SQLite 데이터 옮기기

먼저 SQLite 로 쓰던 서버를 끄고 `backup` 명령으로 파일을 만듭니다. 새 DB 에 사용자를 만들기 **전에** 옮깁니다.

```powershell
Stop-Service MiniMesWeb, MiniMesApi
```

```powershell
& "$env:ProgramFiles\MiniMES\Api\MiniMes.Api.exe" import C:\backup\minimes.db
```

```powershell
Start-Service MiniMesApi, MiniMesWeb
```

전부 옮기거나, 실패하면 하나도 옮기지 않습니다. 원본 파일은 바뀌지 않으니 확인이 끝날 때까지 보관하세요.

## 5. 다른 PC 에서 접속하게 하기 (HTTPS 필수)

다른 PC 에서 HTTP 로 접속하면 서버가 거부합니다. 회사에서 발급한 인증서(`mes.pfx`)를 준비하고,
`dist\Web\appsettings.json` 에서 `Urls` 를 지우고 아래를 넣습니다. 서비스로 설치했다면 `appsettings.Production.json` 에 넣고,
서비스 계정(`NT SERVICE\MiniMesWeb`)이 `mes.pfx` 를 읽을 수 있게 합니다.

```json
"AllowedHosts": "mes.example.local",
"Kestrel": {
  "Endpoints": {
    "Https": {
      "Url": "https://*:5443",
      "Certificate": { "Path": "C:\\certs\\mes.pfx" }
    }
  }
}
```

인증서 비밀번호는 파일에 적지 말고 환경 변수로 넣습니다.

```
Kestrel__Endpoints__Https__Certificate__Password
```

- 웹 화면만 쓴다면 API 는 `localhost` 그대로 두세요. 다른 PC 에는 5443 만 엽니다.
- 다른 PC 에서 WPF 를 쓰려면 API 에도 같은 방법으로 HTTPS 를 설정하고,
  그 PC 의 환경 변수 `MINIMES_API` 에 `https://서버이름:포트` 를 넣습니다.
- 설비는 API 주소의 `/mqtt` 로 연결합니다. 다른 PC 의 설비를 연결하려면 API 에 HTTPS 를 설정하고 `wss://서버이름:포트/mqtt` 를 씁니다.
- 방화벽은 필요한 포트만, 회사 내부 네트워크에만 여세요. 인터넷에 직접 열지 마세요.

## 6. 백업

```bash
dist\Api\MiniMes.Api.exe backup D:\backup\minimes-20261130.db
```

DB 파일은 기본으로 서버를 실행한 사용자의 `%LocalAppData%\MiniMes\minimes.db` 에 있습니다.

SQL Server 는 `.bak` 파일로 백업하고, 다시 읽히는지까지 확인합니다. 파일은 SQL Server 가 만들므로 SQL Server 서비스 계정이 쓸 수 있는 폴더를 지정하세요.
작업 스케줄러에 등록해 매일 실행하고, 다른 PC 나 디스크에도 복사하고, 복원도 연습해 두세요.
