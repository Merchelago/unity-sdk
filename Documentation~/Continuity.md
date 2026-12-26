# Сохранения на нескольких устройствах, приглашения и призраки

Вызовы доступны после инициализации VHR SDK. В WebGL игра использует токен текущего запуска. Не включайте токены авторизации, имена игроков или содержимое сохранений в ссылки. Ссылка сама по себе не даёт прав на игру.

## Резервные версии и откат

Сервис сохраняет три предыдущие версии одного слота обычного авторизованного игрока. Копии создаются на сервере в транзакции успешной записи. Лимиты на размер слота, число слотов, частоту операций и квоту текущих сохранений действуют и при откате. Резервные копии хранятся отдельно от действующей версии. Удаление слота удаляет историю и ссылку переноса. У гостя и в песочнице эта история не создаётся.

```csharp
var current = await VhrSdk.Saves.LoadAsync("career");
if (!current.Found || current.FromCache || current.FromPending) return;
var history = VhrSdk.SaveHistory;
var versions = await history.ListAsync("career");
if (versions.Length == 0) return;
var older = await history.PreviewAsync("career", versions[0].version);
// Сначала покажите обе даты, прогресс и запросите подтверждение у игрока.
var write = await history.RestoreAsync("career", older.Version, current.Version);
if (write.Ok) ApplySave(older.Data);
```

Откат создаёт новую версию. Если облако успело измениться, операция вернёт конфликт. При наличии локальных несинхронизированных данных сначала разрешите конфликт. `PreviewAsync` только читает резервную копию.

## Выбор при конфликте

Когда сработал `VhrSdk.Saves.OnConflict`, сравните копии до обычного `LoadAsync`. Обычная загрузка в состоянии конфликта означает принятие облачной версии. При конфликте явного `SaveAsync` передайте исходный текст локальной записи вторым аргументом `InspectConflictAsync`.

```csharp
var history = VhrSdk.SaveHistory;
var copies = await history.InspectConflictAsync("career");
// Сравните copies.DeviceData и copies.CloudData, покажите данные игры и дату copies.UpdatedAt.
var choice = keepLocal ? VhrConflictChoice.KeepDevice : VhrConflictChoice.KeepCloud;
var result = await history.ResolveAsync(copies, choice);
if (result.Found) ApplySave(result.Data);
```

Если игрок, локальная очередь или облачная версия изменились, обработайте `VhrSdkException` с кодом `stale_choice` или `version_conflict` и повторите сравнение. Для новой игры при отсутствии облачного слота нужна отдельная логика. Отмена диалога не требует записи.

## Проверка и миграция формата

Версия записи в облаке и номер формата данных игры независимы. Укажите функцию чтения номера формата, конвертер без побочных эффектов и проверку результата. Валидатор должен проверять обязательные поля, допустимые диапазоны и целостность игрового прогресса. Пример для собственных сериализуемых классов `Header`, `ProgressV1`, `ProgressV2` с полем `format`.

```csharp
var result = await VhrSdk.SaveHistory.MigrateAsync(
    "career", current.Version, 1, 2,
    raw => JsonUtility.FromJson<Header>(raw).format,
    raw => JsonUtility.ToJson(ConvertProgress(JsonUtility.FromJson<ProgressV1>(raw))),
    raw => ValidateProgress(JsonUtility.FromJson<ProgressV2>(raw)));
if (result.Ok) ApplySave((await VhrSdk.Saves.LoadAsync("career")).Data);
```

Старый формат проверяется до преобразования. Пустой результат, размер больше 1 МБ, неверный новый номер, отказ валидатора или исключение конвертера прерывают запись. Сервис сверяет номер версии перед заменой. Предыдущий текст доступен через `PreviewAsync` в пределах трёх последних замен. На время диалога приостановите постановку автосохранений в очередь. Перед конвертацией игра должна проверить исходные поля, которые она собирается переносить.

## Перенос контрольной точки

Сначала дождитесь подтверждённой облачной записи, затем предложите игроку скопировать ссылку. Не передавайте ссылку другому игроку.

```csharp
var saved = await VhrSdk.Saves.SaveAsync("career", checkpointJson, current.Version);
if (!saved.Ok) return;
var transfer = await VhrSdk.SaveHistory.CreateCheckpointAsync("career", saved.Version);
GUIUtility.systemCopyBuffer = transfer.Url;
```

