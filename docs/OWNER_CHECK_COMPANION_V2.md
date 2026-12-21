# 동반자 v2 오너 실기 확인 패키지 (owner-check)

[owner-check 절차](</file:C:/Users/JSH/Documents/Workspace/project-rail/docs/procedures/owner-check.md>)에 따라 **동반자 v2(단위 ①~④)**와 **수직 슬라이스 선택 항목**을 바로 실행·확인하고 결과를 채워 넣을 수 있도록 정리한 확인표입니다.  
확인을 마친 뒤 아래 표의 `결과(OK/이상함)`·`느낌·메모` 열을 채우거나, 채팅으로 항목 번호와 한 줄 느낌만 알려주시면 로그 추적·수정·결정 반영까지 이어서 처리합니다.

---

## 먼저 자동 확인됨
- `.\tools\run_checks.ps1`: **5줄 전부 PASS** (① 데이터 **20/20** + ② 시뮬레이션 **558/558** = **578개**, 게임 빌드 경고 0, KeyProbe `--selftest` PASS, 경제 시뮬레이터 = `tools/economy_sim.expected.txt`)
- `.\tools\run_checks.ps1 -Tier godot`: **PASS** (게임 빌드 경고 0, Godot 스모크 **6/6 PASS**)
- 단위 ④ 하단 바 정지 휘도 측정(기준 `×1.05` 이하): 서리눈 `33.2`(×1.013, 밝은 화소 `0.15%`), 증기 안개 `54.8`(×1.032, `0.61%`), 여우비 `53.2`(×1.002, `0.99%`), 오로라 일반 뷰 `34.4`(×1.043, `0.33%`)

---

## 실행 전 기본 규칙
1. **실행 위치**: 저장소 루트(`C:\Users\JSH\Documents\Workspace\project-rail`)의 PowerShell 또는 CMD에서 [run.cmd](</file:C:/Users/JSH/Documents/Workspace/project-rail/run.cmd>)로 실행합니다.
2. **세이브 보호**: 아래 확인 명령은 모두 `--no-save`가 들어 있어 실제 세이브(`user://save.json`)를 건드리지 않습니다. 자유 주행을 보실 때는 `.\run.cmd --no-save --dev-fast --dev-rich`(또는 `.\run.cmd fast --no-save`)를 쓰세요. *(`.\run.cmd fast` 단독 실행은 세이브를 씁니다.)*
3. **공백 구분 옵션**: `cmd.exe`의 `=` 인자 분리 문제를 피하기 위해 모든 옵션은 `--dev-ui todo`처럼 **공백 구분**으로 적었습니다. 그대로 복사해 실행하시면 됩니다.
4. **720p·125% 모의 확인**: 현재 모니터에서 720p·125% 배치를 바로 보려면 명령 끝에 `--dev-screen 1280x720@1.25`를 붙이세요. (`run.cmd`는 최대 9개 인자까지 전달하므로, 인자 7개인 변종 4종 명령에 붙일 때는 딱 9개로 맞습니다.)
5. **종료·로그 기록**: 창을 닫거나 콘솔에서 `Ctrl+C`로 종료합니다. 이상한 점이 있으면 콘솔 창 마지막 로그 몇 줄을 함께 남겨 주세요.

---

## 세션 A — 단위 ① (메모 · 한글 IME · 포커스 · 선택지 대화 · 스탬프)

### 실행
```powershell
.\run.cmd --no-save --dev-ui todo
.\run.cmd --no-save --dev-ui choice
.\run.cmd --no-save --dev-ui stamps
# 선택: 평생 누적 통계·자원 탭 함께 보기
.\run.cmd --no-save --dev-ui lifetime
```
참고 캡처: [todo_1080p_100.png](</file:C:/Users/JSH/Documents/Workspace/project-rail/docs/ai-log/assets/companion-v2-unit1/todo_1080p_100.png>) · [todo_720p_125.png](</file:C:/Users/JSH/Documents/Workspace/project-rail/docs/ai-log/assets/companion-v2-unit1/todo_720p_125.png>) · [choice_1080p_100.png](</file:C:/Users/JSH/Documents/Workspace/project-rail/docs/ai-log/assets/companion-v2-unit1/choice_1080p_100.png>) · [stamps_1080p_100.png](</file:C:/Users/JSH/Documents/Workspace/project-rail/docs/ai-log/assets/companion-v2-unit1/stamps_1080p_100.png>) · [lifetime_1080p_100.png](</file:C:/Users/JSH/Documents/Workspace/project-rail/docs/ai-log/assets/companion-v2-unit1/lifetime_1080p_100.png>)

