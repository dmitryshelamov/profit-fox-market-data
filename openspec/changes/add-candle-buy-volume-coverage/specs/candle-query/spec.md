## ADDED Requirements

### Requirement: Объём со сторонами

Система SHALL отдавать в каждой свече интервала `sidedVolume` — сумму volume тех её минут, у которых buy volume известен, — и
`sidedBuyVolume` — сумму buy volume этих минут. Если buy volume не известен ни у одной минуты свечи, оба поля MUST быть `0`.
Доля объёма с известными сторонами — `sidedVolume / volume`; продано по этой части — `sidedVolume − sidedBuyVolume`.

#### Scenario: Одна тяжёлая минута часа без сторон

- **WHEN** у часа `13:00` минута `13:29` с volume `6` и buy volume `2`, минута `13:30` с volume `3` без buy volume и минута
  `13:31` с volume `1` и buy volume `1`, и запрошен `1h`
- **THEN** у свечи `13:00` volume `10`, `buyVolume` `null`, `sidedVolume` `7`, `sidedBuyVolume` `3`

#### Scenario: Все минуты со сторонами

- **WHEN** у часа минуты с volume `1` и buy volume `0.25` и с volume `2` и buy volume `1.5`
- **THEN** у часовой свечи `buyVolume` `1.75`, `sidedVolume` `3`, `sidedBuyVolume` `1.75`

#### Scenario: Ни одной минуты со сторонами

- **WHEN** у дня акции T-Invest минуты с volume `120` и `80`, обе без buy volume, и запрошен `1d`
- **THEN** у дневной свечи `buyVolume` `null`, `sidedVolume` `0`, `sidedBuyVolume` `0`

#### Scenario: Минута

- **WHEN** запрошен `1m`, и в окне минута с volume `4` и buy volume `3` и минута с volume `2` без buy volume
- **THEN** у первой `sidedVolume` `4` и `sidedBuyVolume` `3`, у второй `buyVolume` `null`, `sidedVolume` `0` и
  `sidedBuyVolume` `0`

#### Scenario: Минуты без сделок

- **WHEN** у пяти минут Bybit volume `0` и buy volume `0`, и запрошен `5m`
- **THEN** у свечи volume `0`, `buyVolume` `0`, `sidedVolume` `0`, `sidedBuyVolume` `0`

### Requirement: Новые поля не меняют прежних

Поля свечи, которые чтение отдавало до появления `sidedVolume` и `sidedBuyVolume`, MUST сохранить имена, значения и смысл:
потребитель, который новых полей не читает, получает те же значения, что раньше.

#### Scenario: Прежние поля той же свечи

- **WHEN** на тех же сохранённых минутах запрошен тот же `1h`
- **THEN** `openTime`, `open`, `high`, `low`, `close`, `volume`, `turnover` и `buyVolume` свечи и `covered` ответа такие же,
  как до изменения

## MODIFIED Requirements

### Requirement: Объём покупок интервала

Система SHALL отдавать в свече интервала `buyVolume` — сумму buy volume её минут. Если buy volume неизвестен хотя бы у
одной сохранённой минуты свечи, `buyVolume` свечи MUST быть `null`: сумма по части минут читалась бы как перевес продаж.
Сумму по известным минутам и их объём свеча отдаёт отдельно, в `sidedBuyVolume` и `sidedVolume` (см. «Объём со сторонами»).

#### Scenario: Одна минута часа без сторон

- **WHEN** у часа две минуты: volume `4` с buy volume `3` и volume `2` без buy volume
- **THEN** `buyVolume` часовой свечи — `null`, `sidedVolume` — `4`, `sidedBuyVolume` — `3`
