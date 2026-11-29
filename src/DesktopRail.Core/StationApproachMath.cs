namespace DesktopRail.Core;

/// <summary>
/// 외부 주행 뷰 선로 투영의 공용 상수(기준 스크롤 속도, 감속 시간).
/// 좌표 투영과 S-커브 가감속은 <see cref="TrackProjection"/>에서 처리한다.
/// </summary>
public static class StationApproachMath
{
    public const double BaseScrollSpeed = 68.0;

    /// <summary>
    /// 1× 기준 정차 감속 시간(초). 감속 시작 거리는 D_brake = v0 * DefaultBrakeDurationSeconds / 3 으로 자동 연동된다.
    /// 오너가 정차 연출 시작 거리를 조정할 때는 이 상수 하나만 변경하면 1× 접근·감속과 고속 배속 시작 거리가 함께 맞춰진다.
    /// (2.8초 → 피드백 1차 5.6초 → 피드백 2차 8.0초 → 2분 도착 시퀀스 확정 때 7.0초, 2026-11-26.
    ///  1× 속도 기준 감속 거리 약 63.5dp → 127dp → 181dp → 159dp. 도착 시퀀스에서는 감속 시작 속도 기준으로 다시 계산된다)
    /// </summary>
    public const double DefaultBrakeDurationSeconds = 7.0;
}