| #   | 무엇을                    | 어떻게(재현 순서)                                                                                                                                 | 정상이면                                       | 결과(OK/이상함)                       | 느낌·메모                                                                                                                                                                                                                                                                                                                                              |
| --- | ---------------------- | ------------------------------------------------------------------------------------------------------------------------------------------ | ------------------------------------------ | -------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| A1  | 메모 입력 포커스 진입           | 메모장 등 다른 앱을 클릭한 뒤 `--dev-ui todo` 입력칸을 눌러 바로 타이핑(2\~3회 반복)                                                                                 | 매번 클릭 즉시 키 입력이 메모칸에 들어감                    | 메모는 잘 작동하나, 개선점이 몇 가지 보임         | - 5개 이상 메모할 수 없는 경고문이 패널 크기를 변경해버려서 경고문이 뜨면 패널 크기가 커졌다가, 없어지면 다시 작아지는 현상 발생<br>- 최대 메모 개수 10개 정도로 늘리는 게 좋아보임<br>- 메모 후 엔터를 누르면 이전에 있던 앱으로 포커스 및 커서가 되돌아가고 있는데, 익숙하지 않아서 실수가 나오고 있음. 엔터는 그냥 메모 적는 칸으로 커서를 옮기는 것으로 변경<br>- 확장 뷰에서 메모 패널을 우측 상단에 더 붙이기<br>- 종합 패널을 연 상태에서 메모를 열면 메모가 종합 패널 위에 겹쳐서 그려지는데, 우측에 따로 그리는 게 나을 듯<br>- 메모 스크롤바와 삭제 버튼이 겹쳐 있음 |
| A2  | 한글 IME 마지막 음절·포커스 복귀   | 입력칸에 한글 조합을 끝내지 않은 채 `Enter`, `[추가]` 클릭, 바깥 앱 클릭 각각 시도                                                                                     | 마지막 음절이 잘리지 않고 보존되며, 바깥 클릭 시 직전 앱으로 포커스 복귀 | ok                               |                                                                                                                                                                                                                                                                                                                                                    |
| A3  | 입력 중 상단 투명 여백 클릭 투과    | 입력칸에 커서가 있는 상태로 일반 바 위쪽 투명 영역(배경 다른 앱) 클릭                                                                                                  | 클릭이 뒤 앱으로 그대로 투과되고 입력 모드도 자연스럽게 종료         | ok                               |                                                                                                                                                                                                                                                                                                                                                    |
| A4  | 선택지 대화·스탬프 톤 및 720p 배치 | `--dev-ui choice`, `--dev-ui stamps` 확인 (`--dev-screen 1280x720@1.25` 포함 비교, 특히 `chat_daily_wallclock_joy`·`chat_daily_windvane_joy` 톤 확인) | 글자 잘림·겹침 없음. 톤·가독성은 **보고 판단해 주세요**         | 무엇을 어떻게 확인하는 건지 안내가 모호해서 확인하지 못함 |                                                                                                                                                                                                                                                                                                                                                    |

---

## 세션 B — 단위 ② (5채널 ASMR · 기상 조율기 6종 · 예열/냉각)

