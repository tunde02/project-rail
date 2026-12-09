대사 교차 검토 18회차(#1 높음) 결과에 따라 `DeliverResource` 검증 및 견본 규칙을 보완합니다.

- 이유: `DeliverResource`에서 `Reward.FuelRatio > 0`을 허용하면 실제 하중(`LoadMultiplier`) 증가에 따라 `TankCapacity = 120.0 * L`(최대 609.6)이 커질 때 `maxRewardCoins < minDeliverCoins` 부등식이 선실 1칸(`L=1.04`)만 늘어도 깨집니다.
- 지시:
  1. `PassengerQuestCatalog.Validate()`의 `DeliverResource` 규칙에 **`Reward.FuelRatio == 0`을 함께 강제**하세요 (`CoinsMinutes == 0 && FuelRatio == 0` — 납품 보상은 정액 `FixedCoins` 또는 `Gears`만 허용하며 동종 금지·`maxRewardCoins < minDeliverCoins` 유지).
  2. 비납품 유형(`Keystrokes`, `FocusSession`, `ListenStory`, `WitnessWeather`)의 `Reward.FuelRatio` 허용 범위는 `[0, 0.50]`으로 유지해 `COMPANION_V2_TECH` 6.3절(연료 20~40%)·정식 대사(0.25~0.35 단독 보상)와 맞추세요.
  3. `[초안]` `game/data/passenger_quests.json` 견본 중 `DeliverResource`에 `fuelRatio > 0`이 있다면 `fixedCoins`로 바꾸고, `PassengerQuestTests`에도 `DeliverResource` + `FuelRatio > 0` 거부 케이스를 추가하세요.
