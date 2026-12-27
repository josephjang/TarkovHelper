# TarkovHelper Database Update Mechanism

TarkovHelper의 데이터베이스 업데이트 메커니즘에 대한 상세 문서입니다.

---

## 개요

TarkovHelper는 두 가지 자동 업데이트 채널을 가집니다:

1. **앱 업데이트**: AutoUpdater.NET이 GitHub Release의 `TarkovHelper.zip`으로 앱 전체를 교체
   (`Services/UpdateService.cs`, 시작 시 1회 + 1시간 주기 체크)
2. **DB 업데이트**: `Services/DatabaseUpdateService.cs`가 시작 시 1회 + 이후 1시간 주기로
   GitHub raw의 매니페스트를 확인하고, 버전이 다르면 `tarkov_data.db`만 다운로드해 교체
   (앱 업데이트 없이 DB만 갱신됨). 폴링 대상은 그 빌드의 **데이터 채널**
   (`data/v<N>/`)이며, 자세한 내용은 아래 "데이터 채널" 절 참고

초기 배포 구조는 다음과 같습니다:

```
┌─────────────────────────────────────────────────────────────────────────┐
│                    tools/DataRefresh (별도 콘솔 도구)                    │
│  ┌─────────────┐   ┌──────────────┐   ┌─────────────────────────────┐  │
│  │ tarkov.dev  │ → │  Wiki 캐시   │ → │  tarkov_data.db 생성/갱신   │  │
│  │    API      │   │   저장       │   │                             │  │
│  └─────────────┘   └──────────────┘   └─────────────────────────────┘  │
└────────────────────────────────────────────────────────┬────────────────┘
                                                         │
                                                         ▼
┌─────────────────────────────────────────────────────────────────────────┐
│                           Release Package                                │
│  ┌─────────────────────────────────────────────────────────────────┐   │
│  │  TarkovHelper.zip                                                │   │
│  │  ├── TarkovHelper.exe                                           │   │
│  │  ├── Assets/                                                     │   │
│  │  │   ├── tarkov_data.db  ← 번들된 마스터 데이터                  │   │
│  │  │   └── db_version.txt                                          │   │
│  │  └── ...                                                         │   │
│  └─────────────────────────────────────────────────────────────────┘   │
└────────────────────────────────────────────────────────┬────────────────┘
                                                         │
                                              AutoUpdater.NET
                                                         │
                                                         ▼
┌─────────────────────────────────────────────────────────────────────────┐
│                           TarkovHelper (사용자 PC)                       │
│  ┌─────────────────────┐     ┌─────────────────────────────────────┐   │
│  │   tarkov_data.db    │     │        user_data.db                  │   │
│  │   (읽기 전용)        │     │        (사용자 진행상황)             │   │
│  │   - Items           │     │        - QuestProgress               │   │
│  │   - Quests          │     │        - HideoutProgress             │   │
│  │   - MapMarkers      │     │        - ItemInventory               │   │
│  │   - Hideout         │     │        - UserSettings                │   │
│  └─────────────────────┘     └─────────────────────────────────────┘   │
└─────────────────────────────────────────────────────────────────────────┘
```

---

## 데이터 흐름

### 1. TarkovDataPipeline에서 데이터 수집

`TarkovDataPipeline`은 데이터를 수집하고 DB를 만들고 발행하는 라이브러리입니다. 콘솔 프로그램
`tools/DataRefresh`가 이 라이브러리를 실행합니다. 편집기(`TarkovDBEditor`)는 만들어진 DB를 사람이
확인하고 고칠 때 사용합니다. 라이브러리는 다음 소스에서 데이터를 수집합니다:

#### tarkov.dev JSON API (json.tarkov.dev)

`TarkovDataPipeline/Services/TarkovDevJsonClient.cs`가 읽습니다. GraphQL 엔드포인트는
2026-07-22경부터 "GraphQL server unavailable"만 돌려주며, 관리자들이 가리키는 대체
경로가 이 JSON API입니다(tarkov.dev 프론트엔드도 같은 것을 씁니다).

```text
GET https://json.tarkov.dev/regular/tasks      # 게임 규칙 (레벨, 카파, 진영, 선행, 충성도)
GET https://json.tarkov.dev/regular/tasks_en   # 번역 파일 (tasks_ko, tasks_ja도 동일)
GET https://json.tarkov.dev/regular/items      # 아이템 카탈로그
GET https://json.tarkov.dev/regular/traders    # 트레이더 목록
GET https://json.tarkov.dev/regular/hideout    # 하이드아웃 스테이션
```

두 가지가 GraphQL과 다릅니다. 컬렉션이 배열이 아니라 **id를 키로 하는 객체**로 오고,
번역 대상 문자열은 데이터 파일에 `"<taskId> name"` 같은 **키**로만 들어 있어 옆의
로케일 파일에서 찾아야 합니다.

캐시 파일은 작업 디렉터리의 `wiki_data/cache/tarkov_dev_*.json`이며, 파일마다 모양 번호(`shape`)가 있습니다.
지금 파이프라인이 읽는 모양의 온전한 캐시 파일이 있을 때만
`wiki_data/cache/tarkov_dev_etags.json`에 저장된 ETag로 조건부 요청을 보냅니다. 데이터 파일과
로케일 파일이 모두 304면 기존 캐시를 그대로 두고, 하나라도 바뀌면 그룹 전체를 다시
읽습니다(304에는 본문이 없으므로). 캐시 파일이 없거나 손상되었거나 모양이 다르면 조건 없이
전체를 다시 받습니다. 새로고침은 손상된 파일과 모양이 다른 파일을 읽지 않고 멈추며,
`fetch` 단계를 실행하라고 알려 줍니다.