### 실행
```powershell
.\run.cmd --no-save --dev-ui sound-mixer
.\run.cmd --no-save --dev-ui weather-tuner
# 선택: 90분 하루 주기 색온도 흐름 보기 (20배속, --no-save)
.\run.cmd --no-save --dev-fast --dev-rich
```
참고 캡처: [sound-mixer_720p_125.png](</file:C:/Users/JSH/Documents/Workspace/project-rail/docs/ai-log/assets/companion-v2-unit2/sound-mixer_720p_125.png>) · [sound-mixer-expanded_1080p_100.png](</file:C:/Users/JSH/Documents/Workspace/project-rail/docs/ai-log/assets/companion-v2-unit2/sound-mixer-expanded_1080p_100.png>) · [weather-tuner-6_720p_125.png](</file:C:/Users/JSH/Documents/Workspace/project-rail/docs/ai-log/assets/companion-v2-unit4/weather-tuner-6_720p_125.png>) · [weather-tuner-6_1080p_100.png](</file:C:/Users/JSH/Documents/Workspace/project-rail/docs/ai-log/assets/companion-v2-unit4/weather-tuner-6_1080p_100.png>)

| #   | 무엇을                   | 어떻게(재현 순서)                                                                                                                     | 정상이면                                                                       | 결과(OK/이상함)                 | 느낌·메모 |
| --- | --------------------- | ------------------------------------------------------------------------------------------------------------------------------ | -------------------------------------------------------------------------- | -------------------------- | ----- |
| B1  | 임시 환경음 3종 청취          | `--dev-ui sound-mixer`에서 화실(`asmr_firebox_loop`)·시계탑(`asmr_clocktower_loop`)·밤바람(`asmr_night_wind_loop`) 슬라이더를 각각 올려 15초 이상 청취 | 루프 이음새 튐·귀 피로 없음. 음질·분위기는 **보고 판단해 주세요**                                   | ok                         |       |
| B2  | 60초 예열 → 냉각 정차 → 전환   | `--dev-ui weather-tuner`를 켜 두고 60초 기다려 반딧불이 전환 순간 관찰·청취                                                                        | 냉각 정차음(`sfx_weather_tuner_cool`) 후 최소 3분 냉각 정차하며 기상 전환. 체감은 **보고 판단해 주세요** | ok                         |       |
| B3  | 6종 조율기 스크롤·해금·720p 배치 | 같은 화면에서 잠긴 2종 해금 시도·스크롤 확인, `--dev-screen 1280x720@1.25`로도 겹침 확인                                                               | 버튼·스크롤 겹침 없이 조작 가능. 가독성은 **보고 판단해 주세요**                                    | ok                         |       |
| B4  | 90분 하루 주기 색온도 (선택)    | `--no-save --dev-fast --dev-rich`로 잠시 켜 두고 시간대 변화 관찰                                                                           | 새벽→낮→황혼→밤 색온도가 자연스럽게 전환됨. **보고 판단해 주세요**                                   | 해당 명령어로 실행했으나, 색 온도 변화가 없음 |       |

---

## 세션 C — 단위 ③ (단편 승객 의뢰 · 3뷰 배지 · 이야기 완독)

### 실행
```powershell
.\run.cmd --no-save --dev-ui quest-popup
.\run.cmd --no-save --dev-ui quest-story
.\run.cmd --no-save --dev-ui quest-medium
.\run.cmd --no-save --dev-ui quest-mini
```
참고 캡처: [quest-popup_1080p_100.png](</file:C:/Users/JSH/Documents/Workspace/project-rail/docs/ai-log/assets/companion-v2-unit3/quest-popup_1080p_100.png>) · [quest-popup_720p_125.png](</file:C:/Users/JSH/Documents/Workspace/project-rail/docs/ai-log/assets/companion-v2-unit3/quest-popup_720p_125.png>) · [quest-story_720p_125.png](</file:C:/Users/JSH/Documents/Workspace/project-rail/docs/ai-log/assets/companion-v2-unit3/quest-story_720p_125.png>) · [quest-medium_1080p_100.png](</file:C:/Users/JSH/Documents/Workspace/project-rail/docs/ai-log/assets/companion-v2-unit3/quest-medium_1080p_100.png>) · [quest-mini_1080p_100.png](</file:C:/Users/JSH/Documents/Workspace/project-rail/docs/ai-log/assets/companion-v2-unit3/quest-mini_1080p_100.png>)

