# 인저스티스 2 한글패치 — Injustice 2 (PC / Steam)

[![Latest Release](https://img.shields.io/github/v/release/Yenos451/Injustice-2-Korean-Patch?label=Latest%20Release&color=blue)](https://github.com/Yenos451/Injustice-2-Korean-Patch/releases/latest)
[![Code License: MPL-2.0](https://img.shields.io/badge/License-MPL--2.0-brightgreen.svg)](LICENSE)
[![Translation License: CC BY-NC-SA 4.0](https://img.shields.io/badge/Translation-CC%20BY--NC--SA%204.0-lightgrey.svg)](Workspace/Translation/LICENSE-TRANSLATION.md)
[![Font License: SIL OFL 1.1](https://img.shields.io/badge/Font-SIL%20OFL%201.1-orange.svg)](THIRD_PARTY_LICENSES.md)

**인저스티스 2** (*Injustice 2 / Legendary Edition*, PC / 스팀)를 위한 **비침습 현대화 한글패치(동적 패치 엔진)**, **단독 실행 GUI 패처**, **번역 비교·수정 에디터**, 그리고 **Font v2 GPU 텍스처 아틀라스 빌드 도구** 프로젝트입니다.

> **👉 [최신 버전 한글패치 다운로드 (GitHub Releases)](https://github.com/Yenos451/Injustice-2-Korean-Patch/releases/latest)**  
> 일반 사용자분들은 위 링크에서 **`Injustice2KorPatcher.exe`**(약 1.21 MB, x64) 하나만 내려받아 실행하시면 됩니다.

---

## 주요 특징

1. **원본 게임 파일 0% 내장 — 동적 패치 엔진 (`Injustice2KorPatcher.exe`, ~1.21 MB)**
   - 배포되는 패처 `.exe`와 이 저장소에는 **원본 게임 바이너리, 영문 원문, AES 키 상수, 순정 UE3 패키지가 단 1바이트도 포함되지 않습니다.**
   - 설치 시 사용자 PC에 정품 설치된 Steam 게임 파일(`Injustice2.exe`, `oo2core_4_win64.dll`, `Config\Coalesced.ini`, `Localization\Coalesced.ENG`, `Asset\ui_c_inGameFonts.xxx`)을 읽어 한글 패치 파일(`Coalesced.KOR`, `ui_c_inGameFonts_kor.xxx`, `Config\Coalesced.ini` 언어 등록)을 실시간으로 안전하게 조립합니다.
   - `Config\Coalesced.ini`는 최초 설치 시 `Coalesced.ini.vanilla_bak`으로 비파괴 백업되며, **영문 순정으로 복원** 버튼 한 번으로 100% 원상 복구할 수 있습니다.

2. **비침습 `dinput8.dll` 프록시 — 순정 실행 파일·무결성 목록 100% 무변조**
   - `Injustice2.exe`, `ContentValidationData.txt`, `X64TOC.txt`, `Localization\Coalesced.ENG`를 디스크에서 전혀 수정하지 않습니다.
   - 7 KB 경량 Win32 프록시(`Binaries\Retail\dinput8.dll`)가 실행 시 메모리에서만 다음 4가지를 안전하게 처리합니다:
     1. 런타임 콘텐츠 청크 해시 검증 우회 (`ContentValidation::VerifyChunkHash`)
     2. 프리로드 폰트 패키지 경로 리다이렉트 (`ui_c_inGameFonts_chi` → `ui_c_inGameFonts_kor`)
     3. `-LANGUAGEFORCOOKING=kor` 실행 시 프로필 로드의 `ENG` 강제 초기화 방지
     4. 스토리 모드·컷신 자막 언어 코드를 `kor`로 연결 (영어 음성은 그대로 유지)
   - 문제 진단이 필요한 경우 환경 변수 `IJ2_KOR_LOG=1`을 설정하고 실행하면 `Binaries\Retail\dinput8_kor.log`에 패치 상태를 기록합니다(기본값: 로그 미생성).

3. **Font v2 GPU 텍스처 아틀라스 현대화 (`Noto Sans KR SemiBold`)**
   - 과거 구 한글패치의 CJK 한자 영역 하이재킹(`U+9A88~U+9FA5`)을 완전히 폐기하고, 순수 **UTF-8 완성형 한글(`U+AC00~U+D7A3`)** 기반으로 전환했습니다.
   - 64비트 UE3 Scaleform GFx 4.01 규격에 맞춘 **`4096×2048 PF_BC4` GPU 텍스처 아틀라스 (2,541자)**로 선명하고 지연 없는 한글 렌더링을 제공합니다.

4. **본편 + DLC 통합 45,780건 한글화 및 스토리·엔딩 말투 전면 교정**
   - UI/메뉴, 옵션, 멀티버스, 기어·장비, 기술표·튜토리얼, 스토리 모드, 캐릭터 엔딩 등 5개 통합 로컬라이징 파일(총 45,780건)을 UTF-8 JSON 오버라이드로 구조화했습니다.
   - 오프닝 배트맨 연설·브리핑의 격식 있는 존댓말, 로빈(데미안)↔배트맨 및 브루스↔루시우스·슈퍼걸·고릴라 그로드·닥터 페이트 등 캐릭터 성격에 맞춘 말투·존댓말 격식 조정, 성우 지시문 유출·인명 표기 불일치·마크다운 잔재 등 QA 오류를 정정했습니다.

5. **전용 번역 비교·수정 에디터 (`Injustice2KorEditor.exe`)**
   - 영문 원문과 한글 번역을 좌우로 대조하며 전체 49,644개 편집 가능 항목을 즉시 검색·필터링·수정하고, 원클릭으로 패처 `.exe`까지 재빌드할 수 있습니다.

---

## 설치 및 사용 방법 (일반 사용자)

1. [GitHub Releases 페이지](https://github.com/Yenos451/Injustice-2-Korean-Patch/releases/latest)에서 **`Injustice2KorPatcher.exe`**를 내려받아 실행합니다. *(64비트 Windows 기본 `.NET Framework 4.x` 사용, 별도 런타임 불필요)*
2. Steam 게임 폴더(`Injustice2`)가 자동 감지되면 **`한글 패치 설치 / 업데이트`** 버튼을 클릭합니다.
3. Steam 라이브러리 → *Injustice 2* 우클릭 → **속성** → **일반** → **시작 옵션**에 아래 문구를 입력합니다.
   ```text
   -LANGUAGEFORCOOKING=kor
   ```
4. 게임을 실행합니다.
   > **참고 (온라인 멀티플레이):** 온라인 대전 매칭 시에는 패처에서 **`영문 순정으로 복원`** 버튼을 누르고 시작 옵션을 비운 뒤 플레이하세요.  
   > **참고 (해상도 설정 팁):** 고주사율 모니터(120Hz/144Hz 등) 환경에서 인게임 `그래픽 설정 → 해상도` 항목이 `1280x720`으로 보일 경우, *Injustice 2* 기본 엔진이 동일 해상도를 주사율별로 여러 칸 나열하기 때문입니다. 오른쪽 화살표로 넘기거나 `%LOCALAPPDATA%\Injustice2\UserSettings.ini`에서 `FullScreenWidth=1920`, `FullScreenHeight=1080`으로 직접 지정할 수 있습니다.

---

## 번역 비교·수정 에디터 (`Injustice2KorEditor.exe`)

영문 원문과 한글 번역을 나란히 비교하며 문구를 다듬고, 수정본을 패처 `.exe`에 바로 반영할 수 있는 전용 GUI 에디터입니다.

### 주요 기능
- **전체 텍스트 고속 탐색 (49,644건)**: 5개 로컬라이징 파일(`DCF2Game`, `QLOCStrings`, `DCF2Billboards`, `Descriptions`, `UnrealEd`)을 가상화 그리드로 지연 없이 탐색합니다. *(순수 커맨드 버튼 시퀀스는 자동 보호)*
- **카테고리·섹션 필터 및 실시간 검색**: 스토리/시네마틱 자막, 캐릭터 엔딩(멀티버스), UI/메뉴/설정/온라인, 멀티버스/포털/래더/챌린지, 기술표/튜토리얼/연습, 장비/인벤토리/언락, 사용자 수정(`★`), 경고·오류(`⚠`)별 즉시 필터링.
- **실시간 QA 검증**:
  - **폰트 글리프 검증**: Font v2 아틀라스(`2,541자`)에 없는 문자를 입력하면 즉시 빨간색 오류 표시.
  - **서식·UI 태그 검증**: `%s`, `%d`, `%hs`, `[LBL]` 등 게임 태그 불일치 즉시 경고.
  - **자막 타이밍 자동 잠금**: 스토리·엔딩 자막의 프레임 타이밍(`예: 4993 ~ 5005 프레임`)을 분리·잠금해 대사만 안전하게 편집.
  - **줄바꿈 자동 변환**: `Enter` 입력 시 UE3 INI 규격(`\n`)으로 자동 저장.
- **비파괴 오버라이드 저장 & 원클릭 재빌드**:
  - 원본 배치(`01_*.json`)는 건드리지 않고, 수정한 항목만 `Workspace\Translation\Batches\99_User_Overrides_<파일명>.json`에 저장합니다.
  - 상단 **`저장 & 패치·EXE 재빌드`** 버튼으로 `Tools\ApplyOverrides.ps1`과 `Tools\BuildPatcherExe.ps1`을 자동 실행해 최신 `Injustice2KorPatcher.exe`를 즉시 빌드합니다.

### 에디터 단축키
| 단축키 | 기능 |
|---|---|
| `Ctrl + F` | 검색창 포커스 |
| `Alt + ↑` / `Alt + ↓` | 이전 / 다음 항목 이동 |
| `F8` | 다음 수정 항목 또는 경고/오류 항목으로 이동 |
| `Ctrl + S` | 사용자 오버라이드 JSON 저장 |
| `Ctrl + Shift + B` | 저장 및 패치·`Injustice2KorPatcher.exe` 재빌드 |

---

## 소스에서 직접 빌드하기 (개발자 / 번역 기여자)

### 사전 요구 사항
- 64비트 Windows 10 / 11 (`.NET Framework 4.x`, Windows PowerShell 5.1 기본 포함)
- 합법적으로 구매·설치된 Steam판 *Injustice 2*
- 프록시 DLL(`dinput8.dll`) 재컴파일 시 Visual Studio / MSVC Build Tools (x64 `cl.exe`) 필요
- 폰트 아틀라스를 새로 구우려면 시스템에 `Noto Sans KR` 설치 필요 (`Tools\BuildFontV2.ps1`)

### 빌드 명령어
```powershell
# 1. 비침습 프록시 DLL 빌드 (Build\dinput8.dll + Workspace\Proxy\dinput8.dll)
powershell -NoProfile -ExecutionPolicy Bypass -File Tools\BuildProxyDll.ps1

# 2. 단독 실행형 동적 패처 EXE 빌드 (Build\Injustice2KorPatcher.exe)
#    (Data\Vanilla_Files가 있으면 자동 설치·재설치·복원 4종 E2E 테스트 수행)
powershell -NoProfile -ExecutionPolicy Bypass -File Tools\BuildPatcherExe.ps1

# 3. 전용 번역 비교·수정 에디터 EXE 빌드 (Build\Injustice2KorEditor.exe)
powershell -NoProfile -ExecutionPolicy Bypass -File Tools\BuildEditorExe.ps1

# 4. (선택) 번역 오버라이드 일괄 적용 및 QA 검증
powershell -NoProfile -ExecutionPolicy Bypass -File Tools\ApplyOverrides.ps1

# 5. (선택) Font v2 GPU 아틀라스 재생성
powershell -NoProfile -ExecutionPolicy Bypass -File Tools\BuildFontV2.ps1
```

---

## 폴더 구조

```text
├── Proxy/                     # 비침습 dinput8.dll 프록시 C++ 소스 [MPL-2.0]
├── Patcher/                   # 단독 동적 패처 GUI & 코어 (C# WinForms) [MPL-2.0]
├── Editor/                    # 번역 비교·수정 에디터 GUI & 코어 (C# WinForms) [MPL-2.0]
├── Tools/                     # 빌드·검증·폰트 아틀라스 생성 스크립트 및 코어 라이브러리 [MPL-2.0]
├── Workspace/
│   ├── Font/                  # Noto Sans KR 기반 Font v2 아틀라스 (GFX + BC4 + 메타) [OFL-1.1]
│   └── Translation/
│       ├── Batches/           # 5개 통합 로컬라이징 UTF-8 번역 JSON [CC BY-NC-SA 4.0]
│       └── LICENSE-TRANSLATION.md
├── LICENSE                    # 코드 라이선스 (Mozilla Public License 2.0)
├── THIRD_PARTY_LICENSES.md    # 서드파티 폰트 라이선스 고지 (Noto Sans KR — SIL OFL 1.1)
└── .gitignore                 # 원본 게임 파일·빌드 산출물·중간 파일 커밋 차단
```

---

## 라이선스 (License)

| 대상 | 라이선스 | 비고 |
|---|---|---|
| **소스코드** (`Proxy/`, `Patcher/`, `Editor/`, `Tools/`) | **Mozilla Public License 2.0 (`MPL-2.0`)** | 기존 파일 수정·재배포 시 수정본 소스 공개 의무 ([전문 보기](https://www.mozilla.org/en-US/MPL/2.0/)) |
| **번역 데이터** (`Workspace/Translation/`) | **CC BY-NC-SA 4.0** | 저작자 표시 · 비영리 · 동일조건변경허락 ([전문 보기](https://creativecommons.org/licenses/by-nc-sa/4.0/)) |
| **폰트 아틀라스** (`Noto Sans KR`) | **SIL Open Font License 1.1 (`OFL-1.1`)** | `THIRD_PARTY_LICENSES.md` 참고 ([전문 보기](https://openfontlicense.org/open-font-license-official-text/)) |

---

## 면책 고지 (Disclaimer)

본 프로젝트는 **비영리 팬 한글화 및 기술 현대화 프로젝트**이며, Warner Bros. Entertainment Inc., DC Comics, NetherRealm Studios, QLOC과 어떠한 공식적 제휴·후원 관계도 없습니다.  
*Injustice 2* 및 모든 캐릭터·스토리·상표·원본 게임 에셋의 저작권은 각 원저작자에게 있으며, 이 저장소와 배포 파일에는 어떠한 원본 게임 파일이나 상용 에셋도 포함되지 않습니다.