Ссылка действительна 10 минут. Она привязана к игре, аккаунту и конкретной версии слота. Новая запись или выпуск новой ссылки для того же слота отзывает старую. В базе сохраняется только отпечаток одноразового кода. Открытие страницы проходит обычную проверку доступа. Для премиальной игры нужен полный доступ. Приглашение погашается после успешного запроса к серверу. Если соединение оборвалось после погашения, выпустите ссылку повторно.

```csharp
if (VhrLaunchLinks.HasCheckpoint && !VhrSdk.Saves.HasPendingSaves)
{
    var received = await VhrSdk.SaveHistory.TakeCheckpointAsync();
    ApplySave(received.Data);
}
```

## Вход в лобби

```csharp
var link = VhrSdk.InviteLobby(currentLobby);
GUIUtility.systemCopyBuffer = link;
if (!string.IsNullOrEmpty(VhrLaunchLinks.Lobby) && userConfirmed)
    await VhrSdk.JoinInvitedLobbyAsync();
```

Стандартная панель `VhrLobbyPanel` позволяет скопировать приглашение и подставляет код из ссылки в форму входа. Игрок подтверждает вход. Доступность мест и состояние комнаты проверяет релей. Закрывшееся лобби не возобновляется по старой ссылке.

## Запись и вызов на той же трассе

Назначьте постоянный идентификатор трассы с версией геометрии, например `harbor_v2`. Запишите до 6001 точки за десять минут. Первую точку запишите на нулевой миллисекунде. Затем передавайте возрастающие значения от старта заезда, например каждые 100 мс. Позиции хранятся с точностью до 0,001 игровой единицы, поворот вокруг оси Y задаётся в градусах.

```csharp
var run = new VhrGhostRecorder();
run.TryAdd(0, start.x, start.y, start.z, startYaw);
// Во время заезда, по таймеру
run.TryAdd(elapsedMs, pos.x, pos.y, pos.z, yaw);
// После финиша можно проверить запись локально
var preview = run.Preview();
```

Сначала зарегистрируйте результат в открытой таблице рекордов игры. Публикацию запускайте только после явного согласия игрока. Сервер сверяет результат с личным рекордом за всё время. Траектория предоставлена игроком и служит только для визуального повтора. Не используйте её как доказательство прохождения, не начисляйте за неё очки и не включайте физические столкновения с призраком.

```csharp
var uploaded = await VhrSdk.Ghosts.PublishAsync("harbor_v2", "default", score, run, playerConsented);
var challenge = VhrSdk.Ghosts.Invite(uploaded.id);
```

На старте приглашённый игрок выбирает трассу из разрешённого списка игры. Для уже загруженной трассы используйте `LoadAsync(VhrLaunchLinks.Ghost, "harbor_v2")`. Этот вызов отвергает несовместимую версию. Для выбора трассы до загрузки используйте следующий вариант.

```csharp
if (string.IsNullOrEmpty(VhrLaunchLinks.Ghost)) return;
var replay = await VhrSdk.Ghosts.OpenInvitationAsync();
if (!CanPlayTrack(replay.Info.track)) return;
LoadTrackFromCatalog(replay.Info.track);
// Каждый кадр прохождения
var frame = replay.Sample(elapsedMs);
ghostTransform.SetPositionAndRotation(new Vector3(frame.X, frame.Y, frame.Z), Quaternion.Euler(0, frame.Yaw, 0));
```

Покажите цель `replay.Info.score` и порядок сравнения `replay.LowerIsBetter`. Публикации доступны только для выпущенных игр и взрослых профилей с открытой видимостью либо видимостью для друзей. Повторно проверяются права профиля, текущая таблица и рекорд. Новая публикация для той же трассы заменяет старую и меняет ссылку. Лимит составляет 10 трасс на игрока в игре. Список своих записей возвращает `VhrSdk.Ghosts.MineAsync()`. Удаление выполняет `await VhrSdk.Ghosts.RevokeAsync(id)`.

## Проверки

В Unity откройте **VHR Games → Проверки → Сохранения, приглашения и призраки**. Автономная проверка не обращается к серверу. Она проверяет формат ссылок, запись, интерполяцию, поворот через ноль, валидную и отклонённую миграции. Сетевые сценарии требуют обычного аккаунта и опубликованной игры. Для страниц приглашений нужна версия сайта, которая передаёт поля запуска в игровой iframe.