| #   | 무엇을                    | 어떻게(재현 순서)                                                      | 정상이면                                               | 결과(OK/이상함) | 느낌·메모                   |
| --- | ---------------------- | --------------------------------------------------------------- | -------------------------------------------------- | ---------- | ----------------------- |
| C1  | 팝업 실제 마우스 클릭·툴팁        | `--dev-ui quest-popup`에서 완료·수락·거절 버튼 클릭 및 접힌 카드 호버(툴팁) 확인       | 상태 전환·보상 반영 정상, 툴팁·버튼 반응 자연스러움                     | ok         | 가장 하단 불이익에 관한 설명은 필요 없음 |
| C2  | 이야기 `[승객 의뢰]` 4줄 완독    | `--dev-ui quest-story`에서 말풍선 4줄을 클릭해 끝까지 넘김                     | 4줄 완독 시 의뢰 완료 처리 + 토스트/보상 표시. 대사 톤은 **보고 판단해 주세요** | ok         |                         |
| C3  | 중간 뷰·최소화 탭 `[의뢰 N]` 배지 | `--dev-ui quest-medium`, `--dev-ui quest-mini`에서 배지 위치 확인 및 좌클릭 | 다른 UI를 가리지 않으며 클릭 시 의뢰 팝업이 바로 열림                   | ok         |                         |
| C4  | 720p·125% 가독성          | 위 명령에 `--dev-screen 1280x720@1.25`(또는 실제 720p 모니터)로 확인          | 글자 잘림·클리핑 없음. 크기·밀도는 **보고 판단해 주세요**                | ok         |                         |

---

## 세션 D — 단위 ④ (신규 `pixelfx` 4종 · 변종 4종 · 여우비 빗소리 · 도감 단서 · `[관찰]` 대화)

### 실행
```powershell
# 1) 신규 기상 3종 + 여우비 빗소리 (창에서 중간/확대 외부 뷰로 전환해 함께 확인 가능)
.\run.cmd --no-save --dev-weather frost --dev-time 23:00
.\run.cmd --no-save --dev-weather mist --dev-time 19:00
.\run.cmd --no-save --dev-weather sunshower --dev-time 14:00

# 2) 에테르 오로라 (페이드인 때문에 15~22초 정도 지켜보기)
.\run.cmd --no-save --dev-weather frost --dev-sighting aurora --dev-time 23:00

# 3) 복합 변종 4종
.\run.cmd --no-save --dev-weather mist --dev-sighting airship-gold --dev-time 19:00
.\run.cmd --no-save --dev-weather frost --dev-sighting birds-frost --dev-time 19:00
.\run.cmd --no-save --dev-weather sunshower --dev-sighting fireworks-ether --dev-time 19:30
.\run.cmd --no-save --dev-weather rain --dev-sighting express-midnight --dev-time 23:00

# 4) 도감 9종 단서 · 상세 관찰 기록 · [관찰] 말풍선
.\run.cmd --no-save --dev-ui codex-postcards
.\run.cmd --no-save --dev-ui codex-postcard-detail
.\run.cmd --no-save --dev-ui sighting-obs
```
참고 캡처: [weather-frost_1080p_100.png](</file:C:/Users/JSH/Documents/Workspace/project-rail/docs/ai-log/assets/companion-v2-unit4/weather-frost_1080p_100.png>) · [weather-mist_1080p_100.png](</file:C:/Users/JSH/Documents/Workspace/project-rail/docs/ai-log/assets/companion-v2-unit4/weather-mist_1080p_100.png>) · [weather-sunshower_1080p_100.png](</file:C:/Users/JSH/Documents/Workspace/project-rail/docs/ai-log/assets/companion-v2-unit4/weather-sunshower_1080p_100.png>) · [sighting-aurora-normal_1080p_100.png](</file:C:/Users/JSH/Documents/Workspace/project-rail/docs/ai-log/assets/companion-v2-unit4/sighting-aurora-normal_1080p_100.png>) · [sighting-aurora_1080p_100.png](</file:C:/Users/JSH/Documents/Workspace/project-rail/docs/ai-log/assets/companion-v2-unit4/sighting-aurora_1080p_100.png>) · [sighting-airship-gold_1080p_100.png](</file:C:/Users/JSH/Documents/Workspace/project-rail/docs/ai-log/assets/companion-v2-unit4/sighting-airship-gold_1080p_100.png>) · [sighting-birds-frost_1080p_100.png](</file:C:/Users/JSH/Documents/Workspace/project-rail/docs/ai-log/assets/companion-v2-unit4/sighting-birds-frost_1080p_100.png>) · [sighting-fireworks-ether_1080p_100.png](</file:C:/Users/JSH/Documents/Workspace/project-rail/docs/ai-log/assets/companion-v2-unit4/sighting-fireworks-ether_1080p_100.png>) · [sighting-express-midnight_1080p_100.png](</file:C:/Users/JSH/Documents/Workspace/project-rail/docs/ai-log/assets/companion-v2-unit4/sighting-express-midnight_1080p_100.png>) · [codex-postcards_1080p_100.png](</file:C:/Users/JSH/Documents/Workspace/project-rail/docs/ai-log/assets/companion-v2-unit4/codex-postcards_1080p_100.png>) · [codex-postcard-detail_1080p_100.png](</file:C:/Users/JSH/Documents/Workspace/project-rail/docs/ai-log/assets/companion-v2-unit4/codex-postcard-detail_1080p_100.png>) · [sighting-obs_720p_125.png](</file:C:/Users/JSH/Documents/Workspace/project-rail/docs/ai-log/assets/companion-v2-unit4/sighting-obs_720p_125.png>)