빈 응답은 성공이 아니라 **실패**입니다. 200에 오류 본문이 실려 와 빈 집합으로 파싱되고
그것이 캐시를 `{}`로 덮어쓴 것이 2026년 1월 재생성의 원인이었고, 그 뒤 7개월 동안
퍼블리시된 모든 퀘스트와 아이템의 `BsgId`가 NULL이었습니다.

#### Wiki 데이터 캐싱
- `TarkovDataPipeline/Services/WikiCacheService.cs`: Wiki 페이지 캐싱
- `TarkovDataPipeline/Services/WikiQuestService.cs`: Wiki 퀘스트 파싱
- `TarkovDataPipeline/Services/MediaWikiExportClient.cs`: 페이지 본문을 가져오는 요청
- 캐시 위치: 작업 디렉터리의 `wiki_data/`

페이지 본문은 `api.php`의 export
(`action=query&export=1&exportnowrap=1&titles=...`)로 받아옵니다.
`/wiki/Special:Export`는 2026-08-23부터 Cloudflare 챌린지 뒤에 있어
User-Agent를 무엇으로 바꾸든 403(`cf-mitigated: challenge`)만 돌아옵니다.
`api.php`는 챌린지 대상이 아니고 같은 `export-0.11` 문서를 돌려주지만,
요청 하나에 제목을 50개까지만 받고 그보다 긴 목록에는 앞부분만 답합니다.
없는 페이지는 오류가 아니라 "삭제된 퀘스트"로 읽히므로,
`MediaWikiExportClient`는 50개를 넘는 배치를 조용히 자르지 않고 거부합니다.

Wiki는 페이지 정체성, 목표 텍스트, 필요 아이템, 위치, 에디션, 섹션을 담당하고,
게임 규칙(레벨, 카파, 진영, 프레스티지 레벨, 선행 퀘스트, 트레이더 충성도)과 외부 ID는
JSON API가 담당합니다. 어느 쪽이 이기는지는
`docs/decisions/feature-quest-data-1-1-refresh.spec.md`의 필드별 우선순위 표에 있습니다.
다만 그 표는 프레스티지의 출처를 아직 Wiki로 적고 있습니다. 프레스티지 레벨은 그 표가 아니라
`docs/decisions/2026-12-26-quest-data-refresh-1-3.md`의 D6을 따릅니다.

섹션(`Quests.LoyaltySection`)은 게임의 임무 화면에서 퀘스트가 놓이는 자리이며, 위키 페이지의
`LL requirement` 필드에서 읽습니다. 사람이 손으로 채우는 필드이므로 새로고침이 JSON API로
확인합니다. 같은 섹션의 퀘스트를 몇 개 완료해야 열리는 퀘스트가 있고, JSON API는 그 조건을
`otherRequirements`의 `globalVariable`로 알려 줍니다. 같은 변수를 기다리는 퀘스트는 트레이더와
섹션이 같아야 합니다. 새로고침은 그렇지 않은 퀘스트를 실행 로그의 `[SECTION DISAGREES]` 줄에
적고, 발행되는 값은 바꾸지 않습니다. 비교할 수 있는 퀘스트가 하나도 없으면 새로고침이 실패합니다.

### 2. DB 파일 생성/업데이트

**핵심 서비스**: `TarkovDataPipeline/Services/RefreshDataService.cs`

```csharp
public async Task<RefreshResult> RefreshDataAsync(
    string databasePath,
    Action<string>? progress = null,
    CancellationToken cancellationToken = default)
{
    // 1. 기존 Quests, Items 행 로드 (정체성 승계의 근거)
    // 2. 기존 DB의 외부 ID와 tarkov.dev 캐시 확인 (문제가 있으면 여기서 중단)
    // 3. Wiki에서 아이템 목록 수집, 없는 아이콘 다운로드
    // 4. Wiki에서 퀘스트 목록을 다시 읽고, 바뀐 페이지만 받아 캐시를 갱신한 뒤
    //    QuestIdentityResolver로 정체성 결정
    // 5. DB 업데이트 (Items, Quests, Requirements, TraderRequirements, Objectives 등)
    // 6. Traders 업데이트
}
```

#### 재생성 절차 (운영자 런북)

이 절은 재생성 절차 전체를 설명합니다. 모든 명령은 저장소 루트에서 실행합니다. 데이터를 만들고
발행하는 단계는 `tools/DataRefresh`가 실행합니다.

```powershell
dotnet run --project tools/DataRefresh -- <work-dir> <step> [<step> ...] [--version <token>] [--repo <path>]
```

`<work-dir>`는 작업 디렉터리입니다. 후보 DB, 캐시, 아이콘, 로그가 모두 이 디렉터리에 생깁니다.
Git이 작업 파일을 새 파일로 표시하지 않도록 저장소 밖의 새 디렉터리를 사용하는 것이 좋습니다.
작업 디렉터리와 저장소의 경로에는 세미콜론(`;`)을 쓸 수 없습니다.
아래 예시는 `D:\tarkov-refresh`를 사용합니다. 한 명령에 단계를 여러 개 적으면 적은 순서대로
실행하고, 실패한 단계에서 멈춥니다. `--repo`는 저장소 밖에서 실행할 때 저장소 루트를 지정합니다.

| 단계 | 하는 일 | 이 단계가 대신하는 이전 편집기 메뉴 |
|---|---|---|
| `prepare` | 발행된 DB와 아이콘을 작업 디렉터리로 복사합니다. | 없음 (손으로 하던 복사) |
| `fetch` | 게임 데이터와 위키 퀘스트 페이지를 캐시에 받습니다. | `Debug > Cache Tarkov Dev Data`, `Debug > Export Wiki Quests` |
| `refresh` | 위키에서 아이템을 수집하고, 퀘스트 목록을 다시 확인해 `fetch` 이후 바뀐 퀘스트 페이지를 받습니다. 아이템, 퀘스트, 트레이더를 DB에 쓰고 없는 아이콘을 받습니다. | `Debug > Fetch Wiki Data` |
| `hideout` | 하이드아웃 데이터를 DB에 쓰고 없는 아이콘을 받습니다. | `Debug > Refresh Hideout Data` |
| `compare` | 발행하면 쓸 파일을 출력합니다. 내용이 같아도 다시 쓰는 채널 파일을 포함합니다. 아무것도 쓰지 않습니다. | `Tools > Publish DB Update` 창의 비교 |
| `publish` | 다시 비교한 뒤 바뀐 파일을 저장소에 씁니다. | `Tools > Publish DB Update` 창의 Publish 버튼 |

