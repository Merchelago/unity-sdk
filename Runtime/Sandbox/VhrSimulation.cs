#if UNITY_EDITOR
using UnityEngine;

namespace VhrGames.Sdk
{
    public static partial class VhrSdk
    {
        internal static bool IsLocalSimulation => IsInitialized && _options?.IsEditorSimulation == true;
    }

    // Only armed by the separate Editor window during a local Play session.
    internal static class VhrSimulation
    {
        private static bool _active, _guest, _offline, _denyWrites;
        private static bool _wasOnline;
        private static VhrEditorSandbox.SimAccessMode _access;
        private static VhrAccessSource _source;
        internal static bool Active => _active && VhrSdk.IsLocalSimulation;
        internal static bool Guest { get => Active && _guest; set => _guest = Active && value; }
        internal static bool Offline
        {
            get => Active && _offline;
            set
            {
                if (!Active || value == _offline) return;
                _offline = value;
                VhrConnectivity.SetOnline(!value);
            }
        }
        internal static bool DenyWrites { get => Active && _denyWrites; set => _denyWrites = Active && value; }

        internal static void Start()
        {
            if (_active || !Application.isPlaying || !VhrSdk.IsLocalSimulation) return;
            _access = VhrEditorSandbox.SimAccess;
            _source = VhrEditorSandbox.BuildSimAccessState().Source;
            _wasOnline = VhrConnectivity.IsOnline;
            _active = true;
        }

        internal static void Stop()
        {
            if (!_active) return;
            _active = _guest = _offline = _denyWrites = false;
            VhrEditorSandbox.SimAccess = _access;
            if (_access == VhrEditorSandbox.SimAccessMode.PremiumFull)
                VhrEditorSandbox.SimulateAccessPurchase(_source == VhrAccessSource.Subscription);
            if (VhrSdk.IsLocalSimulation) VhrConnectivity.SetOnline(_wasOnline);
        }

        internal static string Code => Offline ? "network_error" : "unauthorized";
        internal static string Reason => Offline ? "Симулятор отключил сеть." : "Гостю требуется вход в аккаунт.";
        internal static void RequireAccount()
        {
            if (Offline || Guest) throw new VhrSdkException(Code, Reason, Offline ? 0 : 401);
        }

        internal static VhrSaveLoadResult ReadFailure(string slot) =>
            Offline || Guest ? VhrSaveLoadResult.Fail(slot, Offline ? VhrSaveError.Network :
                VhrSaveError.NotAuthenticated, Code, Reason) : null;

        internal static VhrSaveWriteResult WriteFailure(string slot) =>
            Rejection(slot, Offline, Guest, DenyWrites);

        internal static VhrSaveWriteResult Rejection(string slot, bool offline, bool guest, bool deny)
        {
            if (offline) return VhrSaveWriteResult.Fail(slot, VhrSaveError.Network, "network_error", "Симулятор отключил сеть.");
            if (guest) return VhrSaveWriteResult.Fail(slot, VhrSaveError.NotAuthenticated, "unauthorized", "Гостю требуется вход.");
            if (deny) return VhrSaveWriteResult.Fail(slot, VhrSaveError.QuotaExceeded, "storage_quota_exceeded", "Симулятор отклонил запись.");
            return null;
        }
    }
}
#endif
