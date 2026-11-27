using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Harmony;
using UnityEngine;

namespace CupheadCoop
{
    public partial class CoopSyncController
    {
        private uint lastPeerTick, lastShotTick;
        private int localLife, peerLife, reviveRequestedLife;
        private float reviveRequestedUntil, partnerParryUntil;
        private Level shotLevel;
        private readonly Dictionary<string,int> shotCounts = new Dictionary<string,int>();
        private readonly Dictionary<long,AbstractProjectile> shots = new Dictionary<long,AbstractProjectile>();
        private readonly List<long> expiredShots = new List<long>();

        private static void InstallCombatHooks(HarmonyInstance harmony)
        {
            var sync = typeof(CoopSyncController);
            foreach (Type type in new Type[] { typeof(LevelPlayerAnimationController), typeof(PlanePlayerAnimationController) })
            {
                harmony.Patch(type.GetMethod("OnParryStart", AllFlags), null, new HarmonyMethod(sync,"SentParryStart"));
                harmony.Patch(type.GetMethod("OnParrySuccess", AllFlags), null, new HarmonyMethod(sync,"SentParrySuccess"));
                harmony.Patch(type.GetMethod("OnDamageTaken", AllFlags), null, new HarmonyMethod(sync,"SentHit"));
            }
            harmony.Patch(typeof(LevelPlayerAnimationController).GetMethod("OnParryAnimEnd", AllFlags),
                null, new HarmonyMethod(sync,"SentParryEnd"));
            harmony.Patch(typeof(LevelPlayerAnimationController).GetMethod("OnParryPause", AllFlags),
                new HarmonyMethod(sync,"AllowParryPause"));
            harmony.Patch(typeof(PlayerDeathEffect).GetMethod("OnParrySwitch", AllFlags),
                new HarmonyMethod(sync,"BeginRemoteGhostParry"));
            harmony.Patch(typeof(PlayerDeathEffect).GetMethod("ReviveOutOfFrame", AllFlags),
                new HarmonyMethod(sync,"BeginRemoteGhostSteal"), new HarmonyMethod(sync,"ConfirmRemoteGhostSteal"));
            harmony.Patch(typeof(AbstractProjectile).GetMethod("Start", AllFlags), null, new HarmonyMethod(sync,"RegisterShot"));
            MethodInfo resultTransition = typeof(SceneLoader).GetMethod("LoadScene", AllFlags, null,
                new Type[] { typeof(Scenes), typeof(SceneLoader.Transition), typeof(SceneLoader.Transition), typeof(SceneLoader.Icon), typeof(SceneLoader.Context) }, null);
            harmony.Patch(resultTransition, new HarmonyMethod(sync,"AllowResultTransition"));
        }

        private static bool AllowResultTransition(Scenes scene)
        {
            var sync = rootController;
            return scene.ToString() != "scene_win" || sync == null || !sync._transport.IsConnected ||
                sync._transport.Role != CoopRole.Client || sync._applyingRemoteSceneLoad || Level.Current == null;
        }

        private static void SentParryEnd(Component __instance) { SendAction(__instance, LevelEventType.ParryEnd, 0f); }
        private static void SentParryStart(Component __instance) { SendAction(__instance, LevelEventType.ParryStart, 0f); }
        private static void SentParrySuccess(Component __instance) { SendAction(__instance, LevelEventType.ParrySuccess, 0f); }
        private static void SentHit(Component __instance, DamageDealer.DamageInfo info) { SendAction(__instance, LevelEventType.HitFlash, info.damage); }

        private static Component AnimationOf(AbstractPlayerController player)
        {
            var ground = player as LevelPlayerController;
            if (ground != null) return ground.animationController;
            var plane = player as PlanePlayerController;
            return plane == null ? null : plane.animationController;
        }

        private static void SendAction(Component source, LevelEventType action, float damage)
        {
            var sync = rootController;
            if (sync == null || !sync._transport.IsConnected || Level.Current == null) return;
            PlayerId id = sync.GetLocalPlayerId();
            if (AnimationOf(PlayerManager.GetPlayer(id)) == source)
                sync._transport.Send(CoopProtocol.BuildLevelEvent(action, (byte)id, damage, 0f, sync._rootAttempt), true);
        }

