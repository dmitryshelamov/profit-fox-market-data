# profit-fox-market-data

## Production

Production runs on soyo-02 (`192.168.8.213`) in the local network only. It is the `profit-fox-market-data` compose project
of `docker-compose.prod.yml`:

| Service | What it does |
|---|---|
| `db` | TimescaleDB on the volume `profit-fox-market-data-db`; no port leaves the server |
| `market-data` | the service; migrates the database on start; REST on `http://192.168.8.213:5236`, gRPC on `192.168.8.213:5237`, both without authorization |

The deploy is the pipeline of profit-fox (its README, "Production"). Nothing is built on soyo-02 or anywhere in the LAN: from
Russian networks some nuget.org addresses fail at TLS. A GitHub-hosted runner builds the image, soyo-02 pulls it from the
public GHCR package `ghcr.io/dmitryshelamov/profit-fox-market-data`, and a self-hosted runner of this repository on soyo-03
(`192.168.8.142`, label `soyo-03`) only starts the deploy on soyo-02 over SSH.

### Versions

A version is a number `N`: tag `vN` on a commit of `main`, and the image `:N` built from that commit (label
`org.opencontainers.image.revision`). A rebuild of a commit keeps its number. Branches `release/x.y.z` are only names of pull
requests.

### Deploy and roll back

1. A merge into `main` runs CI, then `.github/workflows/deploy.yml`. Once CI passes, the `build` job tags the commit
   `v<max+1>` and pushes the image `:N`.
2. The `image` job checks that `:N` is in GHCR, and the `deploy` job on soyo-03 waits for the owner's approval in the
   `production` environment: Actions → the Deploy run → Review deployments → Approve.
3. The job runs `deploy N` on soyo-02 over SSH. `~/profit-fox-market-data/deploy.sh` checks on GitHub that tag `vN` is on a
   commit of `main`, downloads `docker-compose.prod.yml` of that commit to `~/profit-fox-market-data/releases/N/`, pulls the
   image and checks it is built from that commit. Then it starts the database, replaces the service and waits up to 120 s for
   `/health`. The running version is in `~/profit-fox-market-data/current`.

To roll back, or to deploy a version again: Actions → Deploy → Run workflow on `main` with the version number, then approve.
Such a run builds nothing; the image `:N` must be in GHCR. A rollback keeps the data, but the database keeps the migrations of
the newer version: roll back only to a version that works with them.

On the server, `docker compose -p profit-fox-market-data ps` lists the services and
`docker compose -p profit-fox-market-data logs market-data` shows the logs of the service. `/health` answers `Healthy` while
the database answers, and 503 otherwise.

### Settings without a restart

`~/profit-fox-market-data/config/market-data.json` on soyo-02, if it exists, overrides any setting of `appsettings.json` and of the
environment of `docker-compose.prod.yml`, and the service reads it again on each change. The folder is mounted into the container
read-only as `/app/config`. When a change takes effect:

| Settings | Take effect |
|---|---|
| `BybitApi` (`RequestsPerSecond`, `LimitPauseSeconds`, `BanPauseMinutes`), `TInvestApi:MarketDataRequestsPerMinute` | at once: the next request, the next pause |
| `HistoryRead` (`MaxConcurrentReads`, `StatementTimeoutSeconds`) | from the next call of `History` |
| `TradingSchedule` (`IntervalMinutes`, `TInvest:Enabled`, `TInvest:Exchange`, `TInvest:DaysAhead`) | from the next read of the schedule, background or `POST api/trading-schedule/tinvest/sync` |
| the sections of the loadings and streams (`CandleSync`, `OpenInterestSync`, `FundingPaymentSync`, `LongShortRatioSync`, `BuyVolumeSync`, `InstrumentSync`, `CandleStream`, `LiquidationStream`, `OrderBookStream`, `TickerCollection`, `FullHistory`) | from the next round of each |
| `Kestrel`, `ConnectionStrings`, `Metrics`, `Serilog` | only after a restart |