| #   | 무엇을                  | 어떻게(재현 순서)                                                                       | 정상이면                                                                     | 결과(OK/이상함) | 느낌·메모                                                                                                                                                            |
| --- | -------------------- | -------------------------------------------------------------------------------- | ------------------------------------------------------------------------ | ---------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| D1  | 신규 기상 3종 루프·눈부심      | `frost` / `mist` / `sunshower` 각각 일반 바·확대 외부 뷰에서 15초 이상 감상                       | 루프 끊김·깜빡임·작업 방해 눈부심 없음. 비주얼은 **보고 판단해 주세요**                              | ok         | 안개는 너무 기차와 선로에만 깔려서 날씨로 느껴지지 않음 / 비 이펙트 프레임 드랍인지 아니면 이펙트 자체가 뭔가 끊기게 만들어진 건지 무조건 문제가 있음                                                                           |
| D2  | 여우비 빗소리 청취           | `sunshower` 실행 상태에서 빗소리 환경음 청취                                                   | 여우비에 어울리는 약한 빗소리가 끊김 없이 재생됨. 음량·질감은 **보고 판단해 주세요**                       | ok         |                                                                                                                                                                  |
| D3  | 오로라·변종 4종 연출         | `aurora`(20초 관찰) 및 변종 4종을 일반 바·확대 외부 뷰에서 확인                                      | 팔레트 구분·비행/통과 연출이 자연스러움. 지붕선·열차 겹침(아래 결정 `열린-4`·`열린-5`) 포함 **보고 판단해 주세요** | 문제 있음      | sighting 발생된 채로 뷰를 변경하면 위치도 같이 바뀜(일반 -> 확대 변경 시 오로라가 창과 같이 올라감)                                                                                                  |
| D4  | 도감 9종 단서 · `[관찰]` 대화 | `codex-postcards`(잠긴 카드 호버 툴팁) → `codex-postcard-detail` → `sighting-obs` 말풍선 클릭 | 미수집 단서 2줄+툴팁 정상, 상세 `[첫 목격 관찰 기록]`·`[관찰]` 말풍선 표시. 문구 톤은 **보고 판단해 주세요**   | 문제 있음      | UI 가 기본적으로 너무 복잡하고 중복된 정보를 한 번에 제시하고 있음. 겉으로 보이는 목격 정보가 커서를 올렸을 때에도, 클릭했을때 하단에도 똑같은 문구로 보여주고 있는 게 너무 쓸데없음. 그리고 하단에 문구로 보여줄 때 UI 크기가 변경되는 게 너무나도 보기 싫고 완성도가 떨어져보임 |