        private void ShowPartnerAction(LevelEventType action, float damage)
        {
            var player = PlayerManager.GetPlayer(GetRemotePlayerId());
            var art = AnimationOf(player);
            if (art == null || !art.gameObject.activeInHierarchy || player.IsDead) return;
            if (action == LevelEventType.ParryEnd)
            {
                partnerParryUntil = Time.unscaledTime;
                RecoverPartnerParryPose();
                return;
            }
            if (action == LevelEventType.ParryStart && art is LevelPlayerAnimationController)
                partnerParryUntil = Time.unscaledTime + 0.8f;
            if (action == LevelEventType.HitFlash)
            {
                var info = new DamageDealer.DamageInfo(damage, (DamageDealer.Direction)0, player.transform.position, DamageDealer.DamageSource.Enemy);
                art.GetType().GetMethod("OnDamageTaken", AllFlags).Invoke(art, new object[]{ info });
            }
            else art.GetType().GetMethod(action == LevelEventType.ParryStart ? "OnParryStart" : "OnParrySuccess", AllFlags).Invoke(art, null);
        }

        private static bool AllowParryPause(LevelPlayerAnimationController __instance)
        {
            var sync = rootController;
            return sync == null || !sync._transport.IsConnected || Level.Current == null ||
                AnimationOf(PlayerManager.GetPlayer(sync.GetRemotePlayerId())) != __instance;
        }

        private void RecoverPartnerParryPose()
        {
            if (partnerParryUntil <= 0f || Time.unscaledTime < partnerParryUntil ||
                Level.Current == null || PauseManager.state == PauseManager.State.Paused) return;
            partnerParryUntil = 0f;
            var remote = PlayerManager.GetPlayer(GetRemotePlayerId()) as LevelPlayerController;
            if (remote == null || remote.IsDead || !remote.gameObject.activeInHierarchy || remote.animationController == null) return;
            typeof(LevelPlayerAnimationController).GetMethod("ResumeNormanAnim", AllFlags)
                .Invoke(remote.animationController, null);
        }

        private static readonly FieldInfo GhostPlayer = typeof(PlayerDeathEffect).GetField("playerId", AllFlags);
        private static readonly FieldInfo GhostExiting = typeof(PlayerDeathEffect).GetField("exiting", AllFlags);
        private static readonly FieldInfo GhostPrepare = typeof(PlayerDeathEffect).GetField("OnPreReviveEvent", AllFlags);
        private static readonly FieldInfo GhostRevive = typeof(PlayerDeathEffect).GetField("OnReviveEvent", AllFlags);

        private static bool PrepareRemoteGhost(PlayerDeathEffect effect)
        {
            var sync = rootController;
            if (sync == null || !sync._transport.IsConnected || Level.Current == null ||
                (PlayerId)GhostPlayer.GetValue(effect) != sync.GetRemotePlayerId() ||
                (bool)GhostExiting.GetValue(effect)) return false;
            // The ghost may animate here. Its owner runs the actual revive.
            GhostPrepare.SetValue(effect, null);
            GhostRevive.SetValue(effect, null);
            return true;
        }

        private static void BeginRemoteGhostParry(PlayerDeathEffect __instance)
        {
            if (PrepareRemoteGhost(__instance))
                rootController.RequestPeerRevive(__instance, LevelEventType.PlayerRevive);
        }

        private static void BeginRemoteGhostSteal(PlayerDeathEffect __instance, out bool __state)
        {
            __state = PrepareRemoteGhost(__instance);
        }

        private static void ConfirmRemoteGhostSteal(PlayerDeathEffect __instance, bool __state)
        {
            if (__state && (bool)GhostExiting.GetValue(__instance))
                rootController.RequestPeerRevive(__instance, LevelEventType.PlayerStealHealthRevive);
        }

        private void RequestPeerRevive(PlayerDeathEffect effect, LevelEventType action)
        {
            reviveRequestedLife = peerLife;
            reviveRequestedUntil = Time.unscaledTime + 2f;
            Vector3 pos = effect.transform.position;
            _transport.Send(CoopProtocol.BuildLevelEvent(action, (byte)GetRemotePlayerId(),
                pos.x, pos.y, -(peerLife + 1), _rootAttempt), true);
            CupheadCoopBootstrapper.Log("Sent revive request for partner life " + peerLife);
        }