```bash
ssh 192.168.8.213 'nano ~/profit-fox-market-data/config/market-data.json'
```

```json
{ "BybitApi": { "LimitPauseSeconds": 5, "RequestsPerSecond": 8 } }
```

A call of `History` whose statement waits for the database longer than `HistoryRead:StatementTimeoutSeconds` (120 by default; the
writes keep the timeout of the connection string) ends with `UNAVAILABLE`, and its consumer reads again. To let the statements wait
longer while the database is slow:

```json
{ "HistoryRead": { "StatementTimeoutSeconds": 300 } }
```

A file that is not valid JSON, or no file, leaves the service on the settings of its image, at start and on a change alike; the log
says so. A value that breaks a section, such as `"RequestsPerSecond": 0`, is logged once, and the section keeps its last valid
settings until it is fixed; the same value in the file at a start stops the service, as a broken image would. The folder is made
once as `soyo` (README, "Setting up the machines"), or Docker makes it owned by root.

### Secrets

The secrets live only in `~/profit-fox-market-data/.env.prod` on soyo-02 (mode `600`), never in git, the image or GitHub:

```text
MARKETDATA_DB_PASSWORD=<64 hex characters>
MARKETDATA_TINVEST_TOKEN=<a read-only token of T-Invest>
```

The token is one of this service only: T-Invest counts its limits per token, so a token shared with profit-fox would share
them too.

### Metrics

The service pushes the metrics of its calls to Bybit and T-Invest over OTLP to the Prometheus of profit-fox on soyo-03
(`Metrics__OtlpEndpoint` in `docker-compose.prod.yml`), under the job `profit-fox-market-data`. Their names are those of
profit-fox, so its dashboard "Bybit REST" counts this service in the load on the IP.

The dashboard "Market data" is not provisioned: it lives in the Grafana of soyo-03 (`http://192.168.8.142:3000`) and is edited
there. `deploy/grafana/market-data.json` is its copy, to import it into a new Grafana: Dashboards → New → Import → Upload
dashboard JSON file. After a change in Grafana worth keeping, export it (Share → Export → Save to file) over that file.

### A new deploy.sh

The deploy key can run only `~/profit-fox-market-data/deploy.sh`, so a change to `deploy/deploy.sh` reaches the server by
hand, after its PR is merged and before its version is deployed. A change of the command raises `DEPLOY_PROTOCOL` in the
script and in `deploy.yml`, and the old copy refuses the new workflow until it is replaced:

```bash
ssh 192.168.8.213 'curl -fsSL https://raw.githubusercontent.com/dmitryshelamov/profit-fox-market-data/main/deploy/deploy.sh -o ~/profit-fox-market-data/deploy.sh && chmod 700 ~/profit-fox-market-data/deploy.sh'
```

### Setting up the machines

Done once. Steps with `sudo` or in the GitHub settings are the owner's.

The owner, on soyo-02: `curl` and `jq` for `deploy.sh`, Docker Engine with Compose from the official Docker repository and `soyo`
in the `docker` group, with the log rotation and `live-restore` of soyo-01:

```bash
ssh -t 192.168.8.213 'sudo apt-get update -q && sudo apt-get install -y -q curl ca-certificates jq && curl -fsSL https://get.docker.com | sudo sh && sudo usermod -aG docker soyo && echo "{\"log-driver\":\"json-file\",\"log-opts\":{\"max-size\":\"10m\",\"max-file\":\"3\"},\"live-restore\":true}" | sudo tee /etc/docker/daemon.json && sudo systemctl restart docker'
```

On soyo-03: a runner of this repository, `soyo-03-profit-fox-market-data` with the label `soyo-03`, next to the one of
profit-fox (`~/actions-runner-profit-fox`) in `~/actions-runner-profit-fox-market-data`: the runner of the version of the other,
downloaded from `github.com/actions/runner/releases`, and registered with a token of this repository, which `gh` gives:

```bash
gh api -X POST repos/dmitryshelamov/profit-fox-market-data/actions/runners/registration-token --jq .token | ssh 192.168.8.142 'read -r token; cd ~/actions-runner-profit-fox-market-data && ./config.sh --url https://github.com/dmitryshelamov/profit-fox-market-data --token "$token" --name soyo-03-profit-fox-market-data --labels soyo-03 --work _work --unattended'
```

It runs as the user service `actions-runner-profit-fox-market-data.service` of `soyo` (`~/.config/systemd/user`, `ExecStart`
its `run.sh`, `Restart=always`), which linger keeps running without a login, so it needs no `sudo`:

```bash
ssh 192.168.8.142 'systemctl --user status actions-runner-profit-fox-market-data.service'
```

The owner, in GitHub:

- Settings → Environments → New environment `production`: required reviewer — the owner; deployment branches — selected
  branches, `main`.
- Settings → Actions → General → Approval for running fork pull request workflows from contributors: "Require approval for
  all external contributors".
- Settings → Rules → Rulesets → New tag ruleset for `v*`: restrict updates and deletions, block force pushes. Creation stays
  allowed: the `build` job creates the tags.
- After the first build: the package `profit-fox-market-data` → Package settings → Change visibility → Public. Until then
  soyo-02 cannot pull the image and the deploy fails at the pull, before anything changes.

The agent, with the owner's approval. On soyo-03, the deploy key and the host key of soyo-02:

```bash
ssh soyo@192.168.8.142 'ssh-keygen -t ed25519 -N "" -C profit-fox-market-data-deploy -f ~/.ssh/profit-fox-market-data-deploy && ssh-keyscan -t ed25519 192.168.8.213 >> ~/.ssh/known_hosts'
```

On soyo-02, the script and the password of the database, generated on the server and never printed (before the first merge into
`main`, copy `deploy/deploy.sh` with `scp` instead):

```bash
ssh 192.168.8.213 'mkdir -p ~/profit-fox-market-data && curl -fsSL https://raw.githubusercontent.com/dmitryshelamov/profit-fox-market-data/main/deploy/deploy.sh -o ~/profit-fox-market-data/deploy.sh && chmod 700 ~/profit-fox-market-data/deploy.sh'
```

```bash
ssh 192.168.8.213 'umask 077 && test ! -e ~/profit-fox-market-data/.env.prod && printf "MARKETDATA_DB_PASSWORD=%s\n" "$(openssl rand -hex 32)" > ~/profit-fox-market-data/.env.prod'
```

The folder of the settings file, before the first deploy that mounts it:

```bash
ssh 192.168.8.213 'mkdir -p ~/profit-fox-market-data/config'
```

The deploy key in `authorized_keys` of soyo-02, allowed only from soyo-03 and only as `deploy.sh`:

```bash
ssh soyo@192.168.8.142 'cat ~/.ssh/profit-fox-market-data-deploy.pub' | sed 's|^|from="192.168.8.142",command="/home/soyo/profit-fox-market-data/deploy.sh",no-pty,no-port-forwarding,no-agent-forwarding,no-X11-forwarding,no-user-rc |' | ssh 192.168.8.213 'cat >> ~/.ssh/authorized_keys'
```

The owner, the token of T-Invest, typed into the server and never shown:

```bash
ssh -t 192.168.8.213 'umask 077 && read -rsp "T-Invest token: " token && echo && printf "MARKETDATA_TINVEST_TOKEN=%s\n" "$token" >> ~/profit-fox-market-data/.env.prod'
```

## Trading schedule

