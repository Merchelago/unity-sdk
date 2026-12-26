using System;
using System.Threading;
using System.Threading.Tasks;

namespace VhrGames.Sdk
{
    // Keep conflict inspection non-destructive. All decisions share the original
    // slot queue so autosave cannot race a choice, restore, or format migration.
    public sealed partial class VhrSavesService
    {
        internal string ContinuityUser()
        {
            if (_disposed) throw new ObjectDisposedException(nameof(VhrSavesService));
            var user = _options.ResolveCurrentUserId();
            if (string.IsNullOrEmpty(user)) throw new VhrSdkException("unauthorized", "Требуется активный игрок.");
            return user;
        }

        private void CheckSnapshot(string slot, string owner, long pendingSeq)
        {
            if (owner != ContinuityUser() || (_pending.TryGetValue(slot, out var item) ? item.Seq : 0) != pendingSeq)
                throw new VhrSdkException("stale_choice", "Пользователь или локальное сохранение изменились. Сравните заново.");
        }

        private async Task<VhrSaveLoadResult> CloudSnapshot(string slot, CancellationToken ct)
        {
            var cloud = await LoadCoreAsync(slot, ct);
            if (!cloud.Found && cloud.Error != VhrSaveError.NotFound)
                throw new VhrSdkException(cloud.ErrorCode ?? "read_failed", cloud.Message);
            return cloud;
        }

        internal Task<VhrSaveConflict> InspectChoiceAsync(string slot, string data, CancellationToken ct)
        {
            if (!TryNormalizeSlot(slot, out var s, out var error)) throw new VhrSdkException("bad_slot", error);
            var owner = ContinuityUser();
            TryRestore();
            return RunSerialized(s, async () =>
            {
                _pending.TryGetValue(s, out var pending);
                var local = data ?? pending?.Data;
                if (local == null || (pending != null && pending.Data != local))
                    throw new VhrSdkException("device_data_required", "Укажите текущую локальную версию.");
                var cloud = await CloudSnapshot(s, ct);
                CheckSnapshot(s, owner, pending?.Seq ?? 0);
                return new VhrSaveConflict { Owner = this, User = owner, Slot = s, DeviceData = local,
                    CloudData = cloud.Data, CloudVersion = cloud.Found ? cloud.Version : 0,
                    UpdatedAt = cloud.UpdatedAt, Seq = pending?.Seq ?? 0 };
            });
        }

        private void AdoptCloud(string slot, VhrSaveLoadResult result)
        {
            _known[slot] = result.Found ? result.Version : 0;
            _loadFailed.Remove(slot);
            _conflicts.Remove(slot);
            _pending.Remove(slot);
            DropLocalPending(slot);
            if (result.Found) WriteCacheSafe(slot, result.Data, result.Version, result.UpdatedAt);
            else DeleteCacheSafe(slot);
        }

        internal Task<VhrSaveLoadResult> ApplyChoiceAsync(VhrSaveConflict item, VhrConflictChoice choice, CancellationToken ct)
        {
            if (item == null || item.Owner != this || (choice != VhrConflictChoice.KeepCloud &&
                choice != VhrConflictChoice.KeepDevice)) throw new ArgumentException("Неверное решение конфликта.");
            var slot = item.Slot;
            return RunWriteSerialized(slot, async () =>
            {
                CheckSnapshot(slot, item.User, item.Seq);
                var current = await CloudSnapshot(slot, ct);
                CheckSnapshot(slot, item.User, item.Seq);
                if ((current.Found ? current.Version : 0) != item.CloudVersion || current.Data != item.CloudData)
                    throw new VhrSdkException("version_conflict", "Облачная версия изменилась. Сравните заново.");
                if (choice == VhrConflictChoice.KeepCloud)
                {
                    AdoptCloud(slot, current);
                    return current;
                }
                var written = await WriteChecked(slot, item.DeviceData, item.CloudVersion, item.User, ct);
                if (!written.Ok) throw new VhrSdkException(written.ErrorCode ?? "write_failed", written.Message);
                return new VhrSaveLoadResult { Found = true, Slot = slot, Data = item.DeviceData,
                    UpdatedAt = written.UpdatedAt, Version = written.Version };
            });
        }

        internal Task<VhrSaveWriteResult> ReplaceCheckedAsync(string slot, string data, long expected, string owner,
            CancellationToken ct)
        {
            if (expected <= 0 || data == null || !TryNormalizeSlot(slot, out var s, out _))
                throw new ArgumentException("Нужны данные, слот и текущая версия.");
            TryRestore();
            return RunWriteSerialized(s, () =>
            {
                CheckSnapshot(s, owner, 0);
                return WriteChecked(s, data, expected, owner, ct);
            });
        }

        private async Task<VhrSaveWriteResult> WriteChecked(string slot, string data, long expected, string owner,
            CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            var seq = ++_seq;
            var written = await WriteCoreAsync(slot, data, expected, ct);
            NoteRateLimit(written);
            if (written.Ok && owner == ContinuityUser())
            {
                OnWriteSucceeded(slot, written);
                if (_pending.TryGetValue(slot, out var p) && p.Seq <= seq) _pending.Remove(slot);
                _conflicts.Remove(slot);
                OnWriteConfirmed(slot, seq, data, written);
            }
            return written;
        }

        internal Task<VhrSaveLoadResult> AdoptCheckpointAsync(VhrSaveLoadResult value, string owner, CancellationToken ct)
        {
            TryRestore();
            return RunSerialized(value.Slot, () =>
            {
                ct.ThrowIfCancellationRequested();
                CheckSnapshot(value.Slot, owner, 0);
                if (_known.TryGetValue(value.Slot, out var newer) && newer > value.Version)
                    throw new VhrSdkException("version_conflict", "На устройстве уже есть более новая версия.");
                AdoptCloud(value.Slot, value);
                return Task.FromResult(value);
            });
        }
    }
}
