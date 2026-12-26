using System;
using System.Threading;
using System.Threading.Tasks;
using R3;
using UnityEngine; // UnityEngine.Awaitable (Unity 6+)

namespace VhrGames.Sdk
{
    /// <summary>
    /// Static facade / quick-start entry point for games that do <b>not</b> use
    /// VContainer. Call <see cref="InitializeAsync"/> once at boot, then use
    /// <see cref="Economy"/>, <see cref="Leaderboard"/>, <see cref="Access"/>, <see cref="Servers"/>
    /// and <see cref="Session"/>.
    /// </summary>
    /// <remarks>
    /// When the SDK is wired through <see cref="VhrSdkLifetimeScope"/> the same
    /// instances are bound here too (hybrid mode), so library code can rely on
    /// either path. Not thread-safe; initialize from the main thread.
    /// </remarks>
    public static partial class VhrSdk
    {
        /// <summary>SDK semantic version. Mirrored into the build marker and sent as <c>X-Vhr-Sdk-Version</c>.</summary>
        public const string SdkVersion = "1.16.0";

        private static VhrSession _session;
        private static VhrSdkOptions _options;
        private static VhrApiClient _api;
        private static VhrRelay _relay;
        private static VhrLobbyService _lobby;

        /// <summary>True once <see cref="InitializeAsync"/> (or the DI entry point) completed.</summary>
        public static bool IsInitialized { get; private set; }

        /// <summary>
        /// Экономика: баланс, каталог товаров игры, покупки с подтверждением игроком
        /// в окне платформы, инвентарь, кнопка «Пополнить» (<see cref="IVhrEconomy.OpenTopUp"/>).
        /// Пополнять баланс, списывать и начислять монеты из игры нельзя. Null until initialized.
        /// </summary>
        public static IVhrEconomy Economy { get; private set; }

        /// <summary>
        /// Таблицы лидеров (SDK 1.12.0+: несколько таблиц на игру — режимы, трассы; таблица
        /// создаётся сама при первой отправке счёта; см. <see cref="IVhrLeaderboard"/>).
        /// Null until initialized.
        /// </summary>
        /// <example><code>
        /// var r = await VhrSdk.Leaderboard.SubmitAsync("survival", wave);
        /// if (r.improved) ShowNewRecord(r.best, r.rank);
        /// var top = await VhrSdk.Leaderboard.GetTopAsync("survival");
        /// </code></example>
        public static IVhrLeaderboard Leaderboard { get; private set; }

        /// <summary>Servers service. Null until initialized.</summary>
        public static IVhrServers Servers { get; private set; }

        /// <summary>Tournaments service. Null until initialized.</summary>
        public static IVhrTournaments Tournaments { get; private set; }

        /// <summary>Профиль игрока + батч-резолв ников по userId (см. <see cref="IVhrProfile"/>). Null until initialized.</summary>
        public static IVhrProfile Profile { get; private set; }

        /// <summary>Друзья: список, заявки, статус пары, приглашения (см. <see cref="IVhrFriends"/>). Null until initialized.</summary>
        public static IVhrFriends Friends { get; private set; }

        /// <summary>Прогресс игрока: уровень, XP, коины, ранг, косметика (см. <see cref="IVhrPlayerStats"/>). Null until initialized.</summary>
        public static IVhrPlayerStats PlayerStats { get; private set; }

        /// <summary>Достижения игрока/игр/платформы (см. <see cref="IVhrAchievements"/>). Null until initialized.</summary>
        public static IVhrAchievements Achievements { get; private set; }

        /// <summary>Игровые сессии: старт/энд/heartbeat (см. <see cref="IVhrGameSessions"/>). Null until initialized.</summary>
        public static IVhrGameSessions GameSessions { get; private set; }

        /// <summary>
        /// Реклама: interstitial и rewarded от Рекламной сети Яндекса, показывает
        /// сайт VHR (см. <see cref="IVhrAds"/>). Награда за rewarded — внутриигровая;
        /// платформенные монеты за рекламу не начисляются. Тот же экземпляр, что
        /// внедряет <see cref="VhrSdkLifetimeScope"/>. Null until initialized.
        /// </summary>
        /// <example><code>
        /// var r = await VhrSdk.Ads.ShowRewardedAsync();
        /// if (r.IsRewarded) GiveExtraLife();
        /// </code></example>
        public static IVhrAds Ads { get; private set; }

