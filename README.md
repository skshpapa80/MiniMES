# Mini-MES (C# / .NET 10)

소규모 공장을 위한 학습용 MES(제조실행시스템)입니다. 품목·공정 루트, 작업지시, Lot 추적, POP, OEE 대시보드를
하나의 업무 규칙(Core) 위에 WPF 와 Blazor 두 가지 화면으로 구현했습니다.

> 학습용 프로젝트입니다. 실제 공장에 적용하려면 보안 점검, 장애 대응, 백업 복구 연습이 더 필요합니다.

## 주요 기능

- **기준정보** — 품목(원자재/반제품/완제품), 공정 루트와 표준 시간
- **작업지시** — 상태 전이(생성 → 확정 → 진행 → 완료 → 마감), 실적 등록, 동시 수정 감지
- **Lot 추적** — 규칙 기반 Lot 번호, 공정 투입(Track-in)·완료(Track-out), 이력
- **POP** — 바코드 스캔으로 투입·완료
- **대시보드** — 작업지시 현황과 OEE(가동률 × 성능 × 품질)
- **로그인과 권한** — 관리자/작업자, 5회 실패 시 5분 잠금, 계정 차단 즉시 반영
- **배포** — 다른 PC 에서는 HTTPS 만 허용, 배포 스크립트, 서버 실행 중 DB 백업

## 필요한 것

- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- Windows (WPF 화면). 서버와 웹 화면은 다른 OS 에서도 빌드할 수 있습니다.

## 구조

```
MiniMes.slnx
├─ src/
│  ├─ MiniMes.Core                 도메인 엔티티 · 비즈니스 규칙 · 리포지토리 인터페이스 (외부 의존성 없음)
│  ├─ MiniMes.Infrastructure       DbContext · 매핑 · 마이그레이션 · 시드 · 리포지토리 구현 (SQLite)
│  ├─ MiniMes.Contracts            서버와 화면이 주고받는 DTO, JSON 규칙
│  ├─ MiniMes.Api                  ASP.NET Core Web API 서버 + 관리 명령(사용자, 백업)
│  ├─ MiniMes.ApiClient            API 호출 코드 (WPF, Blazor 공용)
│  ├─ MiniMes.Web                  Blazor Server 웹 화면 (작업지시, Lot 관리, POP, 대시보드)
│  ├─ MiniMes.Wpf                  WPF 화면 (품목 관리, 공정 루트, 작업지시, Lot 관리, POP, 대시보드)
│  └─ Shared                       Api 와 Web 이 함께 쓰는 코드 (HTTPS 강제)
├─ tests/
│  ├─ MiniMes.Core.Tests           도메인·OEE 단위 테스트 15개
│  ├─ MiniMes.Infrastructure.Tests SQLite 메모리 DB 테스트 8개
│  ├─ MiniMes.Wpf.Tests            ViewModel 테스트 60개 (API 서버를 메모리에 띄워 HTTP 로 연결)
│  ├─ MiniMes.Api.Tests            API·권한 테스트 35개
│  └─ MiniMes.Web.Tests            Blazor 화면 테스트 22개 (bUnit)
└─ deploy/                         배포 스크립트와 안내
```

| Core 폴더 | 내용 | 테이블 |
|---|---|---|
| `Items/Item.cs` | 품목, 품목 유형(원자재/반제품/완제품) | TB_ITEM_MST |
| `Routes/RouteStep.cs` | 공정 루트, 다음 공정 찾기 `NextOf()` | TB_ROUTE_MST |
| `WorkOrders/WorkOrder.cs` | 작업지시, 상태 전이 | TB_WORK_ORDER |
| `Lots/Lot.cs` | Lot, Track-in/out, Lot 이력 | TB_LOT_HISTORY |
| `Lots/LotIdGenerator.cs` | 규칙 기반 Lot 번호 `L261128-A-0001` | |
| `Users/User.cs` | 사용자, 권한, 로그인 실패 잠금 | TB_USER |
| `Abstractions/Repositories.cs` | 리포지토리 · UnitOfWork 인터페이스 | |

## 빌드와 테스트

```bash
dotnet test
```

## 앱 실행 (개발용)

처음 한 번, 관리자 계정을 만듭니다. 기본 계정이나 기본 비밀번호는 없습니다. 비밀번호는 10자 이상이며 명령 실행 후 따로 입력합니다.

```bash
dotnet run --project src/MiniMes.Api -- user add admin 홍길동 Manager
```

터미널 여러 개에서 서버를 먼저, 그다음 쓸 화면을 실행합니다.

```bash
dotnet run --project src/MiniMes.Api
```

```bash
dotnet run --project src/MiniMes.Wpf
```

```bash
dotnet run --project src/MiniMes.Web
```

| 프로그램 | 주소 | 비고 |
|---|---|---|
| API 서버 | http://localhost:5080 | 앱이 접속할 주소는 환경 변수 `MINIMES_API` 로 변경 |
| 웹 화면 | http://localhost:5090 | |

HTTP 는 이 PC 에서만 접속할 수 있습니다. 다른 PC 에서 쓰려면 HTTPS 를 설정하세요 — [deploy/README.md](deploy/README.md).

DB 는 서버가 `%LocalAppData%\MiniMes\minimes.db` 에 자동으로 만듭니다. 환경 변수 `MINIMES_DB` 로 다른 파일을 지정할 수 있습니다.

## 관리 명령

```bash
dotnet run --project src/MiniMes.Api -- user add <아이디> <이름> <Manager|Operator>
dotnet run --project src/MiniMes.Api -- user password <아이디>
dotnet run --project src/MiniMes.Api -- user disable <아이디>
dotnet run --project src/MiniMes.Api -- backup <파일>
```

## 배포

```powershell
powershell -ExecutionPolicy Bypass -File deploy\publish.ps1
```

`dist/` 에 Api, Web, Wpf 와 실행 스크립트가 만들어집니다. 서버 PC 설치, HTTPS 인증서, 방화벽은 [deploy/README.md](deploy/README.md) 를 보세요.

## 개발용 DB 만들기 (마이그레이션 확인)

`src/MiniMes.Infrastructure/minimes.db` 가 만들어집니다. (`.gitignore` 로 제외됩니다)

```bash
dotnet tool restore
```

```bash
dotnet ef database update --project src/MiniMes.Infrastructure
```