이전 메뉴 `Debug > Export Wiki Item Categories`, `Debug > Refresh Data (from Cache)`,
`Debug > Backfill external IDs from snapshot`은 대신하는 단계 없이 없어졌습니다.

프로그램은 모든 단계가 끝나면 코드 0으로, 단계가 실패하면 코드 1로 끝납니다. 명령줄이 잘못되었으면
아무 단계도 실행하지 않고 코드 2로 끝납니다.

1. **후보 DB를 만듭니다.**

   ```powershell
   dotnet run --project tools/DataRefresh -- D:\tarkov-refresh prepare fetch refresh hideout compare
   ```

   - `prepare`는 `data/v<N>/tarkov_data.db`를 복사합니다. 퀘스트의 키와 사람이 승인한 상태를
     현재 배포본에서 이어받아야 하기 때문입니다. 작업 디렉터리에 DB가 이미 있으면 `prepare`가
     실패합니다. 사람이 고친 후보 DB를 덮어쓰지 않기 위한 동작입니다.
   - `fetch`는 게임 데이터의 일부라도 받지 못하거나 위키의 퀘스트 목록이 비어 있으면 실패합니다.
     이때 이전 캐시 파일은 그대로 남습니다. 원인을 해결한 뒤 `fetch`부터 다시 실행합니다.
   - `refresh`는 퀘스트가 없는 DB와 외부 ID(`BsgId`)가 없는 DB를 거부합니다. 이런 DB에서 시작하면
     이름이 바뀐 퀘스트가 새 키를 받고, 설치된 모든 빌드에서 그 퀘스트의 진행 상황이 떨어져 나가기
     때문입니다. 이 오류가 나면 새 작업 디렉터리에서 `prepare`부터 시작합니다.
   - 이미 있는 아이콘은 다시 받지 않습니다. 게임 기록이 있는 아이템의 그림 링크가 끊어져 있거나
     받은 내용이 그림이 아니면 `refresh`가 DB를 쓰기 전에 멈추고, 작업 디렉터리의
     `wiki_data/icons`에 직접 넣을 파일의 이름을 알려 줍니다. 그림이 없는 아이템이 10개를 넘으면
     오류 메시지에는 10개만 나오고, 전체 목록과 링크는 실행 로그에 있습니다.
   - `hideout`은 스테이션 아이콘을 받지 못해도 멈추지 않습니다. 받지 못한 스테이션의 이름과 이유를
     콘솔과 실행 로그에 남깁니다.

   단계가 실패하면 원인을 해결하고 그 단계부터 다시 실행합니다. 예를 들어 `refresh`가 실패했으면
   `refresh hideout compare`를 실행합니다.