        /// <summary>
        /// Облачные сохранения игрока (SDK 1.11.0+): загрузка при старте, автосохранение
        /// <see cref="IVhrSaves.QueueSave"/> с отправкой не чаще раза в
        /// <see cref="VhrSdkOptions.SavesMinIntervalSeconds"/> и сразу при потере фокуса /
        /// закрытии страницы, конфликты версий между устройствами (см. <see cref="IVhrSaves"/>).
        /// Тот же экземпляр, что внедряет <see cref="VhrSdkLifetimeScope"/>. Null until initialized.
        /// </summary>
        /// <example><code>
        /// var progress = await VhrSdk.Saves.LoadJsonAsync("default", new Progress());
        /// // ...по ходу игры:
        /// VhrSdk.Saves.QueueSaveJson("default", progress);
        /// </code></example>
        public static IVhrSaves Saves { get; private set; }

        /// <summary>
        /// Связь с серверами и очередь отложенных операций (SDK 1.12.0+): <see cref="IVhrConnection.IsOnline"/>
        /// и <see cref="IVhrConnection.OnlineChanged"/> — для значка «нет связи»;
        /// <see cref="IVhrConnection.PendingCount"/> — сколько рекордов, достижений, турнирных результатов
        /// и завершений сессий ждут отправки (без связи они не теряются: лежат в файле и уходят сами);
        /// <see cref="IVhrConnection.FlushAsync"/>, <see cref="IVhrConnection.OnDropped"/>. Тот же экземпляр,
        /// что внедряет <see cref="VhrSdkLifetimeScope"/>. Null until initialized.
        /// </summary>
        /// <example><code>
        /// VhrSdk.Connection.OnlineChanged += online => offlineIcon.SetActive(!online);
        /// </code></example>
        public static IVhrConnection Connection { get; private set; }

        /// <summary>
        /// Доступ к игре (SDK 1.13.0+): обычная или премиум-игра, полный доступ / демо / нет доступа
        /// (<see cref="IVhrAccess.GetAsync"/>, <see cref="IVhrAccess.Current"/>), смена доступа без
        /// перезапуска (<see cref="IVhrAccess.AccessChanged"/>) и окно платформы «Купить полную версию»
        /// (<see cref="IVhrAccess.OpenPurchaseAsync"/>). Тот же экземпляр, что внедряет
        /// <see cref="VhrSdkLifetimeScope"/>. Null until initialized.
        /// </summary>
        /// <example><code>
        /// VhrSdk.Access.AccessChanged += a => lockedContent.SetActive(!a.IsFull);
        /// var access = await VhrSdk.Access.GetAsync();
        /// if (access.IsDemo) ShowDemoLimit();
        /// </code></example>
        public static IVhrAccess Access { get; private set; }

        /// <summary>Session / connection-state holder. Null until initialized.</summary>
        public static IVhrSession Session => _session;

        /// <summary>
        /// Клиент <b>платформенного релея</b> для простого мультиплеера без
        /// серверной сборки (см. <see cref="VhrRelay"/>). Лениво создаётся при
        /// первом обращении из опций, переданных в <see cref="InitializeAsync"/>
        /// (нужен инициализированный SDK — иначе <c>null</c>). Один общий
        /// экземпляр на процесс; обращайтесь с главного потока.
        /// </summary>
        /// <example><code>
        /// await VhrSdk.Relay.ConnectAsync("lobby1");
        /// VhrSdk.Relay.OnData += (sender, bytes) => { /* ... */ };
        /// VhrSdk.Relay.Send(bytes);
        /// </code></example>
        public static VhrRelay Relay =>
            _relay ??= _options != null ? new VhrRelay(_options) : null;

        /// <summary>
        /// Лобби и матчмейкинг (быстрый матч с добивкой ботами, приватные лобби,
        /// приглашение друзей, готовность, старт) — см. <see cref="IVhrLobby"/>.
        /// Лениво создаётся поверх того же <see cref="Relay"/> (общий сокет,
        /// управляющий фрейм <c>0x20</c>), опций и api-клиента. Требует
        /// инициализированного SDK (иначе <c>null</c>). Один экземпляр на процесс;
        /// обращайтесь с главного потока.
        /// </summary>
        /// <example><code>
        /// var m = await VhrSdk.Lobby.QuickMatchAsync(
        ///     new VhrMatchmakingOptions { maxPlayers = 4, fillBots = true });
        /// SpawnPlayers(m.players);
        /// SpawnBots(m.botSlots); // боты — на хосте; игра идёт через VhrSdk.Relay
        /// </code></example>
        public static IVhrLobby Lobby =>
            _lobby ??= (_options != null && _api != null)
                ? new VhrLobbyService(Relay, _options, _api)
                : null;

