using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace VhrGames.Sdk
{
    /// <summary>
    /// Typed JSON wrapper over <see cref="IVhrHttp"/>. Owns header injection
    /// (auth token, optional internal API key, game id), JSON (de)serialization
    /// via <see cref="JsonUtility"/>, and uniform error mapping to
    /// <see cref="VhrSdkException"/>.
    /// <para>
    /// Авторизация: всегда шлём <c>Authorization: Bearer &lt;token&gt;</c>, когда
    /// <see cref="VhrSdkOptions.TokenProvider"/> вернул непустой токен (на
    /// платформе — игровой токен игрока от хоста, audience <c>…#game</c>, 60 мин;
    /// в Unity Editor в режиме LiveSandbox — песочный ключ из окна VHR).
    /// <c>X-Internal-Api-Key</c> добавляется ТОЛЬКО если
    /// <see cref="VhrSdkOptions.InternalApiKey"/> непуст (серверный сценарий);
    /// пустой заголовок не отправляется.
    /// </para>
    /// </summary>
    public sealed class VhrApiClient
    {
        private readonly IVhrHttp _http;
        private readonly VhrSdkOptions _options;
        private readonly IVhrLog _log;

        /// <summary>Creates the API client.</summary>
        public VhrApiClient(IVhrHttp http, VhrSdkOptions options, IVhrLog log)
        {
            _http = http ?? throw new ArgumentNullException(nameof(http));
            _options = options ?? throw new ArgumentNullException(nameof(options));
            _log = log;
        }

        /// <summary>
        /// Sends a request and deserializes a 2xx body into <typeparamref name="TResponse"/>.
        /// Throws <see cref="VhrSdkException"/> on transport / non-2xx errors
        /// (except 501, see <paramref name="allowNotImplemented"/>).
        /// </summary>
        /// <typeparam name="TResponse">Serializable response DTO.</typeparam>
        /// <param name="method">HTTP verb.</param>
        /// <param name="absoluteUrl">Fully-qualified URL.</param>
        /// <param name="body">Optional request DTO (serialized to JSON).</param>
        /// <param name="allowNotImplemented">
        /// When true, a <c>501</c> response returns <c>default</c> instead of throwing
        /// (used by the leaderboard next-wave seam).
        /// </param>
        /// <param name="ct">Cancellation token.</param>
        public async Task<TResponse> SendAsync<TResponse>(
            string method,
            string absoluteUrl,
            object body = null,
            bool allowNotImplemented = false,
            CancellationToken ct = default)
        {
            var raw = await SendRawAsync(method, absoluteUrl, body, allowNotImplemented, ct);
            if (raw == null || typeof(TResponse) == typeof(VhrVoid))
                return default;

            try
            {
                return JsonUtility.FromJson<TResponse>(raw);
            }
            catch (Exception ex)
            {
                throw new VhrSdkException("deserialize_error",
                    $"Could not parse response from {absoluteUrl}: {ex.Message}. Body={raw}", 0, ex);
            }
        }

        /// <summary>
        /// Как <see cref="SendAsync{TResponse}"/>, но возвращает СЫРОЕ тело ответа
        /// (или <c>null</c> на 501 при <paramref name="allowNotImplemented"/> и на
        /// пустом теле). Нужен для эндпоинтов, отдающих JSON-массив верхнего
        /// уровня, который <see cref="JsonUtility"/> не парсит напрямую — вызывающий
        /// оборачивает тело в <c>{"items":[...]}</c> и парсит конкретной обёрткой.
        /// </summary>
        public async Task<string> SendRawAsync(
            string method,
            string absoluteUrl,
            object body = null,
            bool allowNotImplemented = false,
            CancellationToken ct = default)
        {
#if UNITY_EDITOR
            if (_options.IsEditorSimulation && VhrSimulation.Active)
            {
                ct.ThrowIfCancellationRequested();
                VhrSimulation.RequireAccount();
                throw new VhrSdkException("simulation_only", "Симулятор отключил HTTP для сервисов без локальной реализации.");
            }
#endif
            // VhrRawJson — уже готовый JSON (JsonUtility не умеет null у long? и т.п.).
            string json = body == null ? null
                : body is VhrRawJson rawJson ? rawJson.Json
                : JsonUtility.ToJson(body);

            // WebGL: игровой токен живёт 60 мин и обновляется хостом. Если он уже
            // истёк/вот-вот истечёт — попросим свежий ДО запроса (без лишнего 401).
            await EnsureFreshTokenAsync(ct);

            var headers = BuildHeaders();
            headers.TryGetValue("Authorization", out var usedAuth);

            var resp = await _http.SendAsync(
                method, absoluteUrl, json, headers, _options.RequestTimeoutSeconds, ct);

            // Жизненный цикл JWT: на 401 просим свежий токен и повторяем один раз.
            if (resp.StatusCode == 401)
            {
                var refreshed = await TryRefreshTokenAsync(usedAuth, ct);
                if (refreshed)
                {
                    var retryHeaders = BuildHeaders();
                    resp = await _http.SendAsync(
                        method, absoluteUrl, json, retryHeaders, _options.RequestTimeoutSeconds, ct);
                }
            }

            // Состояние связи для VhrSdk.Connection.IsOnline (SDK 1.12.0+): дошёл ли запрос до
            // сервисов VHR. Отмена вызывающим (ct) о связи ничего не говорит — её не учитываем.
            if (!(resp.StatusCode == 0 && ct.IsCancellationRequested))
                VhrConnectivity.ReportResponse(resp.StatusCode, resp.IsSuccess ? null : TryReadServerCode(resp.Body));

            if (allowNotImplemented && resp.StatusCode == 501)
                return null;

            if (!resp.IsSuccess)
            {
                throw new VhrSdkException(
                    MapErrorCode(resp.StatusCode),
                    $"{method} {absoluteUrl} failed: {resp.Error} (status {resp.StatusCode}) body={resp.Body}",
                    resp.StatusCode,
                    TryReadServerCode(resp.Body),
                    resp.Body)
                {
                    RetryAfterSeconds = ParseRetryAfter(resp.RetryAfter)
                };
            }

            return string.IsNullOrWhiteSpace(resp.Body) ? null : resp.Body;
        }

        /// <summary>
        /// Достаёт <c>code</c> из JSON-тела ошибки моста (<c>{ "code": "...", "message": "..." }</c>).
        /// <c>null</c>, если тела нет или это не такой JSON.
        /// </summary>
        internal static string TryReadServerCode(string body)
        {
            if (string.IsNullOrWhiteSpace(body)) return null;
            var t = body.TrimStart();
            if (t.Length == 0 || t[0] != '{') return null;
            try
            {
                // Чистый C#-разбор (без JsonUtility): верхнеуровневое поле "code".
                var code = VhrJwt.ReadClaim(t, "code");
                return string.IsNullOrWhiteSpace(code) ? null : code.Trim();
            }
            catch
            {
                return null;
            }
        }

        // ---- проактивное обновление игрового токена (WebGL) ----

        // Токен, для которого уже ждали обновления (чтобы при сбитых часах браузера
        // не ждать на каждом запросе), и время последнего фонового запроса.
        private string _staleTokenWaited;
        private DateTime _lastProactiveRefreshUtc = DateTime.MinValue;

        /// <summary>
        /// Только WebGL. Если игровой токен истекает в ближайшие 5 минут — фоново
        /// просит у хоста свежий (<c>vhr:sdk:token-request</c>, не чаще раза в 30 с).
        /// Если он уже истёк (или истечёт в ближайшие 30 с) — просит и ждёт новый до
        /// ~3 с, но не больше одного раза на конкретный токен. Сломать запрос не может:
        /// при любой неудаче запрос уходит как есть, а 401 обработает
        /// <see cref="TryRefreshTokenAsync"/>.
        /// </summary>
        private async Task EnsureFreshTokenAsync(CancellationToken ct)
        {
            if (!VhrWebGlTokenChannel.IsSupported) return;
            var provider = _options.TokenProvider;
            if (provider == null) return;

            string token;
            try { token = provider.Invoke(); }
            catch { return; }
            if (string.IsNullOrEmpty(token) || !VhrJwt.TryGetExpiry(token, out var exp)) return;

            var left = exp - DateTimeOffset.UtcNow;
            if (left > TimeSpan.FromMinutes(5)) return;

            if (left > TimeSpan.FromSeconds(30))
            {
                if (DateTime.UtcNow - _lastProactiveRefreshUtc < TimeSpan.FromSeconds(30)) return;
                _lastProactiveRefreshUtc = DateTime.UtcNow;
                try { VhrWebGlTokenChannel.RequestRefresh(); } catch { /* деградируем тихо */ }
                _log?.Verbose("[VHR HTTP] игровой токен скоро истечёт — запросили свежий у хоста");
                return;
            }

            if (_staleTokenWaited == token) return;
            _staleTokenWaited = token;
            _lastProactiveRefreshUtc = DateTime.UtcNow;
            try { VhrWebGlTokenChannel.RequestRefresh(); } catch { return; }

            for (int i = 0; i < 12; i++) // ~3 с (12 × 0.25 с)
            {
                // По реальному времени: при Time.timeScale = 0 (пауза, авто-пауза рекламы)
                // WaitForSecondsAsync не завершился бы — запрос завис бы до снятия паузы.
                try { await VhrAsync.DelayRealtimeAsync(0.25f, ct); }
                catch (OperationCanceledException) { return; }

                string fresh;
                try { fresh = provider.Invoke(); }
                catch { return; }
                if (!string.IsNullOrEmpty(fresh) && fresh != token)
                {
                    _log?.Verbose("[VHR HTTP] истёкший игровой токен заменён свежим до запроса");
                    return;
                }
            }
            _log?.Warn("[VHR HTTP] игровой токен истёк, а хост не прислал новый за 3 с — запрос уйдёт как есть");
        }

        /// <summary>Builds the standard header set, evaluating the lazy token provider.</summary>
        private Dictionary<string, string> BuildHeaders()
        {
            var h = new Dictionary<string, string>
            {
                ["X-Vhr-Game-Id"] = _options.GameId,
                ["X-Vhr-Sdk-Version"] = VhrSdk.SdkVersion
            };

            // Серверный ключ — опционален; в клиентских WebGL-сборках он не
            // задаётся, поэтому пустой заголовок не шлём (не утекает секрет).
            if (!string.IsNullOrEmpty(_options.InternalApiKey))
                h["X-Internal-Api-Key"] = _options.InternalApiKey;

            // Основной путь авторизации: JWT игрока. На WebGL TokenProvider по
            // умолчанию читает access_token из URL страницы.
            var token = _options.TokenProvider?.Invoke();
            if (!string.IsNullOrEmpty(token))
                h["Authorization"] = "Bearer " + token;

            return h;
        }

        /// <summary>
        /// Реакция на 401: пытается получить НОВЫЙ токен (отличный от
        /// <paramref name="usedAuthHeader"/>, который только что не сработал).
        /// На WebGL дёргает <see cref="VhrWebGlTokenChannel.RequestRefresh"/>
        /// (postMessage родителю) и опрашивает
        /// <see cref="VhrSdkOptions.TokenProvider"/> до ~5 с с короткими паузами,
        /// пока не появится новое значение. Вне WebGL postMessage нет — делает
        /// один перечит провайдера (вдруг хост уже подложил свежий токен).
        /// WebGL-safe: без потоков, кооперативное ожидание через
        /// <see cref="Awaitable"/>.
        /// </summary>
        /// <returns><c>true</c>, если доступен новый непустой токен и стоит
        /// повторить запрос; иначе <c>false</c>.</returns>
        private async Task<bool> TryRefreshTokenAsync(string usedAuthHeader, CancellationToken ct)
        {
            var provider = _options.TokenProvider;
            if (provider == null)
                return false;

            // "Bearer X" → "X" для честного сравнения с тем, что вернёт провайдер.
            string usedToken = usedAuthHeader;
            if (!string.IsNullOrEmpty(usedToken) && usedToken.StartsWith("Bearer "))
                usedToken = usedToken.Substring("Bearer ".Length);

            bool IsNew(string t) => !string.IsNullOrEmpty(t) && t != usedToken;

            // Вне WebGL postMessage недоступен: один перечит провайдера.
            if (!VhrWebGlTokenChannel.IsSupported)
            {
                try { return IsNew(provider.Invoke()); }
                catch { return false; }
            }

            // WebGL: попросим родителя (vhrgames.ru) прислать свежий токен и
            // подождём появления НОВОГО значения до ~5 с (≈ 10 шагов по 0.5 с).
            try { VhrWebGlTokenChannel.RequestRefresh(); }
            catch { /* деградируем тихо */ }

            const int maxAttempts = 10;
            for (int i = 0; i < maxAttempts; i++)
            {
                if (ct.IsCancellationRequested)
                    return false;

                try
                {
                    if (IsNew(provider.Invoke()))
                    {
                        _log?.Verbose("[VHR HTTP] токен обновлён родителем — повтор запроса");
                        return true;
                    }
                }
                catch
                {
                    // Провайдер кинул — прекращаем попытки обновления.
                    return false;
                }

                try { await VhrAsync.DelayRealtimeAsync(0.5f, ct); }
                catch (OperationCanceledException) { return false; }
            }

            _log?.Warn("[VHR HTTP] свежий токен не получен за отведённое время — оставляем 401");
            return false;
        }

        /// <summary>
        /// Заголовок <c>Retry-After</c> → секунды: целое число секунд или HTTP-дата
        /// (RFC 7231). 0 — заголовка нет или он не разобрался.
        /// </summary>
        internal static int ParseRetryAfter(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return 0;
            var v = value.Trim();
            if (int.TryParse(v, System.Globalization.NumberStyles.Integer,
                    System.Globalization.CultureInfo.InvariantCulture, out var seconds))
                return Math.Max(0, seconds);
            if (DateTimeOffset.TryParse(v, System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.AssumeUniversal, out var at))
            {
                var left = (at - DateTimeOffset.UtcNow).TotalSeconds;
                return left <= 0 ? 0 : (int)Math.Ceiling(Math.Min(left, int.MaxValue));
            }
            return 0;
        }

        private static string MapErrorCode(long status) => status switch
        {
            401 => "unauthorized",
            403 => "forbidden",
            404 => "not_found",
            409 => "conflict",
            426 => "sdk_update_required",
            429 => "rate_limited",
            501 => "not_implemented",
            0 => "connection_error",
            _ => "http_error"
        };
    }

    /// <summary>Marker type for endpoints with no meaningful response body.</summary>
    [Serializable]
    public sealed class VhrVoid { }

    /// <summary>
    /// Тело запроса, уже сериализованное в JSON: <see cref="VhrApiClient"/> отправит
    /// его как есть, без <see cref="JsonUtility"/> (тот не умеет <c>null</c> у
    /// <c>long?</c> и строки-JSON внутри JSON). Используют облачные сохранения и очередь отложенных
    /// операций (SDK 1.12.0+: тело хранится в файле очереди и отправляется как есть).
    /// </summary>
    internal sealed class VhrRawJson
    {
        public readonly string Json;

        public VhrRawJson(string json) => Json = json;
    }

    /// <summary>
    /// Ожидания SDK — только по кадрам Unity и реальному времени. На WebGL нет тредпула и
    /// таймерного потока: <c>Task.Delay</c>, <c>CancellationTokenSource.CancelAfter</c> и
    /// <c>new CancellationTokenSource(TimeSpan)</c> там не срабатывают, а
    /// <see cref="Awaitable.WaitForSecondsAsync(float, CancellationToken)"/> идёт по
    /// масштабируемому времени и стоит при <c>Time.timeScale = 0</c> (пауза игры, авто-пауза рекламы).
    /// Вызывать с главного потока.
    /// </summary>
    internal static class VhrAsync
    {
        /// <summary>Пауза по реальному времени. При отмене <paramref name="ct"/> — <see cref="OperationCanceledException"/>.</summary>
        internal static async Task DelayRealtimeAsync(float seconds, CancellationToken ct = default)
        {
            var end = Time.realtimeSinceStartup + Mathf.Max(0f, seconds);
            do
            {
                ct.ThrowIfCancellationRequested();
                await Awaitable.NextFrameAsync(ct);
            }
            while (Time.realtimeSinceStartup < end);
        }

        /// <summary>
        /// Сторож таймаута: через <paramref name="seconds"/> реального времени вызывает
        /// <paramref name="onTimeout"/>, если раньше не отменён <paramref name="stop"/>.
        /// Когда ожидание завершилось, вызовите <c>Cancel()</c> у источника <paramref name="stop"/>.
        /// </summary>
        internal static async Task WatchdogAsync(float seconds, CancellationToken stop, Action onTimeout)
        {
            try
            {
                await DelayRealtimeAsync(seconds, stop);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
            if (stop.IsCancellationRequested) return;
            try { onTimeout?.Invoke(); }
            catch (Exception e) { Debug.LogException(e); }
        }
    }
}