2. **비교 리포트를 만들고 검토합니다.**

   ```powershell
   dotnet run --project tools/DataDiff -- data/v1/tarkov_data.db D:\tarkov-refresh\tarkov_data.db `
       --icons D:\tarkov-refresh\wiki_data\icons `
       --log D:\tarkov-refresh\wiki_data\logs\refresh_<ts>.json `
       --out D:\tarkov-refresh\report.md
   ```

   Windows PowerShell 5.1에서 `>`로 저장하면 한국어와 일본어 이름이 깨질 수 있으므로 `--out`을
   사용합니다. 이 리포트가 퍼블리시 전에 읽는 산출물이며, 퍼블리시 PR에 첨부합니다.

   - `Map positions` 절에서는 옮겨지거나 문구가 바뀌거나 지도가 바뀌거나 없어진 위치를 하나씩
     확인합니다. 없어진 위치의 좌표는 실행 로그의 `[POSITION Dropped]` 줄에 남아 있습니다.
   - `Loyalty sections` 절에서는 섹션별 개수와 퀘스트마다의 섹션을 확인합니다.
     `Loyalty sections against the JSON API` 절에 나온 퀘스트는 위키 페이지를 고쳐야 바로잡힙니다.

3. **잘못된 값을 편집기에서 고칩니다.** 고칠 값이 없으면 이 단계를 건너뜁니다.

   ```powershell
   dotnet run --project TarkovDBEditor -- D:\tarkov-refresh\tarkov_data.db
   ```

   편집기는 첫 번째 인자로 받은 DB를 열고, 창 제목에 그 경로를 표시합니다. 인자가 없으면 편집기의
   빌드 출력에 있는 DB를 엽니다. 고친 뒤에는 편집기를 닫고, 비교 리포트를 다시 만들어 확인합니다.

4. **배포된 빌드가 후보 DB를 읽는지 확인합니다.** 레거시 스모크(`LegacySmokeE2ETests`)를
   `data/v1`을 읽는 배포 빌드(v2026.8.0 이후)마다 한 번씩 실행합니다. 빌드 폴더는
   `TARKOVHELPER_LEGACY_APP_DIR`로, 후보 DB는 `TARKOVHELPER_CANDIDATE_DB`로 지정합니다.

   ```powershell
   $env:TARKOVHELPER_LEGACY_APP_DIR = '<압축을 푼 릴리즈 폴더>'
   $env:TARKOVHELPER_CANDIDATE_DB = 'D:\tarkov-refresh\tarkov_data.db'
   dotnet test TarkovHelper.Tests -c Release --filter "FullyQualifiedName~LegacySmokeE2ETests"
   ```

5. **저장소에 발행합니다.**

   ```powershell
   dotnet run --project tools/DataRefresh -- D:\tarkov-refresh compare
   dotnet run --project tools/DataRefresh -- D:\tarkov-refresh publish --version <token>
   ```

   DB가 바뀌었으면 `--version`이 필요합니다. 같은 토큰을 유지하려면 `compare`가 출력하는 발행된
   토큰을 그대로 지정합니다. 이때 `publish`는 파일을 쓰기 전에 버전이 그대로라는 것을 알리고, 이 버전을
   가진 설치본은 새 DB를 내려받지 않는다고 출력합니다. DB가 바뀌지 않았으면 토큰도 바뀌지 않으므로
   `--version`을 생략합니다.
   후보 DB의 `Items`에 없는 아이템의 아이콘은 새로 발행하지 않으며, 그 이름을 `left out` 줄에
   출력합니다.

   `publish`가 중간에 멈추면 새 DB는 `data/v<N>/`에 있는데 매니페스트는 이전 DB를 설명하는 상태가
   될 수 있습니다. 이 상태에서 다시 실행하면 `publish`는 새 DB를 이전 토큰으로 발행하지 않고
   실패합니다. Git으로 `data/`와 `TarkovHelper/Assets`를 되돌린 다음 같은 명령을 다시 실행합니다.

   `prepare`는 복사한 발행 DB의 해시를 작업 디렉터리의 `start_database.sha256`에 적습니다. 그 뒤에 다른
   작업 디렉터리나 병합된 PR이 발행 DB를 바꾸었으면 `publish`는 아무것도 쓰지 않고 실패합니다. 그대로
   발행하면 그 변경이 사라지기 때문입니다. 이 파일이 없는 작업 디렉터리도 거부합니다. 두 경우 모두 새 작업
   디렉터리에서 `prepare`부터 시작합니다. 발행에 성공하면 `publish`가 이 파일에 새 발행 DB의 해시를
   추가하므로, 같은 작업 디렉터리에서 DB를 고쳐 다시 발행할 수 있습니다. 발행한 파일을 Git으로 되돌린
   뒤에도 다시 발행할 수 있습니다.

   다른 SQLite 도구가 후보 DB를 WAL 모드로 바꾸었으면 `compare`와 `publish`가 실패합니다. 최근에 고친
   행이 `tarkov_data.db-wal` 파일에만 있으면 발행한 DB에서 빠지기 때문입니다. 이때는 DB를 연 프로그램을
   모두 닫고 `PRAGMA journal_mode = DELETE`를 실행한 뒤 `compare`부터 다시 실행합니다.

6. **발행한 파일로 테스트를 실행합니다.** 발행된 DB의 내용과 스키마를 검사하는 테스트는
   `data/v<N>/`을 읽으므로, `publish`가 끝난 뒤에 실행합니다.

   ```powershell
   dotnet build TarkovHelper.sln -c Release
   dotnet test TarkovHelper.sln -c Release --no-build --filter "Category!=E2E"
   ```

7. **발행한 파일을 커밋합니다.** 방법은 아래 "개발자 워크플로우" 절에 있습니다.

### 3. 앱 릴리즈 패키징

**TarkovHelper.csproj** 설정:
```xml
<None Update="Assets\tarkov_data.db">
    <CopyToOutputDirectory>PreserveNewest</CopyToOutputDirectory>
</None>
```

**build/Create-ReleasePackage.ps1** (릴리즈 워크플로가 실행):
```powershell
# dotnet publish (framework-dependent) → artifacts/TarkovHelper.zip 패키징
# tarkov_data.db와 db_version.txt가 포함됨
```

### 4. AutoUpdater.NET 앱 업데이트

**update.xml** (repo 루트, raw main에서 서빙): 아래는 **첫 릴리즈 후 예시** 형태입니다.
현재 커밋된 값은 `4.3.1`이며, `update.xml`은 릴리즈 자산이 존재한 뒤에야 범프됩니다
(의도된 lag; `.claude/commands/release.md` 7단계 참조):
```xml
<?xml version="1.0" encoding="UTF-8"?>
<item>
    <version>2026.7.0</version>
    <url>https://github.com/josephjang/TarkovHelper/releases/download/v2026.7.0/TarkovHelper.zip</url>
    <changelog>https://github.com/josephjang/TarkovHelper/releases/latest</changelog>
    <mandatory>false</mandatory>
</item>
```

**Services/UpdateService.cs** (업데이트 URL과 체크 로직의 소유자):
```csharp
internal const string UpdateXmlUrl = "https://raw.githubusercontent.com/josephjang/TarkovHelper/main/update.xml";

// 시작 시 1회 + 1시간 주기 + 수동 버튼으로 update.xml 체크; 새 버전 발견 시 UI에 표시.
// 사용자가 업데이트 버튼을 누르면 AutoUpdater.Start(UpdateXmlUrl)로 교체 수행.
```

### 5. DB 자동 업데이트 (DataChannel + DatabaseUpdateService)

**Services/DataChannel.cs** (채널의 와이어 규약, 즉 엔드포인트 URL과 문서 파서의 소유자):
```csharp
// csproj의 <TarkovDataFormatVersion>에서 파생 (AssemblyMetadata 경유). 하드코딩된 상수가 아님
internal static readonly string INDEX_URL    = ".../refs/heads/main/data/index.json";
internal static readonly string MANIFEST_URL = ".../refs/heads/main/data/v1/manifest.json";