The main session of the shares of T-Invest by day: the continuous trading and the closing auction of MOEX. The service reads it from
T-Invest (`TradingSchedules`) when it starts and every `TradingSchedule:IntervalMinutes` (60), from now on for
`TradingSchedule:TInvest:DaysAhead` days (7), and keeps every day it was told, but the day the period ends inside. If T-Invest tells
fewer days ahead, the days it told are kept and the rest is a warning in the log; today and tomorrow it must tell. Fewer than five
weekdays without a main session are kept only if the venue has a main session stored in the 14 days before; else the read fails, as
a venue whose intervals are of other types never stores one. The venue it reads
is `TradingSchedule:TInvest:Exchange` or, while that is empty, the venue of most listed shares of the catalog (on a tie the venue
read last); that schedule counts for every share. While it waits, the background checks the venue every minute and reads at once
when it changed. Today and the days ahead come only from T-Invest, in the schedule of the venue read now. A past day that venue did
not tell is the day another venue told last, if one did, and else comes from the calendar `TradingSchedule:TInvest:Calendar` of the
settings: periods of hours in Moscow, non-trading dates and trading weekends.

```bash
curl -s 'http://localhost:5236/api/trading-schedule/tinvest?from=2026-11-27&to=2026-12-07'
```

```json
[
  {
    "date": "2026-11-30",
    "mainSession": {
      "start": "2026-11-30T07:00:00+00:00",
      "end": "2026-11-30T15:55:00+00:00",
      "closingAuctionEnd": "2026-11-30T16:00:00+00:00"
    },
    "source": "exchange",
    "venue": "moex_mrng_evng_e_wknd_dlr"
  },
  { "date": "2026-12-05", "mainSession": null, "source": "exchange", "venue": "moex_mrng_evng_e_wknd_dlr" }
]
```

- `from` and `to` are dates of the trading, `YYYY-MM-DD`, both included and both required, at most 366 days; for TQBR the day of the
  trading is the calendar day of Moscow. A period that ends before it starts or is longer is a `400`.
- The days come by date. `mainSession` holds UTC moments: `start` and `end` of the continuous trading (its last minute candle opens a
  minute before `end`) and `closingAuctionEnd`, the end of the closing auction, whose price comes in the candle between `end` and
  `closingAuctionEnd`. `source` is `exchange` when T-Invest told the day and `calendar` when the calendar of the settings gave it;
  `venue` is the venue whose schedule told the day, another than the one read now for a past day only another venue told, and
  `null` for a day of the calendar.
- `"mainSession": null` means the day has no main session: a holiday, a weekend. A day missing from the answer means the service does
  not know it, as tomorrow before T-Invest told it or a day before the first period of the calendar: do not trade on it.
- Until task 6.4 of the change `add-trading-schedule` has checked how T-Invest tells the weekend session (the next one is 5–6 December
  2026), do not trade on a Saturday or a Sunday by this schedule.

`POST api/trading-schedule/tinvest/sync` reads the schedule from T-Invest now; without a period, as the background does, and with
`from` and `to`, those days from the start of `from` to the end of `to` in Moscow, from now on when `from` is today in Moscow, and
each of them must come. A period that starts earlier goes as it is: that is how to try whether T-Invest gives past days. A read made
once a stored main session has started does not replace it with an answer without one. When there is something to tell, the read
answers `200` with `keptSessions` (the stored sessions it kept), `untold` (the days ahead T-Invest did not tell yet) and
`uncheckedWeekdays` (weekdays saved without a main session that were too few to check), such as
`{"keptSessions": ["2026-11-30"], "untold": [], "uncheckedWeekdays": []}`. To mend such a day, read it again with `force=true` and the period of that day; only a
read of named days takes it.

```bash
curl -s -i -X POST 'http://localhost:5236/api/trading-schedule/tinvest/sync?from=2026-11-30&to=2026-11-30&force=true'
```

```bash
curl -s -i -X POST 'http://localhost:5236/api/trading-schedule/tinvest/sync?from=2026-11-30&to=2026-12-03'
```

With `dryRun=true` the read saves nothing and answers `200` with what T-Invest told: `venue`, `intervalTypes` (each once), `days` as a
read would save them and `rejection`, why a read would not save them, or `null`. Only a dry run takes `exchange`, a venue to try instead
of the one the schedule is read of (a read with `exchange` is a `400`). Try other venues and the past this way: a read saves the days of
its venue, and `GET` answers only with the days of the venue read now.

