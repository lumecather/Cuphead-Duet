using System;
using System.Reflection;
using Harmony;
using UnityEngine;

namespace CupheadCoop
{
    public partial class CoopSyncController
    {
        private static CoopSyncController rootController;
        private static bool rootHooksInstalled;
        private static readonly FieldInfo PotatoPink = typeof(VeggiesLevelPotato).GetField("projectileParryFlag", AllFlags);
        private static readonly FieldInfo PotatoFired = typeof(VeggiesLevelPotato).GetField("didShoot", AllFlags);
        private static readonly MethodInfo PotatoShoot = typeof(VeggiesLevelPotato).GetMethod("Shoot", AllFlags);
        private bool replayingPotatoShot;

        private void InstallRootHooks()
        {
            rootController = this;
            if (rootHooksInstalled) return;
            HarmonyInstance harmony = null;
            try
            {
                harmony = HarmonyInstance.Create("coop.rootpack.1");
                harmony.Patch(PotatoShoot, new HarmonyMethod(typeof(CoopSyncController), "BeforePotatoShot"));
                foreach (Vegetable v in _vegetables)
                    harmony.Patch(v.Die, new HarmonyMethod(typeof(CoopSyncController), "BeforeVegetableDeath"));
                harmony.Patch(MausoleumPreWin, new HarmonyMethod(typeof(CoopSyncController), "BeforeMausoleumPreWin"));
                harmony.Patch(typeof(SceneLoader).GetMethod("LoadLastMap", AllFlags, null, Type.EmptyTypes, null), new HarmonyMethod(typeof(CoopSyncController), "BeforeLoadLastMap"));
                InstallCombatHooks(harmony);
                rootHooksInstalled = true;
                CupheadCoopBootstrapper.Log("Root Pack hooks ready");
            }
            catch (Exception ex)
            {
                if (harmony != null) try { harmony.UnpatchAll("coop.rootpack.1"); } catch (Exception cleanup) { CupheadCoopBootstrapper.Log(cleanup.ToString()); }
                CupheadCoopBootstrapper.Log("Root Pack hooks failed: " + ex);
            }
        }

        private bool RootFightActive()
        {
            return _handshakeCompleted && _transport.IsConnected && BindRootLevel() &&
                !_hostConfirmedLevelWin && !Level.Current.Ending;
        }

        private static bool BeforePotatoShot(VeggiesLevelPotato __instance)
        {
            var sync = rootController;
            if (sync == null || !sync.RootFightActive() || sync.replayingPotatoShot) return true;
            if (sync._transport.Role == CoopRole.Host)
            {
                byte pink = (bool)PotatoPink.GetValue(__instance) ? (byte)1 : (byte)0;
                sync._transport.Send(CoopProtocol.BuildLevelEvent(LevelEventType.PotatoShot,
                    pink, 0f, 0f, sync._rootAttempt), true);
                return true;
            }
            // Let the client's animation coroutine continue while awaiting the actual shot.
            PotatoFired.SetValue(__instance, true);
            return false;
        }

        private void ReplayPotatoShot(byte pink, int attempt)
        {
            if (_transport.Role != CoopRole.Client || attempt != _rootAttempt || !RootFightActive()) return;
            var v = _vegetables[0];
            if (v.Target == 0f) return;
            if (v.Actor == null) v.Actor = UnityEngine.Object.FindObjectOfType(v.Type) as Component;
            if (v.Actor == null) return;
            bool oldPink = (bool)PotatoPink.GetValue(v.Actor);
            bool oldFired = (bool)PotatoFired.GetValue(v.Actor);
            replayingPotatoShot = true;
            try
            {
                PotatoPink.SetValue(v.Actor, pink != 0);
                PotatoShoot.Invoke(v.Actor, null);
            }
            finally
            {
                PotatoPink.SetValue(v.Actor, oldPink);
                PotatoFired.SetValue(v.Actor, oldFired);
                replayingPotatoShot = false;
            }
        }

        private static bool BeforeVegetableDeath(Component __instance)
        {
            var sync = rootController;
            if (sync == null || !sync.RootFightActive()) return true;
            for (byte i = 0; i < sync._vegetables.Length; i++)
            {
                Vegetable v = sync._vegetables[i];
                if (v.Type != __instance.GetType()) continue;
                if (sync._transport.Role == CoopRole.Host)
                {
                    if (!v.Defeated) sync.SendRootHealth(i, 0f, true);
                    v.Defeated = true;
                    return true;
                }
                if (v.Target == 0f) return true;
                v.Hp.SetValue(__instance, Mathf.Max(1f, v.Target));
                return false;
            }
            return true;
        }
    }
}