        private void ApplyLocalReviveRequest(LevelEventType action, Vector3 pos)
        {
            if (Level.Current == null) return;
            var player = PlayerManager.GetPlayer(GetLocalPlayerId());
            if (player == null || !player.IsDead) return;
            foreach (var effect in UnityEngine.Object.FindObjectsOfType<PlayerDeathEffect>())
            {
                if ((PlayerId)GhostPlayer.GetValue(effect) != player.id) continue;
                if (!(bool)GhostExiting.GetValue(effect))
                    typeof(PlayerDeathEffect).GetMethod(action == LevelEventType.PlayerRevive ? "OnParrySwitch" : "ReviveOutOfFrame", AllFlags)
                        .Invoke(effect, null);
                return;
            }
            if (action != LevelEventType.PlayerRevive) return;
            typeof(AbstractPlayerController).GetMethod("OnPreRevive", AllFlags).Invoke(player, new object[] { pos });
            if (!player.gameObject.activeSelf) player.gameObject.SetActive(true);
            typeof(AbstractPlayerController).GetMethod("OnRevive", AllFlags).Invoke(player, new object[] { pos });
        }

        private void BindShotLevel()
        {
            if (shotLevel == Level.Current) return;
            shotLevel = Level.Current;
            shots.Clear();
            shotCounts.Clear();
            lastShotTick = 0;
        }

        private static void RegisterShot(AbstractProjectile __instance)
        {
            var sync = rootController;
            if (sync == null || !sync._transport.IsConnected || Level.Current == null ||
                !__instance.GetDamagesType(DamageReceiver.Type.Player)) return;
            sync.BindShotLevel();
            string name = __instance.GetType().FullName + "/" + __instance.gameObject.name;
            int ordinal;
            sync.shotCounts.TryGetValue(name, out ordinal);
            sync.shotCounts[name] = ordinal + 1;
            long key = ((long)GetStableStringHash(name) << 32) | (uint)ordinal;
            sync.shots[key] = __instance;
        }

        private void SendProjectilePositions()
        {
            if (Level.Current == null || _localTick % 5 != 0) return;
            BindShotLevel();
            bool host = _transport.Role == CoopRole.Host;
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                foreach (var pair in shots)
                {
                    var shot = pair.Value;
                    if (shot == null || shot.dead) { expiredShots.Add(pair.Key); continue; }
                    if (!host) continue;
                    if (stream.Length == 0)
                    {
                        writer.Write((byte)PacketType.Projectiles);
                        writer.Write(_rootAttempt);
                        writer.Write(_localTick);
                    }
                    Vector3 p = shot.transform.position;
                    writer.Write(pair.Key);
                    writer.Write(p.x); writer.Write(p.y); writer.Write(shot.transform.eulerAngles.z);
                    if (stream.Length >= 900) { _transport.Send(stream.ToArray(),false); stream.SetLength(0); stream.Position = 0; }
                }
                if (stream.Length > 0) _transport.Send(stream.ToArray(),false);
            }
            foreach (long id in expiredShots) shots.Remove(id);
            expiredShots.Clear();
        }

        private void ReadProjectilePositions(BinaryReader reader)
        {
            int attempt = reader.ReadInt32();
            uint tick = reader.ReadUInt32();
            if (_transport.Role != CoopRole.Client || Level.Current == null || attempt != _rootAttempt) return;
            BindShotLevel();
            if (tick < lastShotTick) return;
            lastShotTick = tick;
            while (reader.BaseStream.Length - reader.BaseStream.Position >= 20)
            {
                long key = reader.ReadInt64();
                float x = reader.ReadSingle(), y = reader.ReadSingle(), z = reader.ReadSingle();
                AbstractProjectile shot;
                if (!shots.TryGetValue(key,out shot) || shot == null || shot.dead ||
                    !(Math.Abs(x) < 100000 && Math.Abs(y) < 100000 && Math.Abs(z) <= 360)) continue;
                shot.transform.position = new Vector3(x,y,shot.transform.position.z);
                shot.transform.eulerAngles = new Vector3(0,0,z);
            }
        }
    }
}