        /// <summary>
        /// Connection-state stream (convenience passthrough to
        /// <see cref="IVhrSession.StateChanged"/>). Empty stream before init.
        /// </summary>
        public static Observable<VhrConnectionState> ConnectionState =>
            _session?.StateChanged ?? Observable.Empty<VhrConnectionState>();

        /// <summary>
        /// Initializes the SDK for non-DI usage: validates options, builds the
        /// service graph, logs the version and (optionally) pings the bridge.
        /// Safe to call once; subsequent calls are ignored.
        /// </summary>
        /// <param name="options">Validated configuration.</param>
        /// <param name="http">Optional transport override (tests). Defaults to <see cref="UnityWebRequestHttp"/>.</param>
        /// <param name="ct">Cancellation token.</param>
        public static Task InitializeAsync(
            VhrSdkOptions options, IVhrHttp http = null, CancellationToken ct = default)
        {
            if (IsInitialized) return Task.CompletedTask;
            // Параллельный вызов (два компонента на старте) ждёт ту же инициализацию, а не
            // собирает второй граф сервисов поверх первого (с потерей подписок на события).
            if (_initTask != null && !_initTask.IsCompleted) return _initTask;
            _initTask = InitializeOnceAsync(options, http, ct);
            return _initTask;
        }

        private static Task _initTask;

        private static async Task InitializeOnceAsync(VhrSdkOptions options, IVhrHttp http, CancellationToken ct)
        {
            if (options == null) throw new ArgumentNullException(nameof(options));
            options.Validate();

            var log = new VhrUnityLog(options.VerboseLogging);
            http ??= new UnityWebRequestHttp(log);
            var api = new VhrApiClient(http, options, log);
            var session = new VhrSession(options);

            await InitializeCoreAsync(options, api, session, log, ct);
        }

        /// <summary>
        /// Shared init routine used by both <see cref="InitializeAsync"/> and the
        /// VContainer <see cref="VhrSdkEntryPoint"/>. Wires the static facade and
        /// performs the optional handshake ping.
        /// </summary>
        internal static async Awaitable InitializeCoreAsync(
            VhrSdkOptions options, VhrApiClient api, VhrSession session, IVhrLog log,
            CancellationToken ct)
        {
            _session = session;
            _options = options; // нужен для ленивого VhrSdk.Relay
            _api = api;         // нужен для ленивого VhrSdk.Lobby (REST друзей)

            // Жизненный цикл JWT: на WebGL подписываемся на postMessage от
            // родителя (vhrgames.ru) как можно раньше, чтобы свежий токен был
            // готов до первого 401. Вне WebGL — безопасный no-op.
            VhrWebGlTokenChannel.EnsureInitialized();

            // Очередь отложенных операций — до сервисов: читает файл с прошлых запусков и начинает
            // отправку, как только будут связь и токен игрока. Общий экземпляр (тот же, что в DI).
            Connection = VhrOutbox.GetOrCreate(api, options, log);

            // Доступ к игре (премиум / демо) — до экономики и рекламы: они смотрят на его состояние.
            // Общий экземпляр: сразу слушает vhr:access:changed от страницы платформы.
            Access = VhrAccessService.GetOrCreate(api, options, log);

            Economy = new VhrEconomyService(api, options, log);
            // Профиль — до лидерборда: GetTopAsync резолвит ники через него (один экземпляр).
            Profile = new VhrProfileService(api, options, log);
            Leaderboard = new VhrLeaderboardService(api, options, log, Profile);
            Servers = new VhrServersService(api, options);
            Tournaments = new VhrTournamentsService(api, options);
            Friends = new VhrFriendsService(api, options, log);
            PlayerStats = new VhrPlayerStatsService(api, options, log);
            Achievements = new VhrAchievementsService(api, options, log);
            GameSessions = new VhrGameSessionsService(api, options, log);
            // Общий экземпляр: DI (VhrSdkLifetimeScope) получает тот же объект,
            // иначе подписки OnAdOpened/OnAdClosed на «другой» сервис не срабатывали бы.
            Ads = VhrAdsService.GetOrCreate(options, log);
            // Тоже общий: одна очередь автосохранения и одни подписки на жизненный цикл.
            Saves = VhrSavesService.GetOrCreate(api, options, log);

            var editorMode = options.IsEditorLiveSandbox ? " [Editor: Live-песочница]"
                : options.IsEditorSimulation ? " [Editor: Simulation]" : string.Empty;
            log.Info($"Initializing VHR SDK v{SdkVersion} for game '{options.GameId}'.{editorMode}");
            session.SetState(VhrConnectionState.Connecting);

            if (options.PingOnInitialize)
            {
                try
                {
                    await api.SendAsync<VhrVoid>("GET", $"{options.BridgeBaseUrl}/api/ping", ct: ct);
                    session.SetState(VhrConnectionState.Connected);
                    log.Info("Bridge ping OK — SDK connected.");
                }
                catch (VhrSdkException ex)
                {
                    // Non-fatal: economy calls may still work / retry later.
                    session.SetState(VhrConnectionState.Faulted);
                    log.Warn($"Bridge ping failed ({ex.Code}: {ex.Message}). SDK will retry on demand.");
                }
            }
            else
            {
                session.SetState(VhrConnectionState.Connected);
            }

            IsInitialized = true;
        }

