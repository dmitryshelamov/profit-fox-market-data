# Tasks

Каждая группа закрывается, когда проходят `dotnet build`, `dotnet test` и
`scripts/verify-format.sh backend/ProfitFox.MarketData.sln`. Тесты пишутся раньше кода: сначала красный тест, потом код.
Прежние тесты истории gRPC не правятся вовсе. Прежние тесты чтения свечей REST получают только `SidedVolume` и
`SidedBuyVolume` в ожидаемых записях `CandleInternal`: ни одно прежнее значение и ни одно утверждение не меняется, прежние поля
не меняются (решение 3 `design.md`). Если задача требует иного — остановиться и записать это в раздел «Открыто после применения» в конце файла. Группа 3 трогает прод и идёт
только по слову владельца.

## 1. Объём со сторонами в свече интервала

- [x] 1.1 Интеграционные тесты `GetCandlesQueryHandlerTests` — все сценарии требования «Объём со сторонами» дельты
  `candle-query` и сценарий «Одна минута часа без сторон» требования «Объём покупок интервала». Значения сверяются точно, как
  `decimal`, в том числе дробные (`0.25` + `1.5`). Проверка: новые тесты красные, прежние зелёные.
- [x] 1.2 `GetCandlesQueries.BucketsSql`: два агрегата решения 6 (`coalesce(sum(volume) FILTER (WHERE buy_volume IS NOT NULL),
  0)`, `coalesce(sum(buy_volume), 0)`); выражение `buyVolume` не трогается. `CandleBucketDb`, `CandleInternal` и
  `GetCandlesQueryHandler.ToInternal` получают `SidedVolume` и `SidedBuyVolume`. XML-описание `CandleInternal` говорит, что
  они значат, что покрытие — `SidedVolume / Volume`, а продано по известной части `SidedVolume − SidedBuyVolume`.
  `GetCandleHistoryQueries` не меняется. Проверка: тесты 1.1 зелёные, прежние тесты `GetCandleHistoryQueryHandlerTests`,
  `FeedHistoryTests` и `CandleFeedServiceTests` зелёные без правок.
- [ ] 1.3 Интеграционный тест `CandlesControllerTests`: ответ `1h` в JSON на минутах сценария «Одна тяжёлая минута часа без
  сторон» несёт `"buyVolume":null`, `"sidedVolume":7`, `"sidedBuyVolume":3`. Сценарий «Прежние поля той же свечи»: прежние
  тесты `A_stored_window_gives_the_candles_of_the_interval_without_asking_the_exchange` и
  `Minutes_storage_does_not_hold_are_loaded_from_the_exchange_first` получают только новые поля в ожидаемых записях (у часа
  `10:00` первого — `3` и `1.75`, у остальных свечей — `0` и `0`); значения прежних полей, `covered` и утверждения не меняются.
  Параметры записи — без значений по умолчанию. Проверка: новый тест сначала красный, потом зелёный; `/openapi/v1.json` в Development показывает оба
  поля у свечи.

## 2. Проверка изменения целиком

- [ ] 2.1 `dotnet build`, `dotnet test` (юнит и интеграционные), `scripts/verify-format.sh backend/ProfitFox.MarketData.sln` и
  проверка XML-описаний хука pre-commit проходят. Проверка: вывод команд без ошибок.
- [ ] 2.2 Сервис, запущенный локально на одноразовой базе, на вставленных минутах часа (одна из них без buy volume) отдаёт по
  `GET api/instruments/{id}/candles?interval=1h&from=&to=` свечу с `buyVolume` `null` и ненулевыми `sidedVolume` и
  `sidedBuyVolume`, равными суммам по известным минутам. Проверка: ответ записан в описание PR.

## 3. Выкладка и проверки на проде (по слову владельца)

- [ ] 3.1 PR в `main`, ревью, слияние; версия выкатывается на прод обычным порядком. Проверка: `GET /health` отвечает, версия
  образа новая.
- [ ] 3.2 SOLUSDT linear, `1h` за `[2026-12-04T13:00Z, 2026-12-04T14:00Z)`. Ожидается: `buyVolume` `null`, `sidedVolume`
  `809849.7`, `sidedBuyVolume` `361969.2` (это суммы по 59 минутам `1m` того же часа, прочитанным до выкладки). Прежние поля
  те же, что до выкладки: `volume` `1039392.6`, `turnover` `68657745.519`. Проверка: ответ записан в PR.
- [ ] 3.3 SOLUSDT linear, `1h` за `[2026-12-03T00:00Z, 2026-12-10T00:00Z)`: сумма `sidedVolume` по 168 часам равна сумме
  volume минут со сторонами за те же 7 дней (90 832 709,3), доля — 96,0 %; 4 часа с `buyVolume` `null`, как до выкладки.
  Проверка: числа записаны в PR.
- [ ] 3.4 Акция T-Invest, `1d` за день до 26 августа 2025 года (если он загружен): `buyVolume` `null`, `sidedVolume` `0`,
  `sidedBuyVolume` `0`. Проверка: ответ записан в PR.
- [ ] 3.5 История gRPC не изменилась: `CandleFeed.History` `1h` SOLUSDT за `[2026-12-04, 2026-12-05)` — у свечи `13:00` нет
  `buy_volume` и других новых полей. Хэш потребителя (`HistoryHash` в `profit-fox`) по этому окну тот же, что до выкладки,
  если он записан. Проверка: результат записан в PR.
- [ ] 3.6 Сессия `profit-fox` извещена: поля выкатаны, их смысл — по решениям 1–5 `design.md`; изменение `add-trading-start`
  предложено отдельно.
