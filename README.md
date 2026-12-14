# 피디메이트 (PdfMate)


광고·워터마크·서버 업로드 없이 **100% 오프라인 로컬**에서 여러 PDF를 합치고, 페이지를 회전·이동·삭제하고, 원하는 구간이나 1장씩 분할 저장할 수 있는 **.NET 10 + WPF** 데스크톱 유틸리티입니다.

![피디메이트 라이트 테마](docs/main-light.png)
![피디메이트 다크 테마](docs/main-dark.png)

## 다운로드

설치 없이 실행하는 파일 하나입니다(.NET 포함, Windows 10/11 64비트): **[PdfMate.exe](https://keisoft.kr/pdfmate/PdfMate.exe)** · [소개 페이지](https://keisoft.kr/pdfmate/)

코드 서명이 없어 처음 실행할 때 Windows SmartScreen 경고가 나올 수 있습니다(**추가 정보 → 실행**).

---

## 왜 만들었나요? (수요 근거)

- **클리앙 (2026-09-28)** — [PDF 편집기 - SGPDF Pro 1.3.5 (댓글 28)](https://www.clien.net/service/board/pds/19270546): Adobe Acrobat Pro의 구독료 부담과 무료 웹/상용 툴의 광고 문제로 인해, 회사·개인 환경에서 **인터넷 연결 없이** 다중 파일 드래그 앤 드롭·문서 병합·페이지 나누기·순서 변경만 가볍게 처리할 수 있는 로컬 도구의 수요가 확인되었습니다.
- **Hacker News (2025-11-22)** — [Show HN: A privacy-first, client-side toolbox](https://news.ycombinator.com/item?id=46018221): 민감한 PDF 문서를 광고·트래킹이 있는 외부 웹 서버에 업로드하지 않고 로컬에서만 병합·분할하려는 수요.

---

## 요구 사항

- **Windows 10 / 11**
- **.NET 10 SDK** (`net10.0-windows`)

---

## 빌드 및 실행 방법

이 폴더(`PdfMate.sln`, `PdfMate.csproj`가 있는 곳)에서 터미널을 열고 아래 명령을 실행하세요.

```powershell
dotnet build PdfMate.sln
dotnet run --project PdfMate.csproj
```

실행 인자로 PDF 경로를 넘기면 시작할 때 바로 불러옵니다: `dotnet run --project PdfMate.csproj -- a.pdf b.pdf`

- **Visual Studio 2026**: `PdfMate.sln` 파일을 열어 `F5` 또는 상단 실행 버튼으로 시작합니다.
- **VS Code**: 프로젝트 폴더를 열고 C# Dev Kit 확장에서 `PdfMate.csproj`를 대상으로 실행합니다.

### 실행 파일(exe) 만들기

.NET 런타임까지 포함한 파일 하나(약 60MB)를 만듭니다.

```powershell
dotnet publish PdfMate.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o publish
```

---

## 현재 구현 범위

### 실제 동작하는 기능
- **다중 PDF 불러오기**: 파일 선택 대화상자(`+ PDF 추가`) 또는 창 전체 드래그 앤 드롭으로 여러 PDF를 한 번에 불러옵니다.
- **파일·페이지 목록 관리**: 파일별 색상 구분, 총 페이지 수·용량 표시, 파일 순서 위/아래 이동, 파일 제거, 기본 PDF 뷰어로 원본 열기.
- **페이지 편집**: 개별/다중 선택, 왼쪽·오른쪽 90° 회전, 페이지 순서 앞/뒤 이동, 선택 페이지 삭제.
- **PDF 병합 저장**: 현재 배치된 페이지 순서와 회전 각도를 그대로 반영해 하나의 PDF로 저장합니다 (`Task.Run` 비동기 처리).
- **선택 페이지 추출**: 체크한 페이지만 골라 별도 PDF로 저장합니다.
- **PDF 분할 저장**:
  - **구간별 분할**: `1-3, 4-6, 8` 같은 구간 입력으로 여러 PDF 파일로 분할 저장.
  - **1장씩 모두 분리**: 모든 페이지를 1장짜리 개별 PDF로 일괄 저장.
- **오류 내성**: 손상되었거나 암호가 걸린 PDF가 섞여 있어도 해당 파일만 오류 배너에 안내하고 나머지 파일은 정상 처리합니다.

### 미구현 / 추후 확장 예정 (TODO)
- **페이지 내부 실제 이미지 썸네일 미리보기**: 현재 페이지 카드는 원본 파일 색상, 페이지 번호, 용지 크기(A4 등), 회전 각도를 시각적으로 보여줍니다. 실제 페이지 내용 픽셀 렌더링(`Windows.Data.Pdf` 또는 `PDFium`)은 TODO로 남아 있으며, 필요 시 좌측 파일 목록의 `열기` 버튼으로 기본 PDF 뷰어에서 원본을 확인할 수 있습니다.
- **암호화된 PDF 비밀번호 입력 후 열기**: 현재는 암호화된 PDF를 건너뛰고 안내합니다.
- **마우스 드래그로 페이지 카드 순서 직접 재배치**: 현재는 `◀ 앞으로` / `뒤로 ▶` 버튼과 파일 단위 `↑` / `↓` 버튼으로 순서를 바꿉니다.

---

## 사용한 NuGet 패키지

- **`PDFsharp` (v6.2.4, MIT License)**: ※ 6.5.0부터는 AGPL/상용 라이선스를 코드에서 선택해야 해서(미선택 시 모든 PDF 읽기가 실패), MIT인 6.2.x에 고정했습니다. 순수 .NET 관리 코드로 PDF 파일 읽기(`PdfReader`), 페이지 복사(`AddPage`), 회전(`Rotate`), 병합·분할 저장을 처리합니다.

---

## 시험용 PDF

[`testdata/`](testdata)에 A4 세로·가로, A3, Letter 용지와 30쪽 문서, 손상된 PDF, PDF가 아닌 파일이 들어 있습니다. 병합·분할·오류 안내를 시험해 볼 수 있습니다.

`dotnet build`(경고·오류 0개)와 실행(라이트/다크 화면)까지 확인했습니다. 병합·분할 저장과 덮어쓰기 확인창은 직접 시험해 보세요.

---

## 라이선스

[MIT License](LICENSE) © 2026 KEISOFT
