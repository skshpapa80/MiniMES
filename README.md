# Mini-MES (C# / .NET 10)

소규모 공장을 위한 학습용 MES(제조실행시스템)입니다. 품목·공정 루트, 작업지시, Lot 추적, POP, OEE 대시보드를
하나의 업무 규칙(Core) 위에 WPF 와 Blazor 두 가지 화면으로 구현했습니다.

> 학습용 프로젝트입니다. 실제 공장에 적용하려면 보안 점검, 장애 대응, 백업 복구 연습이 더 필요합니다.

## 강좌

설계부터 배포까지 만드는 과정을 영상 강좌와 블로그 글로 정리했습니다. 블로그 글에는 편마다 코드와 설명이 있습니다.
시즌 1(#1~#10)은 설계부터 배포까지, 시즌 2(#11~#18)는 현장에서 필요한 기능을 더합니다. 시즌 3(#19~)은 현장에서 써 보고 불편했던 점을 고칩니다. 편마다 git 태그(`v1.0` = 시즌 1 완성본, `ep11` …)로 그 편의 코드를 받을 수 있습니다.

- ▶ YouTube 채널: [@CodingPlusPlusTube](https://www.youtube.com/@CodingPlusPlusTube)
- 📝 블로그: [skshpapa80.github.io](https://skshpapa80.github.io/)

| 편 | 단계 | 주제 | 영상 | 블로그 |
|---|---|---|---|---|
| #1 | 설계 | MES 시스템 설계 문서 | [YouTube](https://youtu.be/T9oXbj8mNb0) | [글](https://skshpapa80.github.io/2026/12/02/csharp-mes-01/) |
| #2 | 1단계 WPF | 솔루션 구조와 도메인 모델 | [YouTube](https://youtu.be/wC668q32mog) | [글](https://skshpapa80.github.io/2026/12/02/csharp-mes-02/) |
| #3 | 1단계 WPF | EF Core + SQLite 데이터베이스 | [YouTube](https://youtu.be/GAmpxvAH3FI) | [글](https://skshpapa80.github.io/2026/12/04/csharp-mes-03/) |
| #4 | 1단계 WPF | WPF MVVM 기준정보 화면 | [YouTube](https://youtu.be/tc3Zqh4aeY4) | [글](https://skshpapa80.github.io/2026/12/04/csharp-mes-04/) |
| #5 | 1단계 WPF | 작업지시 관리 화면 | [YouTube](https://youtu.be/IYnCYMwmF_w) | [글](https://skshpapa80.github.io/2026/12/07/csharp-mes-05/) |
| #6 | 1단계 WPF | Lot Track-In / Track-Out | [YouTube](https://youtu.be/pVLpJkk-xso) | [글](https://skshpapa80.github.io/2026/12/07/csharp-mes-06/) |
| #7 | 1단계 WPF | OEE 대시보드 | [YouTube](https://youtu.be/Lul1D5-CRns) | [글](https://skshpapa80.github.io/2026/12/08/csharp-mes-07/) |
| #8 | 2단계 Web API | ASP.NET Core Web API로 3-Tier 전환 | [YouTube](https://youtu.be/7P3VbvdGnAo) | [글](https://skshpapa80.github.io/2026/12/08/csharp-mes-08/) |
| #9 | 3단계 Blazor | Blazor 웹 화면 | [YouTube](https://youtu.be/IdmFbs9ODeE) | [글](https://skshpapa80.github.io/2026/12/09/csharp-mes-09/) |
| #10 | 4단계 배포 | 로그인·권한·HTTPS·배포 (시즌 1 완결) | [YouTube](https://youtu.be/VU8ju7CpT8w) | [글](https://skshpapa80.github.io/2026/12/10/csharp-mes-10/) |
| #11 | 시즌 2 | 작업자 기록과 감사 로그 | [YouTube](https://youtu.be/0CvRbD__Up8) | [글](https://skshpapa80.github.io/2026/12/20/csharp-mes-11/) |
| #12 | 시즌 2 | BOM과 원자재 Lot 연결 | [YouTube](https://youtu.be/p2ozq6Tkiuc) | [글](https://skshpapa80.github.io/2026/12/21/csharp-mes-12/) |
| #13 | 시즌 2 | 품질 검사와 불량 코드 | [YouTube](https://youtu.be/31mYruR8mIA) | [글](https://skshpapa80.github.io/2026/12/23/csharp-mes-13/) |
| #14 | 시즌 2 | 근무 달력과 정확한 OEE | [YouTube](https://youtu.be/6tfrhmnwOCk) | [글](https://skshpapa80.github.io/2026/12/24/csharp-mes-14/) |
| #15 | 시즌 2 | SignalR 실시간 현황판 | [YouTube](https://youtu.be/wLyhasZXUBg) | [글](https://skshpapa80.github.io/2026/12/25/csharp-mes-15/) |
| #16 | 시즌 2 | MQTT 설비 연결 | [YouTube](https://youtu.be/kzNm5YsPRp4) | [글](https://skshpapa80.github.io/2026/12/26/csharp-mes-16/) |
| #17 | 시즌 2 | SQL Server와 서비스 운영 | [YouTube](https://youtu.be/rAJ0Iw4NVQE) | [글](https://skshpapa80.github.io/2026/12/27/csharp-mes-17/) |
| #18 | 시즌 2 | 일일 생산 보고서와 엑셀 출력 (시즌 2 완결) | [YouTube](https://youtu.be/_ATNIgY_6ow) | [글](https://skshpapa80.github.io/2026/12/29/csharp-mes-18/) |
| #19 | 시즌 3 | BOM 관리와 예상 수량 | [YouTube](https://youtu.be/uSjvwejacuo) | [글](https://skshpapa80.github.io/2027/01/01/csharp-mes-19/) |
| #20 | 시즌 3 | 원자재 입고일자와 QR 라벨 발행 | [YouTube](https://youtu.be/kQ1XvZnv6jI) | [글](https://skshpapa80.github.io/2027/01/02/csharp-mes-20/) |
| #21 | 시즌 3 | 휴대폰 카메라로 스캔하기 | [YouTube](https://youtu.be/M3P001P1DrI) | [글](https://skshpapa80.github.io/2027/01/02/csharp-mes-21/) |

## 주요 기능

- **기준정보** — 품목(원자재/반제품/완제품), 공정 루트와 표준 시간
- **작업지시** — 상태 전이(생성 → 확정 → 진행 → 완료 → 마감), 실적 등록, 동시 수정 감지
- **Lot 추적** — 규칙 기반 Lot 번호, 공정 투입(Track-in)·완료(Track-out), 이력
- **POP** — 바코드 스캔으로 투입·완료. 웹 POP 에서는 스캐너 대신 휴대폰 카메라로 QR 라벨을 읽을 수 있고, 제품 Lot 과 원자재 Lot 을 번호로 구분해 알맞은 칸에 넣음 (HTTPS 나 localhost 필요)
- **대시보드** — 작업지시 현황과 OEE(가동률 × 성능 × 품질)
- **실시간 현황판** — 저장되는 순간 SignalR 로 알려 현장 TV 화면(`/board`), 웹·WPF 대시보드가 스스로 갱신. 끊어지면 표시하고 자동 재연결
- **라인과 설비 관리** — 라인 아래에 설비를 등록·이동·사용 중지(웹, WPF). 투입·공정 루트·계획 정지에서는 등록한 설비만 고를 수 있고, 현황판과 OEE 를 라인별로 보여 줌. 설비를 옮겨도 지난 실적은 옛 라인에 남음
- **설비 연결** — 설비가 MQTT(웹과 같은 포트의 `/mqtt`)로 투입·완료·고장을 직접 전송. 설비별 키, 저장 후 수신 확인, 중복 제거, 거절 기록, 연결 상태 (OPC UA 는 구현하지 않음)
- **근무 달력** — 요일별 근무 시간, 휴식, 휴일·특근, 설비별 계획 정지. OEE 는 이 계획 시간 안에서만 계산 (자정을 넘기는 근무조는 지원하지 않음)
- **로그인과 권한** — 관리자/작업자, 5회 실패 시 5분 잠금, 계정 차단 즉시 반영
- **작업자 기록 · 감사 로그** — Lot 이력에 투입자·완료자, 등록·상태 변경·로그인·계정 관리 기록 (관리자 전용 변경 기록 화면)
- **BOM 관리 · 예상 수량** — BOM 추가·수정·삭제(웹, WPF), Lot 을 만들 때 원자재별 필요·사용 가능·부족 수량 표시. 먼저 만든 Lot 이 쓸 수량은 빼고 계산하며, 부족해도 막지 않고 알려 줌
- **원자재 Lot 추적** — 원자재 입고(입고일은 지난 날짜도 가능, 등록 시각은 따로 기록)와 잔량, 투입 시 원자재 Lot 스캔, 제품 ↔ 원자재 양방향 추적
- **QR 라벨** — 제품 Lot 과 원자재 Lot 라벨(80×50mm)을 웹과 WPF 에서 인쇄. QR 에는 Lot 번호만 넣음. 발행 기록을 남기고, 재발행은 사유를 적어야 하며 라벨에 "재발행" 표시
- **품질 검사 · 불량 코드** — 공정 완료 때 불량을 코드별로 입력, 불량 코드 관리(사용 중지), 기간별 파레토와 공정별 불량률
- **일일 생산 보고서** — 완성·불량·OEE·작업지시·설비 고장·원자재를 하루 단위로 정리, A4 인쇄, 엑셀 파일, 날마다 폴더에 자동 저장
- **SQLite / SQL Server** — 설정으로 선택, 두 DB 에서 같은 결과, SQLite 데이터를 SQL Server 로 옮기는 명령
- **Windows 서비스** — 전용 계정, 부팅 후 자동 시작, 죽으면 다시 시작, 날짜별 로그 파일, 상태 확인 주소(`/health`)
- **배포** — 다른 PC 에서는 HTTPS 만 허용, 배포 스크립트, 서버 실행 중 DB 백업

## 필요한 것

- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- Windows (WPF 화면). 서버와 웹 화면은 다른 OS 에서도 빌드할 수 있습니다.

## 구조

```
MiniMes.slnx
├─ src/
│  ├─ MiniMes.Core                 도메인 엔티티 · 비즈니스 규칙 · 리포지토리 인터페이스 (외부 의존성 없음)
│  ├─ MiniMes.Infrastructure       DbContext · 매핑 · 마이그레이션 · 시드 · 리포지토리 구현 (SQLite, SQL Server)
│  ├─ MiniMes.Contracts            서버와 화면이 주고받는 DTO, JSON 규칙
│  ├─ MiniMes.Api                  ASP.NET Core Web API 서버 + MQTT 수신 + 엑셀 보고서 + 관리 명령(사용자, 설비, DB 이전, 백업)
│  ├─ MiniMes.ApiClient            API 호출 코드와 QR 그리기 (WPF, Blazor 공용)
│  ├─ MiniMes.Web                  Blazor Server 웹 화면 (작업지시, Lot 관리, POP, 품목, BOM 관리, 원자재, 라벨, 품질 분석, 대시보드, 현황판, 일일 보고서, 라인·설비, 근무 달력, 변경 기록)
│  ├─ MiniMes.Wpf                  WPF 화면 (품목 관리, 라인·설비, 공정 루트, BOM 관리, 원자재, 작업지시, Lot 관리, POP, 대시보드)
│  ├─ MiniMes.Simulator            설비 시뮬레이터 (MQTT 로 신호를 보내는 콘솔 프로그램)
│  └─ Shared                       Api 와 Web 이 함께 쓰는 코드 (HTTPS 강제, Windows 서비스와 로그)
├─ tests/
│  ├─ MiniMes.Core.Tests           도메인·OEE·근무 달력·원자재·불량·설비 상태·고장 시간·상태 규칙·Lot 번호 구분 단위 테스트 78개
│  ├─ MiniMes.Infrastructure.Tests SQLite 와 SQL Server(LocalDB) 테스트 20개
│  ├─ MiniMes.Wpf.Tests            ViewModel·라벨 테스트 93개 (API 서버를 메모리에 띄워 HTTP 로 연결)
│  ├─ MiniMes.Api.Tests            API·권한·감사 로그·원자재·라벨·품질·근무 달력·실시간 알림·라인과 설비·설비 연결·DB 준비·백업·보고서 테스트 102개
│  └─ MiniMes.Web.Tests            Blazor 화면 테스트 61개 (bUnit)
└─ deploy/                         배포 스크립트와 안내
```

| Core 폴더 | 내용 | 테이블 |
|---|---|---|
| `Items/Item.cs` | 품목, 품목 유형(원자재/반제품/완제품) | TB_ITEM_MST |
| `Routes/RouteStep.cs` | 공정 루트, 다음 공정 찾기 `NextOf()` | TB_ROUTE_MST |
| `WorkOrders/WorkOrder.cs` | 작업지시, 상태 전이 | TB_WORK_ORDER |
| `Lots/Lot.cs` | Lot, Track-in/out, Lot 이력 | TB_LOT_HISTORY |
| `Lots/LotIdGenerator.cs` | 규칙 기반 Lot 번호 `L261128-A-0001` | |
| `Lots/LotCode.cs` | 스캔한 번호가 제품 Lot 인지 원자재 Lot 인지 구분 | |
| `Users/User.cs` | 사용자, 권한, 로그인 실패 잠금 | TB_USER |
| `Audit/AuditLog.cs`, `AuditTrail.cs` | 감사 로그, 변경과 함께 기록하기 | TB_AUDIT_LOG |
| `Materials/Material.cs` | BOM, 원자재 Lot과 잔량, 투입 원자재, 필요량 나누기 `MaterialAllocator` | TB_BOM, TB_MATERIAL_LOT, TB_LOT_MATERIAL |
| `Materials/MaterialPlanner.cs` | 원자재 예상 수량, 먼저 만든 Lot 이 쓸 수량 | |
| `Labels/Label.cs` | 라벨에 적을 내용, 라벨 발행 기록 | TB_LABEL_ISSUE |
| `Quality/Defect.cs` | 불량 코드, Lot 불량 기록, 불량 합계 규칙 `DefectRules` | TB_DEFECT_CODE, TB_LOT_DEFECT |
| `Calendar/WorkCalendar.cs` | 근무 시간·휴식·휴일·계획 정지, 계획 구간 만들기 | TB_WORK_PATTERN, TB_WORK_BREAK, TB_SPECIAL_DAY, TB_PLANNED_STOP |
| `Equipments/Line.cs` | 라인(설비의 상위), 쓸 수 있는 설비 찾기 | TB_LINE |
| `Equipments/Equipment.cs` | 설비와 키, 설비가 보내는 메시지, 받은 신호 | TB_EQUIPMENT, TB_EQUIPMENT_EVENT |
| `Abstractions/Repositories.cs` | 리포지토리 · UnitOfWork 인터페이스 | |

## 빌드와 테스트

```bash
dotnet test
```

SQL Server 테스트는 [LocalDB](https://learn.microsoft.com/sql/database-engine/configure-windows/sql-server-express-localdb) 가 있을 때만 실행됩니다. (없으면 건너뜀)
API 테스트 전체를 SQL Server 에서도 실행하려면 환경 변수를 지정합니다.

```powershell
$env:MINIMES_TEST_DB = 'SqlServer'; dotnet test tests/MiniMes.Api.Tests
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
휴대폰 카메라로 시험하는 방법도 같은 문서의 [6. 휴대폰 카메라로 스캔하기](deploy/README.md#6-휴대폰-카메라로-스캔하기) 에 있습니다.

DB 는 서버가 `%LocalAppData%\MiniMes\minimes.db` 에 자동으로 만듭니다. 환경 변수 `MINIMES_DB` 로 다른 파일을 지정할 수 있습니다.

SQL Server 를 쓰려면 `appsettings.json` 이나 환경 변수에 아래 값을 넣습니다. 예시는 개발용 LocalDB 입니다.

```json
"Database": "SqlServer",
"ConnectionStrings": { "Mes": "Server=(localdb)\\MSSQLLocalDB;Database=MiniMES;Integrated Security=True" }
```

## 일일 생산 보고서

웹의 "일일 보고서" 화면에서 날짜를 골라 보고, 인쇄하거나 엑셀로 받습니다. (WPF 에는 이 화면이 없습니다)
날마다 엑셀 파일로 저장하려면 API 서버의 설정에 폴더를 넣습니다. 비워 두면 저장하지 않습니다.

```json
"ReportFolder": "C:\\MiniMES\\reports",
"ReportTime": "06:00"
```

- 전날 보고서를 `ReportTime` 이후에 만듭니다. 최근 7일 가운데 없는 파일을 만들기 때문에 서버가 꺼져 있던 날도 채워집니다.
- 있는 파일은 덮어쓰지 않습니다. 다시 만들려면 그 파일을 지우세요.
- Lot 없이 직접 등록한 실적은 합계에 넣지 않고 따로 표시합니다. 설비 고장 시간은 보여 주기만 하고 OEE 에서 따로 나누지 않습니다.

## 관리 명령

```bash
dotnet run --project src/MiniMes.Api -- user add <아이디> <이름> <Manager|Operator>
dotnet run --project src/MiniMes.Api -- user password <아이디>
dotnet run --project src/MiniMes.Api -- user disable <아이디>
dotnet run --project src/MiniMes.Api -- equipment add <설비 코드> <이름> <라인>
dotnet run --project src/MiniMes.Api -- equipment key <설비 코드>
dotnet run --project src/MiniMes.Api -- equipment disable <설비 코드>
dotnet run --project src/MiniMes.Api -- migrate
dotnet run --project src/MiniMes.Api -- grant <Windows 계정>
dotnet run --project src/MiniMes.Api -- import <SQLite 파일>
dotnet run --project src/MiniMes.Api -- backup <파일>
```

설비는 화면에서 등록할 수 있습니다. `equipment add` 와 `equipment key` 는 MES 에 직접 신호를 보내는 설비의 키를 정할 때만 씁니다.

## 설비 시뮬레이터

진짜 설비가 없어도 설비 연결을 시험할 수 있습니다. 먼저 관리 명령으로 `SMT-01`, `ASSY-01`, `INSP-01` 을 라인 `A` 에 등록합니다. (키는 16자 이상, 따로 입력)
서버를 켠 뒤 시뮬레이터를 실행하고 등록한 키를 입력합니다.

```bash
dotnet run --project src/MiniMes.Simulator
```

`<Lot 번호> <수량>` 을 입력하면 Lot 이 세 공정을 지나갑니다. `fault <설비> <내용>` 은 고장, `clear <설비>` 는 고장 해제입니다.
BOM 에 원자재가 등록된 공정은 원자재 Lot 이 필요하므로 시뮬레이터의 투입이 거절됩니다.

## 함께 들어 있는 외부 코드

- [jsQR](https://github.com/cozmo/jsQR) 1.4.0 (Apache-2.0) — 카메라 영상에서 QR 을 읽습니다. `src/MiniMes.Web/wwwroot/lib/jsqr` 에 라이선스와 함께 있습니다.

## 배포

```powershell
powershell -ExecutionPolicy Bypass -File deploy\publish.ps1
```

`dist/` 에 Api, Web, Wpf 와 실행 스크립트가 만들어집니다. 서버 PC 설치, Windows 서비스, HTTPS 인증서, 방화벽은 [deploy/README.md](deploy/README.md) 를 보세요.

## 개발용 DB 만들기 (마이그레이션 확인)

`src/MiniMes.Infrastructure/minimes.db` 가 만들어집니다. (`.gitignore` 로 제외됩니다)

```bash
dotnet tool restore
```

```bash
dotnet ef database update --project src/MiniMes.Infrastructure --context MesDbContext
```

엔티티를 바꾸면 마이그레이션을 DB 마다 하나씩, 두 번 만듭니다.

```bash
dotnet ef migrations add <이름> --project src/MiniMes.Infrastructure --context MesDbContext -o Persistence/Migrations
```

```bash
dotnet ef migrations add <이름> --project src/MiniMes.Infrastructure --context SqlServerMesDbContext -o Persistence/SqlServer/Migrations
```

## 라이선스

[MIT License](LICENSE) — 자유롭게 사용 · 수정 · 배포할 수 있으며, 저작권 표시와 라이선스 문구를 함께 남겨 주세요.
