# 게임 오디오 파일 (임시 합성음)

이 폴더의 `.wav` 파일은 `tools/gen_placeholder_audio.py`로 생성한 **임시 합성음**이다(docs/PHASE3D_TECH.md 6.2~6.3절).
최종 음원으로 교체할 때는 **같은 파일명으로 덮어쓰면** 코드 수정 없이 반영된다.

| 채널 | 파일명 | 용도 |
|---|---|---|
| ASMR | `asmr_rail_loop.wav` | 주행 중 반복 재생(정차·연료 정지·차고·부재 시 페이드아웃) |
| BGM | `bgm_main.ogg` | **빈 자리**(파일이 없으면 경고 로그 1회 후 조용히 건너뜀) |
| SFX | `sfx_station_bell.wav` | 정류장 도착 종 |
| SFX | `sfx_depart_whistle.wav` | 정상 출발 기적 |
| SFX | `sfx_fuel_stall.wav` | 연료 부족 정지음 |
| SFX | `sfx_alert.wav` | 스토리 대화·컷신 알림음 |
| SFX | `sfx_unlock.wav` | 감정 조율 해금음 |
| SFX | `sfx_ui_click.wav` | UI 클릭·키 입력 클릭음(선택) |

임시 음원을 다시 생성하려면 저장소 루트에서:

```powershell
python tools/gen_placeholder_audio.py
```