// index.json/manifest.json 파싱과 문서 단위 거부 규칙도 여기에 있습니다
// (ParseIndex/ParseManifest/ParseDigest, IsBarePayloadName/IsBareVersionToken,
//  MAX_SUPPORTED_SCHEMA_VERSION).
```

**Services/DatabaseUpdateService.cs** (앱 업데이트와 독립적으로 DB만 갱신):
```csharp
// 이 빌드가 읽는 데이터 포맷 버전(DataFormatVersion)은 와이어가 아니라 빌드 정체성이므로
// 여기에 남아 있고, DataChannel이 엔드포인트 URL을 만들 때 이 값을 읽어 갑니다.

// 시작 시 1회 + 1시간 주기로 index.json과 manifest.json을 읽고, version 토큰을 로컬과 비교;
// 다르면 tarkov_data.db를 .tmp로 내려받아 digest/size 검증 후 교체하고 DatabaseUpdated 이벤트 발생
```

> **참고 (앱 업데이트와 DB의 상호작용):** 앱 self-update zip에는 릴리즈 시점의
> `tarkov_data.db`/`db_version.txt` 스냅샷이 포함되므로, DB 자동 업데이트로 더 최신 DB를
>받은 사용자가 앱을 업데이트하면 DB가 스냅샷 버전으로 잠시 되돌아갑니다. 다만 시작 시
> `StartBackgroundUpdates`가 즉시(dueTime 0) 체크하여 원격과 다르면 곧바로 다시 내려받아
> 자기 치유되므로 stale 구간은 수 초에 그칩니다. 의도된 동작입니다.

---

## 데이터베이스 구조

### Master Data (tarkov_data.db) - 읽기 전용

| 테이블 | 용도 |
|--------|------|
| `Items` | 게임 아이템 정보 |
| `Quests` | 퀘스트 기본 정보 |
| `QuestRequirements` | 퀘스트 선행 조건 |
| `QuestObjectives` | 퀘스트 목표 |
| `QuestRequiredItems` | 퀘스트 필요 아이템 |
| `HideoutStations` | 하이드아웃 스테이션 |
| `HideoutLevels` | 하이드아웃 레벨별 정보 |
| `HideoutItemRequirements` | 하이드아웃 필요 아이템 |
| `MapMarkers` | 맵 마커 (탈출구, 스폰 등) |
| `MapFloorLocations` | 맵 층 정의 |
| `Traders` | 트레이더 정보 |

### User Data (user_data.db) - 읽기/쓰기

| 테이블 | 용도 |
|--------|------|
| `QuestProgress` | 퀘스트 완료 상태 |
| `ObjectiveProgress` | 목표별 완료 상태 |
| `HideoutProgress` | 하이드아웃 건설 진행 |
| `ItemInventory` | 보유 아이템 (FIR/Non-FIR) |
| `UserSettings` | 앱 설정 |

---

## 데이터 채널 (버전 인식 업데이트 경로)

설계 문서: `docs/decisions/feature-versioned-data-channel.spec.md`

### 용어

계약 하나와, 그것을 세는 숫자 셋입니다. 이름을 섞어 쓰지 않는 것이 중요합니다.

| 이름 | 코드/필드 | 무엇인가 |
|---|---|---|
| **data format** | (개념) | 빌드가 `tarkov_data.db`를 올바르게 읽기 위해 만족해야 하는 계약 그 자체 |
| **data format version** | `dataFormatVersion`, `currentDataFormatVersion`, `<TarkovDataFormatVersion>`, `data/v<N>/` | **어느** data format인지 가리키는 정수 |
| **schema version** | `schemaVersion` | 그 정보를 담은 JSON 문서의 모양 |
| **version** | `version` | 어느 발행분인가 (동등 비교만 하는 불투명 토큰) |

정수를 담는 자리는 예외 없이 이름에 **version**이 들어갑니다. "data format"이라고만 쓰면 계약
자체를 가리키는 것이고, 그 계약을 식별하는 숫자는 언제나 "data format version"입니다. 이름만
보고 그 자리에 무엇이 들어 있는지 알 수 있어야 하기 때문입니다.

**data format**은 SQLite 스키마뿐 아니라 **각 필드의 의미와 필드가 가질 수 있는 값의 범위**
까지 포함합니다. 올릴지 판단하는 기준은 한 문장입니다.

> 직전 릴리즈 빌드가 이 데이터를 자기 코드로 읽었을 때 사용자에게 틀린 답을 보여주는가?

그렇다면 올립니다. 옛 빌드가 그냥 무시할 수 있는 변경(새 테이블, 새 컬럼, 새 행, 문서화된
범위 안의 새 값)이면 올리지 않습니다. 후자를 Confluent 용어로 **forward compatibility**라고
하며, 이 저장소에서 "additive"라고 부르던 규칙의 정식 이름입니다.

"schema"가 아니라 "format"인 이유가 있습니다. 통용되는 schema versioning(Avro, JSON Schema,
Confluent)은 **구조만** 비교하므로 필드의 의미나 허용 범위가 바뀐 것을 잡지 못합니다. 이
버전에는 바로 그 실명이 있으면 안 됩니다. Apache Iceberg의 `format-version`이 같은 개념을
같은 이름으로 씁니다. 반대로 `schemaVersion`은 Docker 매니페스트가 쓰는 그 의미, 즉 문서
자신의 모양이며 그 이상을 뜻하지 않습니다.

축이 다른 만큼 위치도 다릅니다. **data format은 선택자**(어느 엔드포인트와 대화할지를 URL로
고름)이고 **schemaVersion은 검증자**(받아온 문서를 읽을 수 있는지 판정)입니다. 7 MB짜리
페이로드는 내려받기 전에 걸러야 하므로 버전이 경로에 드러나 있어야 하고, 매니페스트는 작아서
일단 받아 읽고 판단해도 됩니다.

### 엔드포인트 배치

```
<repo>/
├── data/
│   ├── index.json                 # 지금 발행 중인 data format (채널의 유일한 가변 부분)
│   └── v1/                        # format 1 엔드포인트 (앱이 폴링하는 곳)
│       ├── manifest.json          # 새 빌드가 읽는 문서
│       ├── tarkov_data.db
│       └── db_version.txt         # 릴리즈에 복사되는 로컬 북마크의 시드
└── TarkovHelper/Assets/           # 채널 이전 빌드가 폴링하는 주소
    ├── tarkov_data.db             # v2026.7.0에 포함된 1.0.10으로 동결
    └── db_version.txt             # 1.0.10으로 동결