```bash
curl -s -X POST 'http://localhost:5236/api/trading-schedule/tinvest/sync?dryRun=true&exchange=MOEX&from=2026-11-30&to=2026-12-03'
```

| Answer | When |
|---|---|
| `200` | a dry run: what T-Invest told, nothing saved; or a read with something to tell: `keptSessions`, `untold`, `uncheckedWeekdays` |
| `204` | the days of the answer are saved |
| `400` | no token of T-Invest, no venue yet (sync the catalog first), half a period or a wrong one, `exchange` without `dryRun`, `force` without a period or with `dryRun`, or T-Invest refused the request: then `code` is its code, such as `30003`, and `text` its text, if it gave one |
| `502` | T-Invest does not accept the token, or its answer cannot be the schedule (nothing is saved): it tells no day of the venue, misses a day it must tell (a named day; without a period today, tomorrow or a day before one it told), names no main session on any of five weekdays or more it told, or on fewer of a venue with no main session stored in the 14 days before, holds a broken day (no date, a session without bounds or of no length, a closing auction that ends before the trading, a session on another day of Moscow, a day named twice), or T-Invest failed in a way a retry does not mend (`UNIMPLEMENTED`, `DATA_LOSS`) |
| `503` | T-Invest is unavailable, failed for now (`UNKNOWN`, `CANCELLED` by the server among them) or holds the requests (`Retry-After`) |

`GET api/trading-schedule/tinvest/calendar-check?instrumentId=&from=&to=` checks the calendar of the settings against the stored minute
candles of an instrument (a liquid share, such as `SBER`) on the past days of the period it knows, at most 366: `sessionWithoutCandles`
are the days it gives a main session and no candle opens in the continuous trading, `candlesWithoutSession` the days it gives none and
candles open in the hours of its period (with their number; a weekend session of MOEX shows here and is not a main session), `notCovered`
the days storage does not hold all the minutes of. It only reads storage and loads nothing; an instrument the catalog does not have is a
`404`.

```bash
curl -s 'http://localhost:5236/api/trading-schedule/tinvest/calendar-check?instrumentId=e6123145-9665-43e0-8413-cd61b8aa9b13&from=2026-01-01&to=2026-11-27'
```

```json
{ "sessionWithoutCandles": [], "candlesWithoutSession": [], "notCovered": [] }
```

Every read logs the venue and the types of the intervals of each day, and the background read how many listed shares are on the venue
and on others. The background warns of the days ahead T-Invest did not tell yet, of stored main sessions it kept, and of weekdays it
saved without a main session when too few came to tell holidays from intervals of other types.

## Order book

The service collects the order books of the perpetual contracts of Bybit quoted in USDT that the catalog lists: a subscription to
`orderbook.{Depth}.{symbol}` of each, 100 topics a connection, and the book of each in memory, from its snapshot and the changes after
it. A book is collected from its snapshot on, while its connection lives; after a break or when it is found crossed, it waits for a
new snapshot. Once a second, at a whole second of UTC, every collected book is sampled, and the samples give:

- the minutes of the book, `order_book_minutes`: the number of samples, and the mean spread, slippage of a market buy and sell of
  1000 USDT, reach of a side the book does not show whole, and depth of each side 0.25, 0.5, 1, 2 and 5 % from the mid; kept for good,
  as the candles;
- the walls, `order_book_walls`: a level worth at least `WallShare` of the median value of the visible book over the hour, on every
  sample for `WallMinSeconds`, with what was placed, remains, was filled by trades against it and cancelled; the ones that stood
  `WallKeepSeconds` are stored, for 90 days, and the open ones go on after a restart;
- the map, columns of the mean value of the levels in rows of 0.1 % of the price within 10 % of the mid: `order_book_map_5m` of five
  minutes, kept 10 days, `order_book_map_mid` of 15 minutes, an hour and four hours, kept 90 days, and `order_book_map_1d` of a day,
  kept 730 days. The longer columns are built from the ones of five minutes when their period ends.

