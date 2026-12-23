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
| `backup <파일>` | DB 백업 (서버가 켜져 있어도 가능) |

## 3. 실행

```bash
powershell -ExecutionPolicy Bypass -File dist\start.ps1
```

이 PC 에서 http://localhost:5090 을 엽니다.

## 4. 다른 PC 에서 접속하게 하기 (HTTPS 필수)

다른 PC 에서 HTTP 로 접속하면 서버가 거부합니다. 회사에서 발급한 인증서(`mes.pfx`)를 준비하고,
`dist\Web\appsettings.json` 에서 `Urls` 를 지우고 아래를 넣습니다.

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

## 5. 백업

```bash
dist\Api\MiniMes.Api.exe backup D:\backup\minimes-20261130.db
```

DB 파일은 기본으로 서버를 실행한 사용자의 `%LocalAppData%\MiniMes\minimes.db` 에 있습니다.