```

`TarkovHelper/Assets/`는 이미 배포된 빌드가 URL을 하드코딩하고 있어 변경할 수 없으므로
남겨 둡니다. v2026.7.0이 새 앱 릴리즈보다 먼저 DB 1.1.0을 받지 않도록 이 엔드포인트는
그 릴리즈가 포함했던 DB 1.0.10으로 동결합니다. 그 빌드들은 `db_version.txt` 본문 전체를
문자열 비교하므로 파일도 1.0.10 토큰으로 함께 동결하며, 저장소 테스트가 토큰, DB 크기와
digest를 정확히 고정합니다.

`data/v1/db_version.txt`는 원격 체크 문서가 아닙니다. 새 빌드는 원격에서
`manifest.json`만 읽습니다. 이 텍스트 파일은 csproj가 릴리즈 출력의
`Assets/db_version.txt`로 복사하는 **로컬 북마크의 초기값**입니다. 앱은 검증된 DB를
교체한 뒤 이 로컬 파일을 다시 씁니다. 매니페스트는 서버가 무엇을 제공하는지 말하고,
북마크는 설치본이 무엇을 가지고 있는지 말합니다.

### 스키마 고정(pin)

`TarkovHelper.csproj`의 `<TarkovDataFormatVersion>` 하나가 두 가지를 동시에 결정합니다:

1. 빌드에 번들되는 시드 DB (`data/v$(TarkovDataFormatVersion)/`에서 `Assets\`로 복사)
2. `DatabaseUpdateService`가 폴링하는 URL (`AssemblyMetadata` 경유)

따라서 번들 데이터와 폴링 채널이 어긋날 수 없습니다. 메타데이터가 없거나 잘못되면
`DatabaseUpdateService`는 기본값으로 넘어가지 않고 즉시 예외를 던집니다.

### manifest.json

```json
{
  "schemaVersion": 1,
  "dataFormatVersion": 1,
  "version": "1.0.10",
  "database": { "file": "tarkov_data.db", "digest": "sha256:...", "size": 6889472 }
}
```

- `version`은 여전히 **불투명한 동등 비교 토큰**입니다. 순서 비교를 하지 않으므로 이전 내용을
  새 토큰으로 다시 발행하면 그대로 롤백이 됩니다.
- `digest`/`size`는 다운로드 후 검증합니다. 불일치하면 임시 파일을 버리고 기존 DB를 유지하며
  북마크도 올리지 않습니다. raw GitHub이 파일별로 캐시하기 때문에 새 매니페스트와 낡은 DB가
  짝지어질 수 있는데, **버전과 해시가 같은 문서에 있어야** 그 짝이 원자적으로 검증됩니다.
- `digest`는 OCI/Sigstore처럼 **알고리즘을 앞에 붙입니다**(`sha256:<hex>`). 이 접두사가 있어야
  sha256만 아는 빌드가 "검증할 수 없는 digest"와 "digest가 아예 없음"을 구별할 수 있습니다.
  모르는 알고리즘이면 경고를 남기고 검증 없이 설치합니다. 거부하면 나중에 해시 알고리즘을
  바꾸는 일이 이미 배포된 모든 빌드에게 breaking change가 되는데, 그게 이 채널이 피하려는
  결과입니다.
- 반대로 `<algorithm>:<hex>` 형태가 아닌 digest는 **거부합니다**. 접두사 없는 16진수 문자열은
  접두사가 애초에 없애려던 모양이라(매니페스트에서 해시만 복사해 붙이는 실수), 이걸 관대하게
  읽으면 접두사를 도입한 바로 그 상황에서 검증이 조용히 꺼집니다. 앞뒤 공백은 잘라내므로
  손으로 고치다 생긴 여백은 거부 사유가 아니라 그대로 검증합니다.
- 두 필드는 리더 입장에서 **선택적**입니다. 없으면 검증 없이 설치합니다. 능력은 버전 숫자가
  아니라 필드의 존재로 판단한다는 원칙이고, 덕분에 `schemaVersion`은 거의 오를 일이 없습니다.
- `database.file`도 상수가 아니라 데이터입니다. 나중에 페이로드 파일명에 버전을 넣어 URL을
  불변으로 만드는 선택지를 막지 않습니다.
- 모르는 필드는 무시합니다. 이미 배포된 빌드는 새 어휘를 배울 수 없으므로, 엔드포인트가 새
  빌드에게만 새로운 이야기를 할 수 있어야 합니다.
- 읽을 수 없는 문서(빈 본문, 깨진 JSON, 필수 필드 누락)는 실패한 체크로 처리합니다.
  다운로드도 로컬 상태 변경도 없습니다.

### DB가 스스로 밝히는 data format

발행되는 `tarkov_data.db`에는 SQLite의 `PRAGMA user_version`으로 그 시점의 data format이
찍혀 있습니다(SQLite가 애플리케이션용으로 예약해 두고 자기는 읽지 않는 32비트 슬롯입니다).
매니페스트도 data format을 말하지만 그건 **발행자가 페이로드를 설명하는 것**이고, 스탬프는
**페이로드가 자기를 설명하는 것**입니다. 그래서 매니페스트끼리는 앞뒤가 맞으면서도 엉뚱한
파일을 가리키는 경우(손으로 복사, 잘못된 빌드의 산출물, 하다 만 format bump)를 잡습니다.

- 앱은 해시 검증을 통과한 뒤 스탬프를 확인합니다.
- `0`은 "format 0"이 아니라 "주장 없음"이고, **거부합니다.** 모든 publish는 해싱 전에 스탬프를
  찍고 못 찍으면 거기서 중단하므로, 스탬프 없이 도착한 페이로드는 publish를 거친 물건이
  아닙니다. 손으로 채운 디렉터리, 잘못된 빌드의 복사본, 하다 만 format bump가 바로 이 검사가
  잡으려던 경우이고, 매니페스트에 digest가 아예 없을 수 있는 것도 그런 페이로드입니다.
- pin과 다른 값이 찍혀 있어도 거부하고, 기존 DB와 북마크를 그대로 둡니다.
- 스탬프를 읽지 못하는 것도 거부 사유입니다. SQLite가 아예 열 수 없는 파일은 DB가 아니고
  (잘린 다운로드, 200으로 온 오류 페이지), integrity 필드는 선택적이라 그걸 대신 걸러줄 검사가
  없습니다.

발행 도구는 **복사하거나 해싱하기 전에 소스에 스탬프를 찍습니다.** 그래야 채널의 DB와
매니페스트가 같은 파일을 설명합니다. 소스를 SQLite로 열 수 없으면 publish는
거기서 실패합니다. DB가 아닌 파일이 채널에 올라가는 것을 막는 유일한 검사입니다.

### 거부 규칙

`schemaVersion`이 이 빌드의 상한보다 크거나 `dataFormatVersion`이 pin과 다르면 **거부하고 로그만 남깁니다.**
사용자에게는 알리지 않습니다. 발행 실수이지 사용자가 할 수 있는 일이 없고, 다음 publish로
고쳐지기 때문입니다.

### index.json과 스키마 올리기

```json
{ "schemaVersion": 1, "currentDataFormatVersion": 1 }
```

추가 전용으로 만들 수 없는 publish가 처음 필요해질 때:

1. 새 디렉터리 `data/v<N+1>/`를 만들고 새 데이터를 넣습니다 (도구가 아니라 사람이, 앱의 pin을
   올리는 같은 PR에서).
2. 이하 format 엔드포인트에는 더 이상 쓰지 않습니다. **덧붙이지도 고치지도 않습니다.**
3. `data/index.json`의 `currentDataFormatVersion`가 새 값을 가리킵니다 (값이 다르면 발행 도구가 자동으로 고칩니다).

뒤에 남은 빌드는 자기 pin과 `currentDataFormatVersion`를 비교해서 스스로 알아냅니다. 그래서 지나간
엔드포인트 디렉터리는 **다시는 수정되지 않고**, bump 시점에 사람이 손으로 표시를 덧붙이는 단계도
없습니다(잊어버릴 수가 없습니다). 인덱스를 읽지 못하면 마지막으로 알던 상태를 유지합니다.

뒤에 남았다는 것은 **더 새로운 앱이 반드시 존재한다**는 뜻입니다(새 스키마는 그것을 pin한 빌드
없이 생길 수 없으므로). 그래서 UI는 별도 알림을 띄우지 않고 **이미 있는 앱 업데이트 pill을
승격**시킵니다. 라벨이 결과를 말하고, 색이 성공에서 경고로 바뀝니다.

## 버전 관리

### DB 버전
- 원격 기준: `data/v<N>/manifest.json`의 `version` (예: `1.0.10`, 앱 버전과 독립)
- 로컬 북마크: 설치본의 `Assets/db_version.txt` (지금 가진 버전을 적어 두는 용도이며,
  엔드포인트가 아닙니다). 저장소의 같은 경로는 채널 이전 빌드에게 서빙되는 별개의 역할입니다.
- `DatabaseUpdateService`가 로컬/원격 **토큰**을 문자열 동등 비교하여 다르면 DB를 다운로드
  (순서 비교가 아니므로, 이전 내용을 새 토큰으로 다시 publish하면 롤백이 됩니다)
- 배포 zip에 포함됨 (없으면 신규 설치가 첫 체크에서 DB 전체를 재다운로드)

### 앱 버전 변경 시 처리

```csharp
// App.xaml.cs
private void CheckAndRefreshDataOnVersionChange()
{
    var currentVersion = Assembly.GetExecutingAssembly().GetName().Version?.ToString();
    var savedVersion = GetSavedVersion();

    if (savedVersion != currentVersion)
    {
        // 캐시 데이터 삭제 (user_data.db는 보존)
        DeleteCacheDataFiles();
        SaveCurrentVersion(currentVersion);
    }
}
```

---

## Map 데이터 소스

### MapMarkers 테이블

v3.5.0에서 tarkov.dev API를 사용하던 것이 현재는 DB 테이블로 변경됨:

```sql
SELECT Id, Name, NameKo, MarkerType, MapKey, X, Y, Z, FloorId
FROM MapMarkers
WHERE MapKey = @MapKey
```

**MarkerType 종류**:
- `PmcSpawn` - PMC 스폰 지점
- `ScavSpawn` - Scav 스폰 지점
- `PmcExtraction` - PMC 탈출구
- `ScavExtraction` - Scav 탈출구
- `SharedExtraction` - 공용 탈출구
- `Transit` - 환승 지점
- `BossSpawn` - 보스 스폰
- `Lever` - 레버

### QuestObjectives 테이블 (위치 포함)

```sql
SELECT Id, QuestId, ObjectiveType, Description, MapName,
       LocationPoints, OptionalPoints