The book of a spot pair is not collected: it is a snapshot of 1000 levels a side asked of Bybit when it is read, which serves five
seconds.

### Reads

```bash
curl -s 'http://localhost:5236/api/instruments/<id>/order-book'
curl -s 'http://localhost:5236/api/instruments/<id>/order-book/minutes?from=2026-12-11T10:00:00Z&to=2026-12-11T11:00:00Z'
curl -s 'http://localhost:5236/api/instruments/<id>/order-book/minutes?from=2026-12-11T00:00:00Z&to=2026-12-12T00:00:00Z&interval=1h'
curl -s 'http://localhost:5236/api/instruments/<id>/order-book/walls?from=2026-12-11T00:00:00Z&to=2026-12-12T00:00:00Z&minTurnover=1000000'
curl -s 'http://localhost:5236/api/instruments/<id>/order-book/map?interval=5m&from=2026-12-11T10:00:00Z&to=2026-12-11T11:00:00Z'
```

- `order-book` is the book now: for a contract, its last sample with the threshold of a wall and the walls that stand, from memory;
  for a spot pair, the snapshot of Bybit (`502` when Bybit did not give it). A book that is not collected, and any other instrument,
  answer with `time` and the values `null`.
- `minutes` gives the minutes of `[from, to)`, at most 1000 an answer and `continueFrom` for the rest; with `interval` (5m, 15m, 1h,
  4h, 1d) each row is an interval, its values the means of its minutes weighted by their samples.
- `walls` gives the walls that stood in `[from, to)` from the latest start back, at most 1000 an answer; `next` goes in `cursor` for
  the rest. `minTurnover` (placed size times price) and `minSeconds` leave out the small and the short ones.
- `map` gives the columns of `interval`, which must be given, in `[from, to)`, at most 200 an answer and `continueFrom` for the rest;
  a column has `bids` and `asks` in whole USDT from the rows `bidFrom` and `askFrom` up, and row `n` starts at 1.001 to the power of
  `n` (`step` 0.001).

The exact shapes are in `/openapi/v1.json` of the Development environment.

### Settings

The section `OrderBookStream`:

| Setting | Default | What it is |
|---|---|---|
| `Bybit:Enabled` | `false` | whether the books are collected |
| `Depth` | `1000` | levels a side, `200` or `1000`; a change subscribes to every contract anew |
| `RefreshSeconds` | `60` | how often the catalog and the settings are read again |
| `SaveSeconds` | `5` | how often the minutes, walls and columns are saved |
| `WallShare` | `0.01` | the share of the median value of the visible book a wall is worth |
| `WallMinSeconds` | `60` | how long a level stays worth it to become a wall |
| `WallKeepSeconds` | `300` | how long a wall stands to be stored |
| `MaxWallsPerSide` | `50` | the open walls a side holds at most; a level past them is logged |

The rules of the walls apply to the contracts subscribed to after a change; restart the service, or turn the collection off and on,
for all of them. The image has the collection off. To turn it on on soyo-02, and to turn it off again, which is the rollback:

```bash
ssh 192.168.8.213 'nano ~/profit-fox-market-data/config/market-data.json'
```

```json
{ "OrderBookStream": { "Bybit": { "Enabled": true } } }
```

It takes effect at the next read of the catalog, within `RefreshSeconds`. Turned off, the subscriptions end and the tables stay.

The meter `ProfitFox.OrderBook` pushes `profitfox.bybit.orderbook.messages`, `profitfox.bybit.orderbook.resyncs`,
`profitfox.bybit.orderbook.lag` (seconds from Bybit to the service) and `profitfox.bybit.orderbook.books` (the books collected now).
The lag is a histogram with the bounds 0.025, 0.05, 0.1, 0.15, 0.2, 0.3, 0.5, 0.75, 1, 1.5, 2, 3, 5, 10 and 30 seconds, so
`histogram_quantile(0.99, sum by (le) (rate(profitfox_bybit_orderbook_lag_seconds_bucket[5m])))` gives its p99 within a bucket.