---

## 세션 E (선택) — 수직 슬라이스 0구간 전체 흐름 ([HANDOFF.md](</file:C:/Users/JSH/Documents/Workspace/project-rail/docs/HANDOFF.md>) 5.1)

### 실행
```powershell
.\run.cmd story
```
*(`story` 프리셋은 자동으로 `--no-save`가 적용됩니다. 기존 세이브 로드 직후 패럴랙스 점프만 별도 확인하려면 백업 후 일반 실행으로 1회 확인하세요.)*

| #   | 무엇을               | 어떻게(재현 순서)                                                                           | 정상이면                                       | 결과(OK/이상함) | 느낌·메모 |
| --- | ----------------- | ------------------------------------------------------------------------------------ | ------------------------------------------ | ---------- | ----- |
| E1  | 0구간 3×3 스토리·컷신 리듬 | `.\run.cmd story`로 클라라·테오·마르타, 소녀 말투, 브람 초상화, 5분 정차·1.5h 컷신 템포 체감                    | 흐름이 자연스럽고 막힘 없음. 리듬·톤은 **보고 판단해 주세요**      | ok         |       |
| E2  | 주행·정차·뷰 전환 일치     | 출발/도착 감속(`TrackProjection`), 일반↔중간 뷰 배경 일치, 6프레임 증기 v2(v1 4프레임 복귀 여부), 역 접근 연출 비중 확인 | 전환 어긋남이나 튐 없음. v2 증기 유지 여부는 **보고 판단해 주세요** | ok         |       |

---

## 실기 후 결정이 필요한 열린 항목 5건

| #    | 영역         | 확인된 내용                                                          | 선택지                            | 결정·메모 |
| ---- | ---------- | --------------------------------------------------------------- | ------------------------------ | ----- |
| 열린-1 | 단위 ② 기상 조율 | 0구간 1회 기상 조율 후 80% 재가동 주기가 초기 추정(`~8시간`)보다 짧은 실측 **`1~1.5시간`**임 | 현행 유지 / 요구량 또는 쿨다운 상향          | 유지    |
| 열린-2 | 단위 ③ 승객 의뢰 | 같은 유형 대기 의뢰가 2개 이상 있을 때 뒤쪽 대기 의뢰의 제한시간(60분) 처리                  | 그대로 흘림(현행) / 선두 완료 전까지 일시정지    | 유지    |
| 열린-3 | 단위 ③ 승객 의뢰 | 확장 5탭(내부 뷰 등)에 머무는 동안 기상 감상(`WitnessWeather`) 누적 처리             | 확장 뷰에서는 중지 유지(현행) / 확장 뷰에서도 누적 | 유지    |
| 열린-4 | 단위 ④ 오로라   | 일반 바(`NormalBar`)에서 오로라 커튼 빛살 끝이 지붕선 위에 살짝 겹침(`SkyFront`)       | 지붕선 겹침 유지(현행) / 지붕 뒤로 내림       | 유지    |
| 열린-5 | 단위 ④ 급행열차  | 심야 특급(및 기본 급행열차)이 플레이어 열차와 같은 높이에서 겹쳐 지나감                       | 기존 겹침 유지(현행) / 별도 레일 레이어 분리    | 유지    |

---

### 기준 밖에서 이상한 점
- (표에 없는 끊김, 깜빡임, 클릭 씹힘, 오타, 거슬리는 소리/색감, 기대와 달랐던 조작감 등을 자유롭게 적어 주세요.)

우클릭 UI 메뉴들이 일관성도 없고(확대 뷰 체크 표시), 그룹화나 깊이에 따른 정리도 되어 있지 않고, 모든 기능이 불필요하게 전부 들어가 있음. 심플하게 전부 다시 변경