FROM QuestObjectives
WHERE MapName = @MapName
```

**LocationPoints JSON 형식**:
```json
[{"X": 123.5, "Y": 0, "Z": -45.2, "FloorId": "main"}]
```

### map_configs.json

맵별 좌표 변환 설정 (Assets/DB/Data/map_configs.json):

```json
{
  "maps": [
    {
      "key": "Customs",
      "displayName": "Customs",
      "svgFileName": "Customs.svg",
      "calibratedTransform": [...],
      "playerMarkerTransform": [...],
      "floors": [
        {"layerId": "main", "displayName": "Ground Floor", "order": 0}
      ]
    }
  ]
}
```

---

## 업데이트 워크플로우

### 개발자 워크플로우

**DB만 갱신** (앱 릴리즈 불필요):

```
1. `tools/DataRefresh`의 prepare, fetch, refresh, hideout, compare 단계를 실행
   - 명령과 검토할 내용은 위의 "재생성 절차 (운영자 런북)" 절에 있음
2. 작업 디렉터리의 DB를 편집기로 열어 마커나 값을 수정 (필요시)
3. `tools/DataRefresh`의 publish 단계를 실행
   - DB, manifest.json, db_version.txt를 live format(`data/v<N>/`, 저장소에 있는 가장 높은
     v 디렉터리)에 씀
   - `data/index.json`은 없거나 내용이 틀렸을 때만 씀
   - `TarkovHelper/Assets/`의 레거시 DB와 db_version.txt는 건드리지 않음
   - 아이콘/맵/설정은 기존대로 Assets/에만 (앱 릴리즈로 배포되는 자산)