        /// <summary>
        /// Создаёт <b>самодостаточный</b> экземпляр <see cref="IVhrServers"/> без
        /// DI (VContainer) и без обращения к статическому фасаду / глобальному
        /// <see cref="InitializeAsync"/>. Собирает ту же цепочку объектов, что и
        /// обычная инициализация: <see cref="VhrUnityLog"/> →
        /// <see cref="UnityWebRequestHttp"/> → <see cref="VhrApiClient"/> →
        /// <see cref="VhrServersService"/>.
        /// </summary>
        /// <remarks>
        /// Предназначен для выделенного сервера (см.
        /// <c>VhrServerHost</c>): сервер репортит игроков server-to-server и не
        /// нуждается ни в JWT игрока, ни в ping'е bridge. Передавайте
        /// <see cref="VhrSdkOptions.InternalApiKey"/> (для сервера — из env
        /// <c>VHR_INTERNAL_KEY</c>). Опции валидируются (<see cref="VhrSdkOptions.Validate"/>).
        /// </remarks>
        /// <param name="options">Конфигурация (минимум: <see cref="VhrSdkOptions.GameId"/>,
        /// <see cref="VhrSdkOptions.ServersBaseUrl"/>; для репорта — <see cref="VhrSdkOptions.InternalApiKey"/>).</param>
        /// <param name="http">Необязательная замена транспорта (тесты). По умолчанию <see cref="UnityWebRequestHttp"/>.</param>
        /// <returns>Готовый к использованию <see cref="IVhrServers"/>.</returns>
        public static IVhrServers CreateStandaloneServers(VhrSdkOptions options, IVhrHttp http = null)
        {
            if (options == null) throw new ArgumentNullException(nameof(options));
            options.Validate();

            var log = new VhrUnityLog(options.VerboseLogging);
            http ??= new UnityWebRequestHttp(log);
            var api = new VhrApiClient(http, options, log);
            return new VhrServersService(api, options);
        }

        /// <summary>
        /// Resets static state. Editor / test only — do not call in shipping code.
        /// </summary>
        public static void ResetForTests()
        {
            (_session as IDisposable)?.Dispose();
            (Economy as IDisposable)?.Dispose();
            _lobby?.Dispose();
            _lobby = null;
            _relay?.Dispose();
            _relay = null;
            _api = null;
            _options = null;
            _session = null;
            Economy = null;
            Leaderboard = null;
            Servers = null;
            Tournaments = null;
            Profile = null;
            Friends = null;
            PlayerStats = null;
            Achievements = null;
            GameSessions = null;
            VhrAdsService.ResetShared();
            Live.Reset();
            Ads = null;
            VhrSavesService.ResetShared();
            Saves = null;
            VhrOutbox.ResetShared();
            Connection = null;
            VhrAccessService.ResetShared();
            Access = null;
            _initTask = null;
            IsInitialized = false;
        }
    }
}
