using System.Reflection;
using UnityEngine;

namespace CupheadCoop
{
    public partial class CoopSyncController
    {
        private static readonly MethodInfo MausoleumPreWin = typeof(MausoleumLevel).GetMethod("OnPreWin", AllFlags);
        private MausoleumLevel finaleLevel;
        private bool applyingFinale;
        private MapPlayerController joinGuest;
        private float joinStarted;
        private bool joinFinished;

        private static bool BeforeMausoleumPreWin(MausoleumLevel __instance)
        {
            var sync = rootController;
            if (sync == null || !sync._transport.IsConnected) return true;
            if (sync.finaleLevel == __instance) return false;
            if (sync._transport.Role == CoopRole.Client && !sync.applyingFinale) return false;
            sync.finaleLevel = __instance;
            if (sync._transport.Role == CoopRole.Host)
                sync._transport.Send(CoopProtocol.BuildLevelEvent(LevelEventType.MausoleumFinale,
                    0, 0f, 0f, sync._rootAttempt), true);
            CupheadCoopBootstrapper.Log("Mausoleum finale started: " + sync._transport.Role);
            return true;
        }

        private void StartGuestMausoleumFinale(MausoleumLevel level)
        {
            if (finaleLevel == level) return;
            _hostConfirmedLevelWin = true;
            var count = typeof(MausoleumLevel).GetField("SPAWNCOUNTER", AllFlags);
            if (count != null) count.SetValue(null, 9999);
            foreach (var ghost in UnityEngine.Object.FindObjectsOfType<MausoleumLevelGhostBase>())
            {
                if (ghost.isDead) continue;
                _parriedMausoleumGhostIds.Add(ghost.GetInstanceID());
                ghost.OnBossDeath();
            }
            applyingFinale = true;
            try { MausoleumPreWin.Invoke(level, null); }
            finally { applyingFinale = false; }
        }

        private static bool BeforeLoadLastMap()
        {
            var sync = rootController;
            return sync == null || !sync._transport.IsConnected || sync._transport.Role != CoopRole.Client ||
                !(Level.Current is MausoleumLevel) || sync._applyingRemoteSceneLoad;
        }

        private void RecoverGuestMapJoin(MapPlayerController guest, MapPlayerController host)
        {
            if (_transport.Role != CoopRole.Client) return;
            if (joinGuest != guest)
            {
                joinGuest = guest;
                joinStarted = Time.unscaledTime;
                joinFinished = false;
            }
            if (guest.state == MapPlayerController.State.Walking) joinFinished = true;
            if (joinFinished || guest.state != MapPlayerController.State.Stationary || host == null ||
                host.state != MapPlayerController.State.Walking || Time.unscaledTime - joinStarted < 1.5f ||
                Map.Current.CurrentState != Map.State.Ready || !MapPlayerController.CanMove() || guest.EquipMenuOpen ||
                _isRemoteMapStartUiOpen || PauseManager.state == PauseManager.State.Paused || guest.input == null)
                return;
            if (guest.input.GetAxisInt(PlayerInput.Axis.X, false, false) == 0 &&
                guest.input.GetAxisInt(PlayerInput.Axis.Y, false, false) == 0) return;
            guest.Enable();
            joinFinished = true;
            CupheadCoopBootstrapper.Log("Restored guest map movement after join");
        }
    }
}
