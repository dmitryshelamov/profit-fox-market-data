# Spec Delta

## MODIFIED Requirements

### Requirement: Акции T-Invest в каталоге

С T-Invest система SHALL брать только акции режима TQBR в рублях, доступные для торговли через API, с положительными лотом и
шагом цены. Количество акции измеряется в штуках, его шаг и минимум MUST равняться лоту. У акции система SHALL хранить
название компании, признак T-Invest, разрешён ли по ней шорт, и площадку T-Invest, чьё расписание торгов она держит, и
менять их при синхронизации; акция без шорта остаётся в каталоге.

#### Scenario: Акция другого режима

- **WHEN** T-Invest листингует `SBER` в TQBR в рублях и ещё одну акцию в режиме `SPBXM`
- **THEN** в каталог попадает только `SBER`

#### Scenario: Акция без шорта

- **WHEN** T-Invest листингует в TQBR в рублях `SBER` с разрешённым шортом и `ABIO` с запрещённым
- **THEN** в каталоге обе акции: у `SBER` шорт разрешён, у `ABIO` — нет

#### Scenario: Шорт запретили

- **WHEN** в каталоге у `SBER` шорт разрешён, а T-Invest листингует её с запрещённым шортом
- **THEN** после синхронизации у того же инструмента шорт запрещён

#### Scenario: Название и площадка акции

- **WHEN** T-Invest листингует `SBER` с названием `Сбер Банк` и площадкой `moex_mrng_evng_e_wknd_dlr`
- **THEN** в каталоге у `SBER` название `Сбер Банк` и площадка `moex_mrng_evng_e_wknd_dlr`

#### Scenario: Название сменилось

- **WHEN** в каталоге у акции название `Тинькофф`, а T-Invest листингует её с названием `Т-Технологии`
- **THEN** после синхронизации у того же инструмента название `Т-Технологии`

## ADDED Requirements

### Requirement: Листинг акции T-Invest в ответе

Листинг акции T-Invest в ответе каталога MUST содержать `uid` — идентификатор акции в T-Invest, `ticker`, `name` —
название компании, как его даёт T-Invest, `rules.tickSize` — шаг цены в рублях, `rules.quantityStep` и
`rules.minQuantity` — лот в штуках акции, и `shortEnabled`: `true`, если T-Invest разрешает по акции шорт, иначе `false`.
У листинга Bybit полей `name` и `shortEnabled` нет.

#### Scenario: Акция в ответе

- **WHEN** в каталоге `SBER` с `uid` `e6123145-…`, названием `Сбер Банк`, лотом `10`, шагом цены `0.01` и разрешённым
  шортом
- **THEN** `GET api/instruments/tinvest` отдаёт у неё `"exchange": "tinvest"`, `"uid": "e6123145-…"`, `"ticker": "SBER"`,
  `"name": "Сбер Банк"`, `"rules"` с `"tickSize": 0.01`, `"quantityStep": 10`, `"minQuantity": 10` и
  `"shortEnabled": true`

#### Scenario: У Bybit признака нет

- **WHEN** в каталоге linear `BTCUSDT` Bybit
- **THEN** в его листинге в ответе нет полей `name` и `shortEnabled`