4. **복사된 엔드포인트 파일을 한 커밋에 함께** main에 커밋/push
   → 사용자 앱의 DatabaseUpdateService가 다음 체크(최대 1시간, 앱 재시작 시 즉시)에 자동 반영
```

> publish가 테이블이나 컬럼을 추가했다면 `DataFormatDriftTests`가 실패하면서, 커밋된 기준선
> 옆에 `TarkovHelper.Tests/DataFormatBaseline.v<N>.proposed.json`을 제안으로 써 둡니다. 커밋된
> `DataFormatBaseline.v<N>.json`은 테스트가 직접 고치지 않습니다. 제안 파일을 확인한 뒤
> `DataFormatBaseline.v<N>.json` 자리로 옮기고 publish와 같은 커밋에 함께 넣으세요. 옮기기
> 전에는 다시 실행해도 계속 실패합니다. 추가된 컬럼이 기준선에 기록되어야 다음 publish가 그
> 컬럼을 지웠을 때 테스트가 삭제를 알아볼 수 있습니다.

> publish 도구는 새 형식 디렉터리를 만들지 않습니다. 형식을 올리는 것은 앱의 pin을 함께
> 올리는 리뷰된 PR에서만 하는 의도적인 행위이며, 일상적인 publish가 실수로 형식을 바꿀 수
> 없게 하기 위한 것입니다.

**앱 릴리즈** (`/release <version>` 커맨드, 상세는 `.claude/commands/release.md`):

```
1. csproj 버전 범프 커밋 → v<version> 태그 push
2. GitHub Actions(release.yml)가 빌드/테스트/패키징 → Release + TarkovHelper.zip 생성
3. 릴리즈 노트 큐레이션
4. 자산 확인 후 update.xml 범프 (마지막: 클라이언트가 404 URL을 보지 않도록)
```

### 사용자 워크플로우

```
1. TarkovHelper 시작
2. AutoUpdater가 update.xml 체크
3. 새 버전 발견 시:
   - 다운로드 확인 대화상자 표시
   - TarkovHelper.zip 다운로드
   - 자동 설치 및 재시작
4. 새 tarkov_data.db가 자동으로 포함됨
```

---

## 관련 파일

### TarkovHelper
- `Services/UpdateService.cs` - 앱 업데이트 체크 (update.xml URL 소유), AutoUpdater 실행
- `Services/DataChannel.cs` - 데이터 채널 와이어 규약 (index.json/manifest.json URL과 문서 파서 소유)
- `Services/DatabaseUpdateService.cs` - DB 자동 업데이트 (폴링/다운로드/검증/교체, 이 빌드의 데이터 포맷 버전 소유)
- `App.xaml.cs` - 앱 버전 변경 시 캐시 초기화 (`CheckAndRefreshDataOnVersionChange`)
- `Services/UserDataDbService.cs` - 사용자 데이터 관리
- `Services/MigrationService.cs` - 버전 마이그레이션

### TarkovDataPipeline
- `Services/RefreshDataService.cs` - 데이터 새로고침
- `Services/HideoutDataService.cs` - 하이드아웃 데이터 새로고침
- `Services/TarkovDevDataService.cs` - API 연동
- `Services/WikiCacheService.cs` - Wiki 캐싱
- `Services/DataPublishService.cs` - 발행된 데이터와의 비교와 발행

### tools/DataRefresh
- `Program.cs` - 명령줄 해석
- `RefreshSteps.cs` - 재생성 단계

### TarkovDBEditor
- `Services/MapMarkerService.cs` - 맵 마커 관리
- `Services/DatabaseService.cs` - DB 코어 서비스

### 설정 파일
- `update.xml` - AutoUpdater 설정
- `data/index.json` - 지금 발행 중인 data format
- `data/v<N>/manifest.json` - 그 스키마 엔드포인트가 서빙하는 것 (버전, 해시, 크기)
- `data/v<N>/db_version.txt` - 릴리즈에 포함할 설치본 북마크의 시드 (원격 체크에는 사용하지 않음)
- `Assets/db_version.txt` - 저장소에서는 v2026.7.0의 동결된 원격 토큰, 설치본에서는 로컬 버전 기록
- `Assets/DB/Data/map_configs.json` - 맵 설정
- `TarkovHelper.csproj`의 `<TarkovDataFormatVersion>` - 시드 DB와 폴링 URL을 함께 결정하는 pin

---

## 향후 개선 가능성

1. **증분 업데이트**: 변경된 데이터만 다운로드 (현재는 DB 파일 전체 교체)

(별도 DB 업데이트, db_version.txt 버전 체크, 백그라운드 동기화는
`DatabaseUpdateService`로 구현 완료)
