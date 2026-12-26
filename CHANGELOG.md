# Изменения

Все значимые изменения `ru.vhrgames.sdk` документируются здесь.
Проект следует [Semantic Versioning](https://semver.org/). Как выпускаются версии — [RELEASING.md](RELEASING.md).

## [1.16.0] - 2026-12-26

### Добавлено

- События прохождения уровней, календарь заданий и турниров, A/B-тесты параметров, оценки игроков и обсуждение решений после прохождения.
- История и восстановление сохранений, перенос прогресса по одноразовой ссылке, повторы рекордов и приглашения в лобби.
- Переназначение управления, сенсорные кнопки, поддержка геймпадов, безопасные отступы экрана и пауза при потере фокуса.
- Замеры FPS и загрузки сцен, группировка ошибок, адаптивное качество и панель тестировщика.
- В Unity Editor доступны симулятор платформы, проверка сборок WebGL, запись действий и генератор стартового кода. Учебный пример Studio Lab доступен в Samples.

### Изменено

- В демоверсии Premium можно запросить межстраничный показ через `ShowInterstitialAsync`, если сервер разрешил его через `VhrAccessState.DemoInterstitials`. При полном доступе и для детских аккаунтов показы в Premium отключены.
- Встроенные окна используют IBM Plex Sans для отображения кириллицы в WebGL. Собственный шрифт можно назначить через `VhrUi.Typeface`.

## [1.15.1] - 2026-11-22

Исправления по итогам проверки релея в настоящем браузере (Chrome 158, боевой релей): мосты `.jslib`
SDK исполнялись как есть, игроки — отдельные вкладки. Публичный API не менялся.

### Исправлено
- **Вход в комнату на WebGL был на ~1 с дольше, чем нужно.** Первый `new RTCPeerConnection()` на странице
  занимает главный поток браузера на 0,8–1,0 с, а SDK создавал его сразу после открытия сокета — ответ
  релея на вход ждал эту секунду (замер на проде: первый `ConnectAsync` 1,4–1,7 с, после исправления 0,7 с;
  повторные — 0,43 с). Теперь `RTCPeerConnection` создаётся, только когда релей прислал offer. Если релей
  отвечает, что WebRTC недоступен (нет свободного порта, выключен), он не создаётся вовсе.
- **Сеть пропала без закрытия сокета — игра замирала до 45 с.** Смена сети на телефоне, сон ноутбука,
  роутер: браузер узнаёт о мёртвом соединении через минуты, сокет считается открытым, пинги уходят в
  никуда. Теперь, если на три пинга подряд за 5 с не пришло ни одного кадра, SDK сам закрывает сокет и
  запускает обычное восстановление (`OnReconnecting` → `OnReconnected`; релей отдаёт ту же сессию новому
  сокету). Замер на проде: 45 с → 6,6 с, сессия возобновлена. Не удалось восстановить —
  `OnClosed("timeout")`. Работает на релее v2 при `RelayPingIntervalSeconds > 0`; пока вкладка скрыта и
  кадры не идут, отсчёт не ведётся.
  Сообщения последних секунд перед таким обрывом (и надёжные) могут не дойти — по `OnReconnected`
  пересылайте важное состояние снимком.
- **Умер только DataChannel** (кадры по WebSocket идут, а на пинги по каналу ответа нет 5 с) — транспорт
  возвращается на WebSocket (`OnTransportChanged("ws")`), не дожидаясь, пока канал закроет браузер.
- **Клиент, у которого WebRTC не поднялся, занимал порт на релее.** Теперь SDK сообщает релею, что канал
  не нужен (`webrtc-stop`): по таймауту апгрейда, при закрытии канала и при возврате на WebSocket. Портов
  на релее мало, и раньше несколько игроков из сетей без UDP отключали WebRTC всем остальным. Релей
  без этого исправления сообщение игнорирует.

## [1.15.0] - 2026-11-22

### Добавлено — быстрый онлайн (протокол релея v2)
- **Согласование протокола.** Сразу после открытия сокета `VhrRelay` шлёт `HELLO`; новый релей отвечает
  `WELCOME`, и включается всё ниже. Старый релей `HELLO` игнорирует — клиент работает как в 1.14
  (`VhrRelay.ProtocolVersion == 1`). Спецификация — `back/docs/relay-protocol.md`.
- **Пинг и общие часы:** `Rtt`, `RttLast`, `Jitter` (мс), `PingAsync()`, событие `OnRttUpdated`;
  `ServerTime` (с) / `ServerTimeUs` — время сервера, одинаковое у всех клиентов, не идёт назад.
  Авто-пинг раз в `RelayPingIntervalSeconds` (1 с); при поднятом WebRTC — по DataChannel, ответ — тем путём,
  каким релей шлёт вам игровые данные (с релея 2026-11 — WebSocket: так быстрее на стороне сервера).
- **Явные каналы** `VhrChannel`: `Send(bytes, VhrChannel.Reliable)` — всегда WebSocket, доставка и порядок;
  `Unreliable` — DataChannel, если поднят (на отстающем получателе релей выбрасывает старые);
  `Auto` — прежнее поведение `Send(bytes)`. То же для `SendTo`.
- **Пачки за кадр:** все отправки кадра уходят одним сообщением в конце кадра (DataChannel — до 1150 байт,
  один UDP-пакет). Отправки вне кадра (WebGL-обработчик `OnData` между кадрами, `FixedUpdate`) уходят сразу,
  без ожидания следующего кадра. `Flush()` — сразу; выключить — `RelayBatchSends = false`.
- **Хост комнаты:** `HostId`, `IsHost`, `OnHostChanged` — релей назначает нового хоста, когда старый ушёл;
  `GetPeers()` — текущий состав.
- **Восстановление после обрыва:** `OnReconnecting`, `OnReconnected(bool resumed)`, `IsReconnecting`.
  Успели за `RelayReconnectWindowSeconds` (10 с) — тот же `SelfId`, изменения состава приходят как
  `OnPeerJoined`/`OnPeerLeft`; не успели — новая сессия в той же комнате (обычный `OnJoined`). Не
  переподключается после `CloseAsync`/`Dispose` и отказа релея. Выключить — `RelayAutoReconnect = false`.
- **Сетевая статистика** `Stats` (`VhrRelayStats`): байты и сообщения в секунду, всего байт, RTT, джиттер,
  потери пингов, транспорт, версия протокола, регион, число восстановлений.
- **`VhrNetInterpolator<T>`** — буфер снапшотов с интерполяцией и адаптивной задержкой (jitter buffer),
  принимает снапшоты не по порядку, экстраполяция с пределом.
- **`VhrDelta`** — дельта-сжатие снапшота к базе (XOR + свёртка неизменных участков), `Encode`/`Decode`/`TryDecode`.
- **`VhrServerHost.serverFrameRate`** (60) и `VhrServerHost.ApplyServerFrameRate(fps)`: серверная сборка
  больше не крутит цикл без паузы на 100% CPU (под лимитом CPU контейнера это давало рывки задержки).
  Применяется, только если игра не задала `Application.targetFrameRate` сама.
- Опции `VhrSdkOptions`: `RelayProtocolV2`, `RelayPingIntervalSeconds`, `RelayAutoReconnect`,
  `RelayReconnectWindowSeconds`, `RelayBatchSends`, `WebRtcTimeoutSeconds`.

### Изменено
- **WebRTC-апгрейд (WebGL) быстрее и не тормозит вход:** начинается вместе со входом в комнату, а не после
  него, и идёт в фоне — `ConnectAsync` больше не ждёт до 5 с. Транспорт переключается, когда канал открылся
  (`OnTransportChanged`). Ожидание — `WebRtcTimeoutSeconds` (4 с), прерывается сразу, если релей сообщил,
  что WebRTC недоступен. Если канал закрылся позже — трафик сам возвращается на WebSocket.
- `Send(bytes)` по WebSocket на релее v2 явно помечается надёжным — смысл тот же, что раньше.
- Лобби (`VhrSdk.Lobby`): при восстановлении связи с новой сессией ожидавшее лобби считается потерянным —
  `OnClosed("connection_lost")`; при возобновлённой сессии лобби сохраняется.

### Совместимость
- Публичный API только расширен. Игры на 1.5–1.14 работают с новым релеем как раньше.
- SDK 1.15 со старым релеем: `ProtocolVersion == 1`, `Rtt == 0`, `HasServerTime == false` (`ServerTime` —
  локальные часы), `HostId == 0`, пачек и восстановления нет, `PingAsync` бросает `relay_unsupported`.
- Вести себя ровно как 1.14: `RelayProtocolV2 = false`.

## [1.14.0] - 2026-10-28

### Добавлено — ИИ-ассистенты (MCP)
- **Окно «VHR → ИИ-ассистент (MCP)»** (только Editor) подключает ИИ-ассистента в Claude Code, Cursor или VS Code
  к MCP платформы VHR. Ассистент читает документацию SDK и правила платформы, видит ваши игры, ведёт ачивки,
  товары и лидерборды, смотрит статистику и выкладывает обновления сборки на обычную модерацию.
- **Кнопка «Создать файлы»** пишет в корень Unity-проекта конфиги отмеченных клиентов:
  - Claude Code — `.mcp.json` (`mcpServers`, `"type": "http"`);
  - Cursor — `.cursor/mcp.json` (`mcpServers`, только `url` и `headers`);
  - VS Code (Copilot) — `.vscode/mcp.json` (`servers`, `"type": "http"`).
- **Два сервера в каждом файле:**
  - `vhr` — `https://api.vhrweb.ru/mcp`, заголовок `Authorization: Bearer` из переменной окружения
    `VHR_MCP_TOKEN`: `${VHR_MCP_TOKEN}` у Claude Code, `${env:VHR_MCP_TOKEN}` у Cursor и VS Code;
  - `vhr-docs` — `https://api.vhrweb.ru/mcp/docs`, публичная документация без заголовка.
- **Секреты в файлы не пишутся никогда**, только ссылка на переменную. Файлы можно коммитить: каждый участник
  команды задаёт свою `VHR_MCP_TOKEN`. Личный токен создаётся в кабинете — `https://vhrgames.ru/dev/mcp`.
- **Аккуратный мерж с существующими файлами:**
  - правки точечные: чужие серверы, `inputs`, комментарии JSONC, отступы, переводы строк и BOM сохраняются;
  - записи `vhr` и `vhr-docs` добавляются или заменяются, только если отличаются; повторный запуск файл не трогает;
  - некорректный JSON не теряется: сначала копия `<файл>.vhr-backup-ГГГГММДД-ЧЧММСС`, затем файл создаётся заново.
- **Окно показывает:**
  - состояние каждого файла;
  - задана ли `VHR_MCP_TOKEN` — только префикс `vhr_pat_ab12…`, сам токен не показывается;
  - предупреждение, если в файле нашёлся токен в открытом виде.
- **Подсказки в окне:**
  - как задать переменную в Windows (PowerShell, cmd) и macOS/Linux (zsh, bash);
  - команды `claude mcp add` для подключения без файлов.
- **Кнопка «Добавить в .gitignore»** доступна, если у проекта есть `.gitignore` (в корне проекта или репозитория
  выше). Она добавляет пути файлов и маску бэкапов; повторный запуск строк не дублирует.

### Совместимость
- Изменения только в Editor-сборке. Runtime, API для игры и сборки игр не менялись, пересобирать игры не нужно.

## [1.13.0] - 2026-10-27

### Добавлено — премиум-игры (`VhrSdk.Access`)
- **`IVhrAccess`** (`VhrSdk.Access`, внедрение через `VhrSdkLifetimeScope`; один общий экземпляр) — доступ игрока
  к игре: обычная или премиум, полный доступ, демо или нет доступа. Премиум-статус ставит только администратор
  платформы (заявка — в кабинете разработчика); пока его нет, игра обычная. **Одна сборка работает в обоих
  режимах**, пересобирать игру после одобрения не нужно.
- **`GetAsync(ct)` → `VhrAccessState`** — с сервера (`GET {GamesBaseUrl}/api/Games/{id}/access` игровым токеном).
  Если сервер недоступен или ещё без премиум-игр, SDK берёт ответ страницы платформы (`vhr:access:get`), claims
  игрового токена (`gtp`/`acc`/`asrc`) или последнее известное состояние. Если не известно ничего, игра
  считается обычной с полным доступом, как до 1.13. `403 premium_required` с телом состояния — это ответ «нет
  доступа». Метод не бросает, параллельные вызовы делают один запрос.
- **`Current`** — последнее известное состояние без запроса (никогда не `null`; источник — `Origin`).
- **`event AccessChanged`** — доступ изменился без перезапуска игры: страница платформы прислала
  `vhr:access:changed` (покупка в игре или на сайте, подписка Premium, одобрение родителя, решение
  администратора). Событие приходит сразу, затем SDK перечитывает сервер: источник правды — сервер, устаревший
  ответ отбрасывается. Первая загрузка события не вызывает, одно и то же состояние дважды не присылается.
- **`OpenPurchaseAsync(ct)` → `VhrAccessPurchaseResult { Status, State, IsFull, IsTest, ErrorCode, Message }`** —
  окно платформы «Купить за N монет» / «Оформить Premium» / для ребёнка «Попросить у родителя». Итог
  `VhrAccessPurchaseStatus`: `Purchased`, `Subscribed`, `Requested`, `Cancelled` или `Unavailable` (`not_premium`,
  `already_full`, `not_hosted`, `host_unsupported`, `busy`, `host_timeout`…). Отмена `ct` прекращает только
  ожидание: если игрок всё же купит, придёт `AccessChanged`.
- **`VhrAccessState`**: `GameType` (`Regular`/`Premium`), `Access` (`Full`/`Demo`/`None`), `Source`
  (`Free`/`Purchase`/`Subscription`/`Grandfather`/`Demo`/`None`), `PriceCoins` (`int?`), `InSubscription`,
  `HasDemo`, `IsPremium`, `IsFull`, `IsDemo`, `CanPurchase`, `Origin` (`Server`/`Host`/`Token`/`Simulation`/`Default`),
  `SameAs`, `Clone`, `Regular()`.
- **Протокол с сайтом** (аддитивно): `vhr:access:get` → `vhr:access:state`; `vhr:access:changed`;
  `vhr:access:purchase` → `vhr:access:purchase-result`. Новый плагин `Runtime/Plugins/WebGL/VhrAccessBridge.jslib`:
  ответы только от `window.parent` с origin платформы, ровно один ответ на запрос (таймаут `get` — 3 с, окна
  покупки — 15 мин) и сторож C# по реальному времени.
- **Editor:** окно «VHR → Тестирование в Editor» → «Премиум-игра: доступ игрока» — Regular / Premium Full /
  Premium Demo / Premium None, цена, «входит в подписку». Кнопки «Симулировать покупку» и «Симулировать подписку
  Premium» присылают `AccessChanged` в запущенную игру. `OpenPurchaseAsync` в Editor показывает диалог-имитацию
  окна платформы. «Проверить все API» — строка «Доступ к игре (премиум)».

### Изменено
- **Реклама в премиум-игре не показывается никогда** — ни в полном доступе, ни в демо. `VhrSdk.Ads.IsSupported =
  false`, а `ShowInterstitialAsync`/`ShowRewardedAsync` сразу возвращают `Unavailable` (`Reason = "premium_game"`)
  без запроса к сайту и без `OnAdOpened`. В обычной игре реклама работает как раньше.
- **Товары каталога продаются только при полном доступе.** В демо-версии премиум-игры `Economy.PurchaseAsync`
  сразу, без запроса, возвращает `Forbidden` с кодом `demo_access` (сервер тоже откажет). Отказ сервера
  (`403 premium_required` от моста) даёт тот же статус и код `demo_access`, а
  `IsPurchaseAvailable` становится `false`. В обычной игре и при полном доступе ничего не меняется.
- Разбор игрового токена читает claims доступа `gtp`, `acc`, `asrc` — только как подсказку до ответа сервера.

### Совместимость
- Старые сборки (SDK < 1.13.0) в премиум-игре работают с полным доступом, а без доступа не запускаются. Про демо
  они не знают: демо-ограничения делает только сборка с SDK 1.13.0+.

## [1.12.0] - 2026-10-25

### Добавлено — несколько таблиц лидеров на игру (`VhrSdk.Leaderboard`)
- **Таблицы по режимам, code-first:** `SubmitAsync(board, score)` пишет счёт в таблицу с id `board`
  (`a-z0-9_-`, до 32 символов, регистр не важен); нет такой таблицы — сервер создаёт её сам при первой
  отправке, заводить в кабинете не нужно. `SubmitAsync(score)` — основная таблица `"default"`. До 50 таблиц
  на игру. Счёт — `long` в пределах ±(2^53−1), сервер хранит лучший результат игрока за всё время, день,
  неделю и месяц.
- **`VhrBoardOptions { Title, Sort, Format }`** — `SubmitAsync(board, score, options)`: название,
  направление (`VhrBoardSort.HigherIsBetter` / `LowerIsBetter` — «меньше — лучше» для времени и ходов) и
  формат (`VhrScoreFormat.Number` / `Time` — миллисекунды). Применяются только при создании таблицы, дальше
  ими управляет кабинет разработчика (игра → «Таблицы лидеров»).
- **`VhrScoreResult { accepted, improved, best, rank, board }`** — новый ли это рекорд, лучший результат и
  место игрока за всё время.
- **`GetTopAsync(board, period, limit)` → `VhrBoardPage`**: топ за `AllTime`/`Daily`/`Weekly`/`Monthly` (до 100
  строк), место и результат текущего игрока `me` (даже вне топа; `null` — результата нет) и `total`. Строки
  `VhrBoardEntry { rank, userId, name, score, formatted, isCurrentUser }`: ники SDK получает сам одним
  запросом через `IVhrProfile.ResolveNamesAsync` (скрытый профиль или ошибка резолва — «Игрок», страница не
  падает), счёт уже отформатирован по таблице. Таблицы ещё нет — пустая страница, а не ошибка.
- **`GetBoardsAsync()` → `VhrBoardInfo[]`** — таблицы игры в порядке вкладок: `id`, `title`, `sort`,
  `format`, `suffix`, `isPrimary`, `hidden`.
- **`VhrScoreFormatter`** — счёт как на сайте: «12 345 очков», «1:02.345», «1:02:03.004»
  (`Format`, `FormatNumber`, `FormatTime`; `VhrBoardInfo.FormatScore`).
- Окно «VHR → Тестирование в Editor» → «Проверить все API»: строка «Таблицы лидеров игры»
  (`GET Leaderboard/games/{id}/boards`). В Live-песочнице таблицы, созданные тестовым игроком, сразу видны в
  кабинете; его результаты в публичных таблицах скрыты.

### Добавлено — данные игрока не теряются при обрыве связи (`VhrSdk.Connection`)
- **Надёжная очередь отложенных операций.** Рекорды, достижения, турнирный счёт и завершение игровой
  сессии при временной ошибке (нет сети, таймаут, 5xx, 408, 429, истёкший токен) больше не бросают
  исключение, а встают в очередь в файле `persistentDataPath/vhr-sdk/outbox-{gameId}.json` (на WebGL —
  IndexedDB): она переживает закрытие вкладки и перезапуск игры. Отправка — при старте SDK (как только есть
  токен игрока), сразу после постановки, после любого успешного запроса, по событиям `online` и возврату во
  вкладку, по таймеру с паузой 2 → 4 → … → 60 с (+ джиттер); `429` — через `Retry-After`, `401` — после
  свежего токена. Только операции текущего игрока (`sub` токена); схлопывание (ачивка — одна, рекорд —
  лучший и худший по таблице, турнир — максимум); до 300 операций, TTL 14 дней. Окончательный отказ
  сервера (прочие 4xx) — выброс с событием `OnDropped` и предупреждением. Запись файла атомарная
  (`*.tmp` + замена), битый файл — пустая очередь и копия `.bad`.
- **`IVhrConnection`** (`VhrSdk.Connection`, внедрение через `VhrSdkLifetimeScope`; один общий экземпляр):
  `IsOnline` + `OnlineChanged` (последний запрос SDK получил ответ / браузер не офлайн), `PendingCount` +
  `PendingChanged`, `FlushAsync()` (до 30 с), `OnDropped(VhrDroppedOperation)` (`Kind`, `Target`, `Value`,
  `Reason`, `HttpStatus`, `Message`, `QueuedAtUtc`).
- **`Achievements.UnlockAsync(slug)` → `VhrUnlockResult { unlocked, queued, code, achievement }`** — SDK
  наконец выдаёт ачивки сам (`POST /api/Achievements/unlock`, код `game.{gameId}.{slug}` строится как на
  сервере; принимает и полный код, например из `VhrCatalogIds`). Подтверждённые коды запоминаются на запуск.
- **`Tournaments.SubmitAsync(id, score)` → `VhrTournamentScoreResult { accepted, queued, bestScore,
  tournamentId }`**; старый `SubmitScoreAsync` (возвращает `long`) работает через него.
- **`VhrScoreResult.queued`** — счёт в очереди (`accepted = false`; `improved`/`best`/`rank` неизвестны).
- **Сохранения «сначала локально».** `QueueSave`/`SaveAsync` сразу кладут данные слота на устройство
  (`vhr-sdk/saves/{gameId}/{userId}/slot_{slot}.pending.json`; на диск — не чаще раза в секунду на слот и
  синхронно при скрытии страницы, потере фокуса, выходе), после подтверждения сервером файл удаляется, а
  локальная копия облачной версии (`slot_{slot}.cache.json`) обновляется. При старте неотправленное текущего
  игрока поднимается и догружается циклом автосохранения. `LoadAsync`: есть неотправленное —
  `VhrSaveLoadResult.FromPending`, нет связи — `FromCache` (новые свойства). `409` после обрыва связи с
  нашими же данными на сервере (запрос дошёл, ответ потерялся) считается успехом. Гость и Editor Simulation
  локальных файлов не пишут.
- **WebGL:** новый `VhrStorageBridge.jslib` — `FS.syncfs` после записей (одна синхронизация на серию через
  ~1 с) и сразу при скрытии/закрытии страницы; `VhrLifecycleBridge.jslib` сообщает ещё о возврате во
  вкладку и `online`/`offline` браузера.

### Изменено
- `VhrLeaderboardService` получает `IVhrProfile` (новый конструктор `(api, options, log, profile)`; прежний
  `(api, options, log)` сохранён и создаёт свой профиль). `VhrSdk` создаёт `Profile` до `Leaderboard`,
  `VhrSdkLifetimeScope` регистрирует лидерборд фабрикой с общим `IVhrProfile`.
- `SubmitScoreAsync(gameId, score)` шлёт тот же `POST /api/Leaderboard/score` с `board: "default"`.
- Временные ошибки сети/сервера в `Leaderboard.SubmitAsync`/`SubmitScoreAsync`, `Tournaments.SubmitScoreAsync`
  и `GameSessions.EndAsync` больше не исключение — операция в очереди (окончательные 4xx и отмена `ct` — как
  раньше). `Tournaments.SubmitScoreAsync` в этом случае возвращает присланный счёт и теперь проверяет id
  турнира (GUID) и счёт (0…10^12) до запроса (`bad_request`).
- `Saves.LoadAsync` при неотправленных данных слота возвращает их (раньше — облачную версию, старее
  автосохранения); `SaveAsync` при временной ошибке оставляет данные в очереди автосохранения; автосохранение
  повторяет сразу при возвращении сети, во вкладку или фокуса.
- `IVhrAchievements` (`UnlockAsync`) и `IVhrTournaments` (`SubmitAsync`) получили методы — собственные
  реализации этих интерфейсов (моки) нужно дополнить.

### Устарело
- `IVhrLeaderboard.GetForGameAsync(gameId, limit)` → `GetTopAsync(board, period, limit)`.
- `IVhrLeaderboard.SubmitScoreAsync(gameId, score)` → `SubmitAsync(score)` / `SubmitAsync(board, score)`.
  Оба работают как прежде (основная таблица), помечены `[Obsolete]` и будут удалены не раньше 2.0.
  `GetGlobalAsync` (общий рейтинг платформы) не изменился.

### Документация
- README: раздел «Таблицы лидеров» — несколько режимов, время «меньше — лучше», место игрока, ошибки,
  миграция. `Documentation~/index.md`: справочник 6.2 (эндпоинты, разбор ответов, ники, формат), траблшутинг.
- README: раздел «Работа без связи» — что гарантируется и что нет (покупки и экономика — только онлайн;
  дневные/недельные таблицы считают отложенный счёт по времени доставки), пример индикатора
  `VhrSdk.Connection.OnlineChanged`; выдача ачивок в «Каталоге игры». `Documentation~/index.md`: 6.9
  (классификация ответов, формат файла очереди, WebGL и IndexedDB), «сначала локально» в 6.8, траблшутинг.

## [1.11.0] - 2026-10-25

### Добавлено — облачные сохранения (`VhrSdk.Saves`)
- **`IVhrSaves`** (`VhrSdk.Saves`, внедрение через `VhrSdkLifetimeScope`; один общий экземпляр):
  прогресс игрока на сервере VHR (`{BridgeBaseUrl}/api/saves`, игровой токен) — переживает очистку
  браузера, переносится между устройствами. `LoadAsync` / `LoadJsonAsync<T>`, `SaveAsync` /
  `SaveJsonAsync<T>` с `expectedVersion` (`null` — перезаписать, `0` — только создать, `N` — только
  поверх версии `N`), `DeleteAsync`, `ListAsync`. Итоги — `VhrSaveLoadResult` / `VhrSaveWriteResult`,
  причины — `VhrSaveError` (`NotFound`, `Conflict`, `QuotaExceeded`, `SlotTooLarge`, `SlotsLimit`,
  `RateLimited`, `NotAuthenticated`, `Disabled`, `Network`, `BadSlot`, `Unknown`).
- **Автосохранение** `QueueSave` / `QueueSaveJson<T>` + `FlushAsync`: последнее состояние слота уходит
  в фоне не чаще раза в `VhrSdkOptions.SavesMinIntervalSeconds` (по умолчанию 10 с, минимум 5; поле
  есть и в инспекторе `VhrSdkLifetimeScope`), все автосохранения — не больше 10 записей в минуту
  (лимит сервера — 12). Отправка сразу при потере фокуса, скрытии/закрытии вкладки (новый
  `VhrLifecycleBridge.jslib`: `visibilitychange`, `pagehide`) и выходе; после `429` — повтор через
  `Retry-After`, при обрыве связи — с паузой до 60 с. Запись идёт с проверкой версии загруженного
  слота: чужая запись с другого устройства/вкладки → событие `OnConflict(slot, serverVersion)`, облако
  вслепую не перезаписывается. Итог каждой отправки — `OnAutoSaveResult`.
- Лимиты платформы: слот ≤ 256 КБ после сжатия и ≤ 1 МБ до сжатия, ≤ 10 слотов, 12 записей и 60 чтений
  в минуту; квота игры — 50 МБ бесплатно, сверх — пакеты, которые оплачивает разработчик в кабинете.
- **Unity Editor:** в режиме Simulation — локальное хранилище `Library/VhrSdk/SimSaves` с теми же
  лимитами, версиями и конфликтами; в Live — настоящий сервер с песочным ключом. Окно
  «VHR → Тестирование в Editor»: «Проверить все API» прогоняет цикл сохранений (запись → чтение →
  версия → конфликт `409` → удаление → `404`) на тестовом слоте `vhr_sdk_selftest`; блок с объёмом
  и очисткой локальных сохранений Simulation.

### Добавлено — транспорт
- `VhrHttpResponse.RetryAfter` (заголовок `Retry-After` ответов с ошибкой, `UnityWebRequestHttp`
  его заполняет) и `VhrSdkException.RetryAfterSeconds`. Старый конструктор `VhrHttpResponse` сохранён —
  свои реализации `IVhrHttp` компилируются без изменений.

### Документация
- README и `Documentation~/index.md`: раздел про облачные сохранения — API, пример загрузки при старте
  и автосохранения, лимиты и платная квота, ошибки, рекомендации, траблшутинг.

## [1.10.1] - 2026-10-23

### Исправлено — WebGL: зависания и таймауты
- **Релей с WebRTC-апгрейдом (`PreferWebRtc = true`, по умолчанию) больше не виснет на WebGL.**
  `WebGLWebRtc.StartAsync` ждал открытия канала с `ConfigureAwait(false)`: на WebGL нет тредпула, и
  продолжение не выполнялось никогда (тот же корень, что в 1.7.6), — `VhrRelay.ConnectAsync` не
  возвращался после `JOINED`, лобби висело на «Создание лобби…». Делегаты JS-колбэков WebRTC теперь
  в статических полях (как у WebSocket с 1.7.5).
- **Жёсткие таймауты теперь работают и на WebGL.** `CancelAfter` / `CancellationTokenSource(TimeSpan)`
  требуют таймерного потока, которого на WebGL нет, — таймауты connect релея (10 с), ответа лобби (15 с)
  и открытия WebRTC (5 с) там не срабатывали. Новый внутренний `VhrAsync` считает время по кадрам и
  `Time.realtimeSinceStartup`. `VhrRelay.JoinRoomRawAsync` (вход в комнату матча) получил таймаут 10 с —
  раньше ждал `0x81` бесконечно. `UnityWebRequestHttp` — страховочный дедлайн `timeout + 5 с`.
- **Пауза игры (`Time.timeScale = 0`) больше не подвешивает запросы.** Ожидание свежего игрового
  токена (перед запросом и после `401`), токен для лобби и репорты `VhrServerHost` шли через
  `Awaitable.WaitForSecondsAsync` (масштабируемое время) — магазин в меню паузы или при `AdsAutoPause`
  висел до снятия паузы. Теперь — реальное время.

### Исправлено — релей и лобби
- `VhrRelay.ConnectAsync` при повторном вызове (реконнект, смена комнаты) закрывает и отцепляет
  прежний сокет: раньше его поздний `onclose` обнулял `SelfId` и ронял ожидания нового соединения.
- `QuickMatchAsync`: таймаут ожидания матча учитывает `waitSec` (с ботами — `waitSec + 30 с`, без ботов —
  5 мин) вместо общих 15 с; при таймауте или отмене `ct` SDK выходит из очереди (`op: cancel`).
  `StartAsync` ждёт `ev:start` до 30 с (после обратного отсчёта).
- Отмена старого `CancellationToken` больше не отменяет следующее ожидание лобби/входа в комнату
  (регистрации ссылались на поле, а не на свой `TaskCompletionSource`, и не снимались).
- `VhrSdk.InitializeAsync`: параллельные вызовы ждут одну инициализацию, а не собирают второй граф
  сервисов поверх первого.

### Безопасность
- `VhrSdkBridge.jslib`: токен `vhr:sdk:token` принимается только от `window.parent` (как ответы рекламы
  и экономики), а не от любого окна разрешённого домена.
- Установщик и окно обновления: данные `GET /api/Sdk/versions` проверяются строже. `gitUrl` — только
  репозитории `https://github.com/Merchelago/….git` (иначе встроенный адрес); скоупы реестров — без
  односегментных и перекрывающих `com.unity.*` / `ru.vhrgames.*` (сторонний реестр не может подменить
  пакеты Unity или SDK); `packageName` — только `ru.vhrgames.*`; версии — строгий SemVer 2.0 (в
  пре-релизе/метаданных только `[0-9A-Za-z-.]`, в git-тег не попадут `#`, `?`, пробелы, кавычки).
- «Каталог игры» → «Сгенерировать C#-константы»: управляющие символы и разделители строк U+0085/U+2028/
  U+2029 из названий и id товаров экранируются — название не может «выйти» из `///`-комментария в код.

### Документация
- README и `Documentation~/index.md`: раздел `IVhrLeaderboard` приведён к реальному API
  (`GetGlobalAsync`, `GetForGameAsync`, `SubmitScoreAsync`).

### CI
- `release.yml`: actions закреплены по SHA и переведены на Node 24 (`actions/checkout` v7.0.1,
  `actions/setup-node` v7.1.0; Node 20 на раннерах GitHub снят с поддержки), раннер `ubuntu-24.04`,
  `persist-credentials: false` — релиз создаётся через `gh` с `GH_TOKEN`, git-доступ шагам не нужен.

## [1.10.0] - 2026-10-06

### Добавлено — установка в один шаг
- **Установщик одним файлом** `Installer~/VhrSdkInstaller.cs` (он же на сайте:
  `https://vhrgames.ru/downloads/VhrSdkInstaller.cs`). Положите его в `Assets/Editor/` — он узнает у
  сервера последнюю версию (нет связи — ставит встроенную), добавит в `Packages/manifest.json`
  недостающие реестры **OpenUPM** (`com.cysharp`, `jp.hadashikick`) и **UnityNuGet** (`org.nuget`) и
  зависимости `ru.vhrgames.sdk` (git, `#v<версия>`), R3, VContainer и ядро R3; найдёт копии ядра R3 из
  NuGetForUnity / `Assets/Plugins` и предложит удалить их (вместе с записями в `packages.config`);
  разрешит пакеты, покажет итог и удалит сам себя. Чужие записи, порядок и форматирование
  `manifest.json` сохраняются, копия прежнего файла — в `Library/VhrSdkInstaller/`. Повторный запуск
  ничего не дублирует (меню `VHR → Установить SDK`). Зависимостей от SDK, R3 и VContainer у файла нет.

### Изменено — ядро R3 теперь ставится через UPM, без NuGetForUnity
- Новая зависимость пакета **`org.nuget.r3` 1.2.9** (реестр UnityNuGet,
  `https://unitynuget-registry.openupm.com`). Она сама подтягивает `org.nuget.microsoft.bcl.timeprovider`
  8.0.0, `org.nuget.microsoft.bcl.asyncinterfaces` 6.0.0, `org.nuget.system.threading.channels` 8.0.0,
  `org.nuget.system.componentmodel.annotations` 5.0.0, `org.nuget.system.runtime.compilerservices.unsafe`
  6.0.0 и др. — ровно те DLL, которых ждёт `R3.Unity` (`com.cysharp.r3`). Нужны оба реестра в
  `manifest.json` проекта (установщик добавит их сам).
- ⚠️ **Если R3 стоял через NuGetForUnity или в `Assets/Plugins`** — эти копии нужно убрать, иначе
  «Multiple precompiled assemblies with the same name R3.dll». Проще всего — запустить установщик.

### Добавлено — обновление в один клик
- **Окно `VHR → Обновление SDK`**: установленная версия и источник (git / реестр / embedded / local),
  последняя и минимальная поддерживаемая версии, «Что нового» (из CHANGELOG), устаревшие API, которые
  встречаются в `Assets/**/*.cs` (с переходом к строке), состояние зависимостей и реестров. Кнопка
  **«Обновить до X»**: добавляет недостающие реестры, поднимает прибитые в `manifest.json` зависимости и
  переключает SDK на новый тег — одним запросом `Client.AddAndRemove` (одна перезагрузка домена,
  атомарно). Итог сообщает уже новая версия SDK после перекомпиляции. Для embedded/local — инструкция.
- **Автопроверка при запуске редактора**: не чаще раза в сутки, асинхронно. Вышла новая версия — одно
  предупреждение в консоль (для каждой версии один раз). Версия ниже `minSupported` — ошибка в консоль и
  диалог «Загрузка игры на платформу будет отклонена — обновить сейчас?».
- **Проверка при WebGL-сборке** (`VhrSdkVersionBuildGuard`): SDK ниже `minSupported` — сборка
  останавливается с подсказкой «VHR → Обновление SDK» (платформа всё равно отклонила бы загрузку,
  `sdk_outdated`); ниже последней — предупреждение. Офлайн — не мешает.
- Источник данных — `GET https://api.vhrweb.ru/games/api/Sdk/versions` (анонимно); ответ кэшируется в
  `EditorPrefs`. Сервер недоступен — работа и сборка продолжаются без проверок и без спама в консоль.
- В окне `VHR → Тестирование в Editor` — версия SDK и кнопка «Обновление SDK…».

### Выпуск версий
- `.github/workflows/release.yml`: на push тега `v*` — проверка (`.github/scripts/check-release.mjs`:
  версия в `package.json` и `VhrSdk.SdkVersion` = тег, раздел в CHANGELOG, `.meta` у каждого файла и
  папки, уникальные GUID, совпадение ядра установщика с Editor-копией) и GitHub Release с текстом
  раздела CHANGELOG. Правила SemVer и устаревания — `RELEASING.md`.

## [1.9.0] - 2026-10-04

### Изменено — покупки только через платформу, с подтверждением игроком (BREAKING по поведению)
Правило платформы: **игроки пополняют счёт только на платформе, а в играх только тратят** — на
товары каталога игры и только с подтверждением в окне платформы. 1 монета = 1 рубль.
- **`PurchaseAsync` — полный цикл «намерение → подтверждение → итог»**: `POST /api/purchase` →
  `202 { status:"confirmation_required", intentId, itemId, title, quantity, price, expiresAt }` (или
  сразу `{ status:"completed", purchaseId, balance }` для идемпотентного повтора) → на vhrgames.ru SDK
  шлёт хосту `postMessage { type:'vhr:purchase:confirm', intentId, requestId }` и ждёт
  `{ type:'vhr:purchase:result', requestId, intentId, status, balance?, purchaseId? }` до 3 минут
  (намерение живёт 120 с; без ответа → `Expired`). Ответы принимаются только от `window.parent` с
  origin платформы; `requestId`/`intentId` сверяются.
- **Новый результат `VhrPurchaseResult`** со статусом `VhrPurchaseStatus`:
  `Completed | Cancelled | InsufficientFunds | Expired | Error | SdkUpdateRequired | Forbidden`,
  плюс `PurchaseId`, `Balance`/`HasBalance`, `Title`, `Price`, `IntentId`, `ErrorCode`, `Message`,
  `IdempotentReplay`, `IsTest`. Обратная совместимость: члены `success`/`balance`/`idempotentReplay`/
  `message` ([Obsolete]) и неявное приведение к `VhrEconomyResult` — код 1.8 компилируется.
- Ошибки моста маппятся в статусы: `426 sdk_update_required` → `SdkUpdateRequired`;
  `403 game_token_forbidden | game_mismatch | parental_block` и `429 daily_limit` → `Forbidden`
  (код в `ErrorCode`); `409 insufficient_funds` → `InsufficientFunds`. `PurchaseAsync` не бросает
  исключений (кроме отмены `ct`); одна покупка за раз (иначе `Error`/`busy`).
- **Колбэк-перегрузка** `Purchase(itemId, quantity, Action<VhrPurchaseResult>, externalId)`.
- **WebGL вне страницы платформы** → сразу `Error`/`not_hosted` без запроса к серверу;
  `IsPurchaseAvailable` — можно ли показывать магазин.
- **Пополнение — только на платформе**: `OpenTopUp()` → `postMessage { type:'vhr:topup:open' }`
  (в Editor — `Application.OpenURL` страницы платформы с логом). **Событие `OnBalanceChanged`**
  (и R3-поток `BalanceChanged`) — по `{ type:'vhr:balance:changed', balance }` от хоста и после
  успешной покупки.
- Новый WebGL-плагин `VhrEconomyBridge.jslib` (по образцу `VhrAdsBridge.jslib`: общий фильтр origin,
  JS → C# только целые числа через статический делегат, детали — JSON-строкой).

### Добавлено — каталог игры
- `Economy.GetItemsAsync()` → `GET /api/items?gameId=<gid>` — товары игры (`VhrCatalogItem`: `id`,
  `code`, `title`, `description`, `priceCoins`, `active`, `createdAt`, `iconUrl`).
- `Economy.GetOwnedItemsAsync()` → `GET /api/inventory` — что игрок уже купил
  (`VhrOwnedItem`: `itemId`, `quantity`, `lastPurchasedAt`).
- `Achievements.GetForCurrentGameAsync()` и `GetMineForCurrentGameAsync()` (фильтр `GetMineAsync`
  по игре). `gameId` SDK берёт сам — из claim `gid` токена или `VhrSdkOptions.GameId`.

### Добавлено — тестирование всех API в Unity Editor на настоящем сервере
- **`VhrSdkOptions.EditorMode = Auto | Simulation | LiveSandbox`** (по умолчанию `Auto`: как выбрано
  в окне; без ключа — Simulation). **Simulation** — экономика локальная (тестовый баланс 10 000,
  диалог подтверждения, `SimulatedItemPrices`/`SimulatedDefaultItemPrice`), реклама — симуляция.
  **LiveSandbox** — все сервисы (Economy, Achievements, Friends, GameSessions, Leaderboard, PlayerStats,
  Profile, Tournaments, Servers, Lobby/Relay) ходят на настоящий сервер с песочным ключом в
  `Authorization: Bearer`, `GameId` = claim `gid` ключа; покупка — диалог-имитация окна платформы →
  `POST purchase-intents/{id}/confirm | cancel`. Флаги `IsEditorSimulation` / `IsEditorLiveSandbox`.
- **Окно `VHR → Тестирование в Editor`**: ключ (скрытое поле + «Показать»), «Проверить»
  (`GET sandbox/me`: игра, тестовый игрок, баланс, срок ключа), «Проверить все API» (read-only GET по
  всем сервисам), переключатель Simulation / Live, «Сбросить тестовые данные» (`POST sandbox/reset`),
  «Получить ключ», поле «Сервер» для dev-стенда.
- **Окно `VHR → Каталог игры`**: товары и достижения игры (ID, название, цена/описание, иконка, статус),
  «Копировать ID», «Обновить», «Открыть в кабинете», «Сгенерировать C#-константы» (`VhrCatalogIds.cs`).
  Только чтение — создание и редактирование в кабинете на сайте.
- Ключ хранится только в `EditorPrefs` (имя уникально для проекта), читается только под
  `#if UNITY_EDITOR` и не сериализуется ни в какой ассет. `VhrSandboxKeyBuildGuard`
  (`IPreprocessBuildWithReport`) перед сборкой ищет ключ в сценах/ассетах/настройках/скриптах и предупреждает.
- `VhrUser` получил `nickName` и `isSandbox` (синтетический профиль песочницы).

### Устарело и отключено
- **`SpendAsync` и `GrantCoinsAsync` — `[Obsolete(..., false)]`**: сразу возвращают `success = false`
  с `code = "spend_disabled"` / `"grant_disabled"` **без запроса к серверу** (мост отвечает `403`).
  Списывать и начислять монеты из игры нельзя — продавайте товары каталога через `PurchaseAsync`.

### Исправлено и улучшено
- **Игровой токен (60 мин) обновляется заранее**: на WebGL за 5 минут до истечения SDK фоново шлёт
  `vhr:sdk:token-request`, а истёкший токен перед запросом заменяет свежим (ждёт до 3 с; не чаще одного
  раза на токен). Обновление по 401 — как раньше.
- `VhrSdkException.ServerCode` / `ResponseBody` — код из тела ошибки моста (`{ code }`); статусы
  `426` → `sdk_update_required`, `429` → `rate_limited`.
- `GetBalanceAsync`: `userId` можно не передавать; `VhrBalance.coins` теперь заполняется из ответа
  моста (`{ userId, balance }` — раньше `coins` оставался 0), добавлено поле `balance`.

## [1.8.0] - 2026-10-04

### Добавлено — реклама в игре (`VhrSdk.Ads` / `IVhrAds`)
- **Новый сервис `IVhrAds`**: `ShowInterstitialAsync()` и `ShowRewardedAsync()` → `VhrAdResult`
  со статусом `Rewarded | Closed | Unavailable | Cooldown | Error`; колбэк-перегрузки
  `ShowInterstitial(Action<VhrAdResult>)` / `ShowRewarded(Action<VhrAdResult>)` для кода без async.
  Доступ: `VhrSdk.Ads` или внедрение `IVhrAds` через `VhrSdkLifetimeScope` (один общий экземпляр).
- **События `OnAdOpened` / `OnAdClosed`** (парные) — поставить паузу / снять её. Встроенная
  **авто-пауза** по флагу `VhrSdkOptions.AdsAutoPause` / `VhrSdk.Ads.AutoPause`
  (`Time.timeScale = 0`, `AudioListener.pause`, разблокировка курсора; затем восстановление).
- **Рекламу показывает сайт VHR** (Рекламная сеть Яндекса) поверх игры: новый WebGL-плагин
  `VhrAdsBridge.jslib` шлёт родителю `postMessage { type:'vhr:ads:show', kind, requestId }` и
  принимает `vhr:ads:opened` / `vhr:ads:result` только от `window.parent` с origin платформы
  (общий фильтр с каналом токена). JS → C# — только целые числа через статический
  делегат (`makeDynCall('viiii')`), без маршалинга строк.
- **Игра не зависает**: хост молчит 5 с → `Unavailable`; показ после `opened` не завершился за
  5 мин → `Closed`. WebGL вне хоста VHR (открыта напрямую / на чужом сайте) → сразу `Unavailable`.
  Повторный вызов во время показа → `Cooldown` (`Reason = "busy"`).
- **Редактор и не-WebGL — симуляция**: лог + результат через `AdsSimulationDelaySeconds`
  (по умолчанию 1.5 с реального времени) по режиму `AdsSimulation`
  (`Success | ClosedEarly | Unavailable | Cooldown | Error`).
- Награда за rewarded — **внутриигровая**: SDK лишь сообщает, что просмотр засчитан.
  Платформенные монеты (= рубли) за рекламу не начисляются. Доход разработчика — 10% дохода
  платформы от рекламы в его игре; учёт ведёт сайт по факту реального показа.
- Модели: `VhrAdKind`, `VhrAdStatus`, `VhrAdSimulationMode`; `VhrAdResult` расширен
  (`Status`, `Kind`, `RequestId`, `Reason`, `IsRewarded`, `WasShown`), старые поля
  `accepted`/`revenue` сохранены для совместимости.

### Устарело
- **`IVhrEconomy.ReportAdAsync` помечен `[Obsolete]`**: он слал отчёт без реального показа
  рекламы, **доход по нему больше не засчитывается**. Метод не удалён — старые сборки
  компилируются (с предупреждением). Переходите на `VhrSdk.Ads`.

## [1.7.7] - 2026-06-25

### Исправлено (друзья висли на «Загрузка…») + лобби РАБОТАЕТ
- **Лобби на WebGL подтверждено рабочим** (v1.7.6): полная цепочка `onopen → сокет открыт → join →
  0x81 SJoined → auth (свежий токен) → ev:lobby → лобби создано` проходит на платформе.
- **Убран `.ConfigureAwait(false)` из `IVhrProfile` и `IVhrAchievements`** — тот же WebGL-баг, что
  чинили в релее: `LoadFriendsAsync` доходил до `IVhrProfile.ResolveNamesAsync` (резолв ников
  друзей) и зависал на продолжении после REST → список друзей грузился вечно. Список друзей теперь
  отображается. (`WebGLWebRtc` ещё содержит `ConfigureAwait(false)`, но WebRTC выключен —
  `PreferWebRtc=false`; починить при включении WebRTC.)
- Диагностический `[VHR WS] msg`-лог больше не печатает высокочастотные игровые data-кадры (`0x83`).

## [1.7.6] - 2026-06-25

### Исправлено (КОРЕНЬ-2: await-продолжения не выполнялись на WebGL — `ConfigureAwait(false)`)
- **Убран `.ConfigureAwait(false)` из всей relay/lobby async-цепочки** (`VhrRelay`, `VhrLobbyService`).
  После фикса делегатов (v1.7.5) `onopen` стал доходить до C# (`[VHR WS] onopen` в логе), но
  `VhrRelay.ConnectAsync` всё равно висел: `_connectTcs.TrySetResult` вызывался, а продолжение `await`
  не запускалось. Причина — `RunContinuationsAsynchronously` + `ConfigureAwait(false)`: на WebGL нет
  тредпула, а `ConfigureAwait(false)` сбрасывает Unity-`SynchronizationContext`, поэтому продолжение
  планируется в несуществующий тредпул и НЕ выполняется никогда. Без `ConfigureAwait(false)` оно
  постится в Unity-контекст и крутится на главном потоке (следующий тик) — порядок «отправил→жду→
  ответ позже» сохраняется (за счёт `RunContinuationsAsynchronously`), без re-entrancy. Добавлен
  комментарий-предохранитель в `NewReplyTcs`, чтобы `ConfigureAwait(false)` не вернули.

## [1.7.5] - 2026-06-25

### Исправлено (КОРЕНЬ: WebGL-релей никогда не подключался — висячие делегаты колбэков)
- **`WebGLVhrSocket`: делегаты JS-колбэков (`OnOpenStatic`/`OnMessageStatic`/`OnCloseStatic`) вынесены
  в статические поля.** Раньше они передавались в `VhrWs_Connect` как method-group → C# создавал
  ВРЕМЕННЫЕ делегаты, которые GC собирал после возврата вызова, и переданные в JS указатели
  становились висячими. Итог: браузерный WebSocket подключался (релей видел `/ws`, слал 101), но
  `onopen`/`onmessage` из JS НЕ доходили до C# → `VhrRelay.ConnectAsync` висел вечно на ожидании
  `0x81 SJoined`, лобби застревало на «Создание лобби…». Локализовано пошаговыми логами v1.7.4
  (последняя строка — `[VHR Relay] ConnectAsync →`, дальше тишина; `[VHR WS] onopen` не появлялся,
  хотя релей соединение держал открытым). В редакторе бага не было (нативный сокет без P/Invoke).
- Диагностические логи `[VHR Relay]`/`[VHR WS]` и 10с-таймаут на connect (из v1.7.4) оставлены.

## [1.7.4] - 2026-06-25

### Диагностика + защита от вечного зависания на connect (релей-сокет WebGL)
- Live-доказано: бэкенд принимает браузерный WS с ЛЮБЫМ Origin (`api.vhrweb.ru`/`vhrgames.ru`/нет) →
  `join`→`0x81` за 0.27с. И v1.7.3 реально живёт на платформе (консоль: `Initializing VHR SDK v1.7.3`),
  но висит на `VhrRelay.ConnectAsync` ДО шага auth (нет `[VHR Lobby] auth →`). Значит баг в
  WebGL-сокете клиента (раньше не проверялся на реальном WebGL, только из редактора нативным сокетом).
- **`VhrRelay.ConnectAsync`: жёсткий таймаут 10с на connect+join** (linked CTS) — больше НЕ висит вечно,
  бросает `relay_timeout` с понятным текстом. + пошаговые `UnityEngine.Debug.Log`: `ConnectAsync →`,
  `сокет ОТКРЫТ`, `join отправлен`, `JOINED self=N`.
- **`WebGLVhrSocket`: логи колбэков** `[VHR WS] onopen/onclose/msg type=0x..` + предупреждение о гонке
  регистрации `Instances`. Следующий лог в F12 точно покажет, где обрыв: не сработал `onopen`,
  не пришёл `0x81`, или гонка `Instances`.

## [1.7.3] - 2026-06-25

### Исправлено (КРИТ: протухший токен на старте лобби)
- **`VhrLobbyService.AcquirePlayerTokenAsync` теперь учитывает срок жизни токена (`IsTokenStale`).**
  JWT платформы живёт ~15 мин; к моменту создания лобби токен в URL `?access_token=`/кэше мог
  УЖЕ протухнуть. v1.7.2 просил свежий только если провайдер пуст — а протухший НЕпустой токен
  слал как есть → релей `auth_failed`. Теперь SDK декодирует `exp` (без проверки подписи) и, если
  токен пуст ИЛИ истёк/истекает в ближайшие 90 c, просит родителя обновить (`vhr:sdk:token-request`
  → его refresh → `auth:token-refreshed` → postMessage) и ждёт НЕпротухший до ~3 c. Свежий токен —
  отдаётся сразу. Подтверждено live-тестом: бэкенд (relay + REST) принимает валидный токен и создаёт
  лобби — баг был исключительно в доставке свежего токена клиентом.
- Диагностика в консоль уточнена: `токен свежий получен` / `токен ПРОТУХ и обновить не удалось` /
  `ТОКЕН ОТСУТСТВУЕТ`.

## [1.7.2] - 2026-06-25

### Исправлено (КРИТ: токен игрока на WebGL — лобби висло + друзья не грузились)
- **`VhrLobbyService`: токен игрока берётся ДО отправки relay-`auth`** (`AcquirePlayerTokenAsync`).
  Корень: страница платформы шлёт JWT в iframe через `postMessage` на `onLoad` — РАНЬШЕ, чем
  SDK навешивает слушатель (Unity ещё грузится), а в URL токена могло не быть → `auth` уходил
  ПУСТЫМ, релей его отвергал: «Создание лобби…» висело, а REST `/api/Friends` падал в 401
  (друзей не видно). Теперь если провайдер вернул пусто — SDK просит токен у родителя
  (`vhr:sdk:token-request`) и ждёт его появления до ~2 c, затем шлёт `auth`. В консоль пишется
  `[VHR Lobby] auth → токен получен/ОТСУТСТВУЕТ` для диагностики.
- **`VhrSdkBridge.jslib`: расширен и стал диагностируемым.** Принимаем токен с любого https-
  сабдомена `vhrgames.ru` (вкл. `www.`) + localhost; **отклонённые origin логируются**
  (`console.warn`), принятые — `console.log` (видно в F12, какой родитель шлёт токен). Запрос
  токена шлётся с `targetOrigin "*"` (в нём нет секрета), чтобы родитель на любом домене ответил.
- **`VhrLobbyService.HandleRelayClosed`: обрыв сокета сразу фейлит ждущие `_lobbyTcs`/`_startTcs`**
  (а не ждёт 15-с таймаут) — UI мгновенно показывает ошибку вместо лишних секунд ожидания.
- **`VhrLobbyService`: обрабатывается `ev:auth` → `SelfUserId`** выставляется сразу после auth
  (раньше — только в `ev:start`), поэтому `IsHost`/`isSelf` корректны в лобби до старта матча.

## [1.7.1] - 2026-06-24

### Исправлено (КРИТ: лобби висло на WebGL)
- **Релей/лобби: продолжения TaskCompletionSource теперь `RunContinuationsAsynchronously`.**
  На WebGL (нет тредпула) await-продолжения выполнялись СИНХРОННО внутри JS-колбэка
  сокета, инвертируя порядок «отправил → жду → ответ позже»: ответный управляющий
  кадр (`ev:lobby`/`ev:error`/join `0x81`) приходил вложенно в стек отправки, раньше
  подписки/создания TCS, и терялся → `CreateLobbyAsync`/`QuickMatchAsync`/`StartAsync`
  висели вечно («Создание лобби…»). В редакторе (нативный сокет, фоновые потоки) баг
  не воспроизводился. Применено ко всем TCS: `VhrRelay._joinedTcs`, `VhrLobby._lobbyTcs`/
  `_startTcs`, `WebGLVhrSocket._connectTcs`, `WebGLWebRtc._openTcs`.
- **`VhrLobbyService.EnsureReadyAsync`: подписка на `OnControlFrame`/`OnClosed` ДО `ConnectAsync`**
  (а не после) — чтобы кадр, пришедший во время/сразу после подключения, не потерялся.
- **Жёсткий таймаут (15с) на ожидание ответа лобби** (`AwaitReplyAsync`) — SDK больше не
  висит вечно даже при потере кадра, а отдаёт `VhrSdkException("lobby_timeout")`.
- **`VhrRelay`: сброс `SelfId=0` при закрытии сокета** — `IsConnected` однозначно становится
  false, следующий вызов делает полный реконнект + повторный auth.

## [1.7.0] - 2026-06-23

### Добавлено
- **Профиль игрока — `VhrSdk.Profile` (`IVhrProfile`).** `GetMeAsync()` (текущий игрок:
  id/email/userName/roles), `ResolveAsync(userIds)` и `ResolveNamesAsync(userIds)` —
  **батч-резолв ников по userId** через `AuthMS /api/Auth/users/resolve` (до 100 за запрос,
  с авто-чанкингом). Основа для отображения имён друзей/лидербордов/авторов.
- **Друзья — `VhrSdk.Friends` (`IVhrFriends`).** Полный API поверх `UnityGamesMS/FriendsController`:
  список друзей, заявки (входящие/исходящие), отправить/принять/отклонить/отозвать,
  статус пары, удалить, приглашение в игру.
- **Прогресс — `VhrSdk.PlayerStats` (`IVhrPlayerStats`).** `GetMyStatsAsync()`: уровень, XP,
  коины, ранг (tier/subTier/label/...), косметика, winRate, серия, подписка.
- **Достижения — `VhrSdk.Achievements` (`IVhrAchievements`).** Платформенные/игровые ачивки,
  свои/чужие разблокировки, `my-games`.
- **Сессии — `VhrSdk.GameSessions` (`IVhrGameSessions`).** `StartAsync`/`EndAsync`/`HeartbeatAsync`
  (трекинг времени/исхода — питает XP/статы).
- **Базовые URL:** `VhrSdkOptions.AuthBaseUrl` (`/auth`) и `NotificationsBaseUrl` (`/notifications`).

### Изменено
- **`IVhrLeaderboard` переведён на реальный бэкенд** `UnityGamesMS /api/Leaderboard`
  (`GetGlobalAsync`/`GetForGameAsync`/`SubmitScoreAsync(gameId, score)`); убран устаревший
  501-seam на `BridgeBaseUrl/api/leaderboard`. (Старые `SubmitAsync(userId,score)`/`GetTopAsync`
  заменены — вызовов в проектах не было.)

## [1.6.1] - 2026-06-20

### Добавлено
- `VhrLobbyPanel` — готовый drop-in экран лобби/матчмейкинга (OnGUI): быстрый матч с добивкой
  ботами, приватное лобби с кодом, список друзей и приглашения, готовность, старт. Повесить на
  GameObject — работает без настройки Canvas; одновременно эталонная реализация на `VhrSdk.Lobby`.

## [1.6.0] - 2026-06-20

### Добавлено
- **Лобби и матчмейкинг — `VhrSdk.Lobby` (`IVhrLobby`).** Полный API подбора
  игроков поверх того же релея: **быстрый матч** (собрать игроков, добить пустые
  слоты ботами), **приватные лобби**, **приглашение друзей платформы**,
  **готовность (ready-up)** и **старт**. Работает в **WebGL и нативе** —
  ездит по **тому же WebSocket-соединению**, что и `VhrRelay`, новым
  управляющим фреймом `0x20` (`[0x20][utf8 JSON]`); новых нативных зависимостей
  нет.
  - `QuickMatchAsync(opts)` — шлёт `quickmatch`, ждёт старта, возвращает
    `VhrMatchInfo` и **сам входит** в relay-комнату матча (`"match-xxxx"`), так
    что игра сразу шлёт данные через `VhrSdk.Relay`. По ходу — события
    `OnLobbyUpdated`/`OnMatchStarting`.
  - `CreateLobbyAsync(opts)` (приватное лобби с `code`), `JoinLobbyAsync(code)`,
    `LeaveLobbyAsync()`, `CancelAsync()`, `SetReadyAsync(ready)`,
    `InviteFriendAsync(userId)`, `KickAsync(userId)`,
    `StartAsync()` (хост; ждёт старт + авто-вход в комнату).
  - `GetFriendsAsync()` — REST `GET {GamesBaseUrl}/api/Friends` (UnityGamesMS,
    `FriendsController`) → список друзей для приглашения.
  - События: `OnLobbyUpdated`, `OnInviteReceived`, `OnMatchStarting`,
    `OnMatchStarted`, `OnClosed`; свойства `CurrentLobby`, `IsHost`,
    `SelfUserId`. Все события маршалятся на главный Unity-поток (как у `VhrRelay`).
  - **Боты — на стороне игры.** SDK отдаёт `VhrMatchInfo.botSlots`/`botCount`;
    спавнит ботов сама игра (хост — авторитет), трафик идёт через `VhrSdk.Relay`.
  - Новые модели `Runtime/Models/VhrLobbyModels.cs`: `VhrLobby`,
    `VhrLobbyMember`, `VhrLobbyInvite`, `VhrMatchInfo`, `VhrMatchPlayer`,
    `VhrMatchmakingOptions`, `VhrLobbyOptions`, `VhrFriend`.
- **Seam в `VhrRelay` для общего сокета.** Новый метод `SendControl(frame)`
  (шлёт сырой фрейм по сокету релея), событие `OnControlFrame(type, payload)`
  (фреймы, которые сам релей не обрабатывает — сегодня `0x20`), и
  `JoinRoomRawAsync(roomId)` (вход в комнату по явному id — для входа в
  `"match-xxxx"` на старте матча). Обработка релеем `0x83/0x84/0x85/0x81/0x10`
  не изменилась.
- **Аксессор** `VhrSdk.Lobby` — ленивый `VhrLobbyService` поверх общего
  `VhrSdk.Relay`, опций и api-клиента.

### Изменено
- Новая документация `Documentation~/Lobby.md`: полный API лобби/матчмейкинга +
  примеры (быстрый матч с ботами; приватное лобби + приглашение друзей). Ссылка
  добавлена в `Documentation~/Multiplayer.md`.

## [1.5.0] - 2026-06-20

### Добавлено
- **Низколатентный WebRTC-апгрейд для WebGL (UDP-подобный DataChannel) с
  авто-fallback на WebSocket.** В браузере релей (`VhrRelay`) после входа в
  комнату прозрачно пытается поднять **WebRTC DataChannel** `"game"`
  (unreliable/unordered — UDP-подобный, низкая задержка) и переключить на него
  игровой трафик. При недоступности WebRTC, несхождении ICE или таймауте (~5 с)
  релей **остаётся на WebSocket** — поведение 1.4 без изменений. Полностью
  **прозрачно для разработчика**: тот же `Send`/`SendTo`/`OnData` и та же
  семантика комнаты; код менять не нужно. Натив/редактор всегда на WebSocket.
  - Новый WebGL-плагин `Runtime/Plugins/WebGL/VhrWebRtc.jslib` (браузерный
    `RTCPeerConnection`, STUN `stun:stun.l.google.com:19302`) + C#-мост
    `Runtime/Net/WebGLWebRtc.cs` (handle-таблица + `[MonoPInvokeCallback]`).
  - Сигналинг (offer/answer/ICE) релеится по **той же** сокет-связи новым
    фреймом `0x10` (`[0x10][utf8 JSON]`): релей создаёт offer и DataChannel,
    клиент отвечает answer'ом и трикл-ICE'ит. Контроль (join/peer-события)
    остаётся на WebSocket.
  - Новая опция `VhrSdkOptions.PreferWebRtc` (по умолчанию `true`) — можно
    выключить апгрейд и принудительно остаться на WebSocket.
  - Новое диагностическое свойство `VhrRelay.Transport` (`"ws"` | `"webrtc"`).

### Изменено
- `Documentation~/Multiplayer.md`: отмечено, что в браузере релей сам
  апгрейдится на WebRTC для низкой задержки, WebSocket — fallback; код менять
  не нужно.

## [1.4.0] - 2026-06-20

### Добавлено
- **Простой мультиплеер через релей — без серверной сборки.** Новый клиент
  `VhrRelay` (`Runtime/Services/VhrRelay.cs`): разработчик собирает **только
  клиент**, подключается к общему платформенному relay
  (`wss://servers.vhrweb.ru/ws`, поле `VhrSdkOptions.RelayBaseUrl`), входит в
  комнату `"{GameId}:{lobbyCode}"` (lobbyCode по умолчанию `"main"`) и
  пересылает байты другим игрокам. API: `ConnectAsync(lobbyCode)`,
  `Send(bytes)` (broadcast), `SendTo(peerId, bytes)`, события
  `OnData`, `OnJoined`, `OnPeerJoined`, `OnPeerLeft`, `OnClosed`, `CloseAsync()`.
  Бинарный протокол little-endian (`0x01/0x02/0x04` → relay,
  `0x81/0x83/0x84/0x85` ← relay).
- **WebGL-совместимый WebSocket-транспорт** за одним интерфейсом `IVhrSocket`
  (`Runtime/Net/`): `NativeVhrSocket` (натив/редактор, `ClientWebSocket`) и
  `WebGLVhrSocket` (WebGL, браузерный `WebSocket` через новый плагин
  `Runtime/Plugins/WebGL/VhrWebSocket.jslib`). `ClientWebSocket` в WebGL не
  работает — поэтому два бэкенда. События нативного сокета маршалятся на главный
  Unity-поток.
- **Drop-in компонент** `VhrRelayBootstrap`
  (`Runtime/Components/VhrRelayBootstrap.cs`): на `Start` подключается к
  `VhrSdk.Relay`, входит в лобби (поле `lobbyCode`) и пробрасывает события релея
  как UnityEvents (для инспектора) и C#-события. Null-safe.
- **Аксессор** `VhrSdk.Relay` — ленивый общий `VhrRelay` из опций инициализации.
- **Опция** `VhrSdkOptions.RelayBaseUrl` (по умолчанию `wss://servers.vhrweb.ru/ws`).

### Изменено
- `Documentation~/Multiplayer.md`: добавлен раздел «Простой мультиплеер (релей,
  без серверной сборки)» как основной путь; раздел про выделенный сервер помечен
  как «продвинутый».

## [1.3.0] - 2026-06-20

### Добавлено
- **Zero-config выделенный сервер.** Платформа теперь сама инъектит в серверный
  контейнер переменные окружения (`VHR_SERVER_PORT`, `VHR_INSTANCE_ID`,
  `VHR_GAME_ID`, `VHR_INTERNAL_KEY`, `VHR_SERVERS_BASE_URL`) — разработчик ничего
  не настраивает, **секретный ключ больше не зашивается в билд**.
- **Drop-in компонент** `VhrServerHost` (`Runtime/Components/VhrServerHost.cs`):
  перетащите на любой GameObject в серверной сцене — он сам, только в серверной
  сборке (`VhrServer.IsServerBuild`), поднимает SDK из env и периодически
  (по умолчанию раз в 15 с) репортит число игроков через `ReportPlayersAsync`.
  Обновляйте `CurrentPlayers` или задайте `PlayerCountProvider`. Всё null-safe,
  ошибки заглушаются (`Debug.LogWarning`).
- **Однокнопочная сборка сервера** — меню
  `VHR → Собрать серверный билд (Linux x86_64)` (`Editor/VhrBuildMenu.cs`):
  переключает на Dedicated Server (Linux x86_64), собирает включённые сцены в
  `Builds/Server/`, зипует в `Builds/vhr-server.zip` и возвращает платформу как
  было.
- **Хелперы env** в `VhrServer`: `InstanceId`, `GameId`, `InternalKey`,
  `ServersBaseUrl`, `IsServerBuild` (никогда не кидают, разумные дефолты).
- **Фабрика без DI** `VhrSdk.CreateStandaloneServers(options)` — собирает
  самодостаточный `IVhrServers` той же цепочкой, что и обычная инициализация,
  без VContainer и без глобального init.

### Изменено
- `Documentation~/Multiplayer.md` упрощён под новый поток: бросить `VhrServerHost`
  на серверный GameObject → меню `VHR → Собрать серверный билд` → залить
  `vhr-server.zip` через тумблер «Мультиплеер». Убраны ручные инструкции про
  задание `InternalApiKey` в серверной сборке (теперь авто через env).

## [1.2.0] - 2026-06-20

### Добавлено
- **Мультиплеер на выделенном сервере (Dedicated Server).** Платформа сама
  собирает Docker-образ из билда Unity **Dedicated Server** (Linux x86_64) и
  запускает контейнеры. Контейнер стартует как
  `-batchmode -nographics -port <PORT>` и экспортит порт в env
  `VHR_SERVER_PORT`. Модерация — один раз, дальше платформа билдит/гоняет образ.
- **Хелпер порта** — `VhrServer.ListenPort` (+ `VhrServer.TryReadPort(out int)`):
  читает `VHR_SERVER_PORT` из окружения, валидирует диапазон 1..65535, дефолт
  `7777`. Сервер биндит транспорт на `0.0.0.0:<ListenPort>`.
- **Документация** — `Documentation~/Multiplayer.md`: как собрать совместимый
  выделенный сервер, загрузить zip (тумблер «Мультиплеер»), подключиться на
  клиенте через `MatchAsync` → `VhrMatch.connectUri`, репортить игроков через
  `ReportPlayersAsync` (server-to-server, `InternalApiKey` только в серверных
  сборках), и про квоту серверов.

## [1.1.1] - 2026-06-20

### Исправлено
- `IVhrServers.MatchAsync` — добавлен `allowNotImplemented: true` (если эндпоинт
  `/match` ещё не задеплоен → терпимый возврат вместо исключения) и убрана
  безусловная перезапись `ok` (если сервер прислал телом `ok=false`, не затираем).

## [1.1.0] - 2026-06-20

### Добавлено
- **Матчмейкинг серверов** — `IVhrServers.MatchAsync(gameId?)`: подбирает игровой
  сервер для подключения (свободный или поднимает новый в пределах квоты).
  Подключение по **домену/uuid** (не сырому IP) и **UDP/TCP** — результат
  `VhrMatch` несёт готовый `connectUri` (напр. `udp://abc.servers.vhrgames.ru:34521`),
  `protocol`, слоты/игроков. При исчерпании квоты `ok=false`, `code="no_capacity"`.
- **Репорт игроков** — `IVhrServers.ReportPlayersAsync(instanceId, count)` для
  выделенных серверов (server-to-server, требует `InternalApiKey`); при заполнении
  без свободной квоты платформа уведомляет разработчика.
- **Реклама** — `IVhrEconomy.ReportAdAsync(type)`: репорт показа/клика/награды;
  доход считает сервер (анти-накрутка), доля начисляется разработчику игры.
- **Турниры** — новый сервис `IVhrTournaments`: `ListAsync(status)`,
  `GetStandingsAsync(id)`, `JoinAsync(id)`, `SubmitScoreAsync(id, score)`. База —
  `VhrSdkOptions.GamesBaseUrl` (по умолчанию `https://api.vhrweb.ru/games`).
- `VhrApiClient.SendRawAsync` — сырое тело ответа (для эндпоинтов с JSON-массивом
  верхнего уровня, который JsonUtility не парсит напрямую).

## [1.0.3] - 2026-05-17

### Исправлено
- **Критично (WebGL halt):** `VhrSdkBridge.jslib` — добавлены
  `*__deps: ['$vhrSdkBridge']` к `VhrSdk_Init`/`VhrSdk_GetLatestToken`/
  `VhrSdk_RequestToken`. Без `__deps` Emscripten dead-strip'ал объект
  `$vhrSdkBridge`, и в рантайме падало
  `ReferenceError: vhrSdkBridge is not defined` в `_VhrSdk_Init`
  (игра halt'илась на старте).

## [1.0.2] - 2026-05-17

### Исправлено
- `VhrSdk.SdkVersion` синхронизирован с версией пакета (был зашит `1.0.0`,
  из-за чего build-marker `vhr-sdk.json` писал устаревшую версию).
  Теперь константа == `package.json` version.

## [1.0.1] - 2026-05-17

### Исправлено
- Сборка в Unity 6: добавлен `using UnityEngine;` в `VhrSdk.cs`
  (`Awaitable` — `UnityEngine.Awaitable`, ошибка CS0246).
- `VhrSdkEntryPoint` переведён с `IAsyncStartable` (требует UniTask) на
  `IStartable` — fire-and-forget init через `Awaitable` + try/catch, без
  зависимости от UniTask. Устраняет каскадную ошибку резолва
  `VhrGames.Sdk.Editor` (Burst/Mono.Cecil).
- В репозиторий добавлены Unity `.meta`-файлы для всех ассетов/папок
  пакета (git-UPM пакет immutable — Unity их сам не генерирует).

### Добавлено
- **Жизненный цикл JWT (~15 мин).** WebGL-плагин
  `Runtime/Plugins/WebGL/VhrSdkBridge.jslib` + C#-обёртка
  `VhrWebGlTokenChannel`: родитель (`https://vhrgames.ru`, дев
  `http://localhost:5173`) присылает свежий токен через `postMessage`
  (`vhr:sdk:token`), SDK может запросить обновление (`vhr:sdk:token-request`).
  Дефолтный WebGL `TokenProvider` отдаёт приоритет токену из канала, fallback —
  `?access_token` из URL.
- `VhrApiClient`: на `401` запрашивает обновление токена, ждёт ~5 с новый
  (отличный от использованного) и повторяет запрос **ровно один раз**;
  WebGL-safe (без потоков, через `Awaitable`). Вне WebGL — один перечит
  `TokenProvider`.

### Изменено
- **Модель экономики: клиент только списывает (anti-mint).** `GrantCoinsAsync`
  и монетная награда `GrantAchievementAsync` помечены как **server-only**
  (из клиентской WebGL-сборки → `403 forbidden` / награда форсится в 0).
  Документация (`README.md`, `Documentation~/index.md`) и семпл
  (`EconomySample.cs`) переведены на сценарий списания/покупки.

## [1.0.0] - 2026-05-17

### Добавлено
- Первый релиз обязательного SDK VHR Games для Unity 6.
- Handshake через маркер сборки: `VhrSdkBuildMarker` пишет
  `Assets/StreamingAssets/vhr-sdk.json` перед каждой сборкой
  (`sdk`, `sdkVersion`, `unityVersion`, `buildTimeUtc`, `buildTarget`). Бэкенд
  проверяет его на `confirm-upload`; нет → `sdk_required`,
  устарел → `sdk_outdated`.
- VContainer-бутстрап `VhrSdkLifetimeScope` + `VhrSdkEntryPoint`, и статический
  фасад без DI `VhrSdk` (гибридный биндинг).
- Объект конфигурации `VhrSdkOptions` с валидацией и ленивым token-провайдером.
- Сервисы:
  - `IVhrEconomy` — баланс / начисление монет / начисление ачивки / списание /
    покупка, идемпотентно через клиентский `externalId`, `Observable<BalanceChanged>`.
  - `IVhrLeaderboard` — submit / top, seam следующей волны, терпим к 501.
  - `IVhrServers` — bind / list / request instance, по умолчанию noop-aware.
  - `IVhrSession` — id игры, токен, R3-поток состояния подключения.
- Тестируемый транспортный seam `IVhrHttp` с `UnityWebRequestHttp` (WebGL-safe)
  и типизированный `VhrApiClient`.
- Документация (`README.md`, `Documentation~/index.md`) и `Samples~/Basic`.

[1.15.1]: https://github.com/Merchelago/unity-sdk/releases/tag/v1.15.1
[1.15.0]: https://github.com/Merchelago/unity-sdk/releases/tag/v1.15.0
[1.14.0]: https://github.com/Merchelago/unity-sdk/releases/tag/v1.14.0
[1.13.0]: https://github.com/Merchelago/unity-sdk/releases/tag/v1.13.0
[1.12.0]: https://github.com/Merchelago/unity-sdk/releases/tag/v1.12.0
[1.11.0]: https://github.com/Merchelago/unity-sdk/releases/tag/v1.11.0
[1.10.1]: https://github.com/Merchelago/unity-sdk/releases/tag/v1.10.1
[1.6.0]: https://github.com/Merchelago/unity-sdk/releases/tag/v1.6.0
[1.5.0]: https://github.com/Merchelago/unity-sdk/releases/tag/v1.5.0
[1.4.0]: https://github.com/Merchelago/unity-sdk/releases/tag/v1.4.0
[1.3.0]: https://github.com/Merchelago/unity-sdk/releases/tag/v1.3.0
[1.2.0]: https://github.com/Merchelago/unity-sdk/releases/tag/v1.2.0
[1.0.3]: https://github.com/Merchelago/unity-sdk/releases/tag/v1.0.3
[1.0.2]: https://github.com/Merchelago/unity-sdk/releases/tag/v1.0.2
[1.0.1]: https://github.com/Merchelago/unity-sdk/releases/tag/v1.0.1
[1.0.0]: https://github.com/Merchelago/unity-sdk/releases/tag/v1.0.0
