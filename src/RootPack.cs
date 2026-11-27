using System;
using System.Reflection;
using UnityEngine;

namespace CupheadCoop
{
    public partial class CoopSyncController
    {
        // The individual actors run their own death animations and phase coroutines.
        private sealed class Vegetable
        {
            internal readonly Type Type;
            internal readonly FieldInfo Hp;
            internal readonly MethodInfo Die;
            internal Component Actor;
            internal bool AliveSeen;
            internal bool Defeated;
            internal bool Applied;
            internal float Target = -1f;

            internal Vegetable(Type type)
            {
                Type = type;
                Hp = type.GetField("hp", AllFlags);
                Die = type.GetMethod("Die", AllFlags, null, System.Type.EmptyTypes, null);
            }

            internal void Reset()
            {
                Actor = null;
                AliveSeen = Defeated = Applied = false;
                Target = -1f;
            }
        }

        private readonly Vegetable[] _vegetables = {
            new Vegetable(typeof(VeggiesLevelPotato)), new Vegetable(typeof(VeggiesLevelOnion)),
            new Vegetable(typeof(VeggiesLevelCarrot))
        };
        private Level _rootLevel;
        private int _rootAttempt;
        private int _boundRootAttempt;

        private bool BindRootLevel()
        {
            Level level = Level.Current;
            if (!(level is VeggiesLevel) || _rootAttempt == 0 || SceneLoader.CurrentlyLoading)
                return false;
            if (level != _rootLevel || _rootAttempt != _boundRootAttempt)
            {
                _rootLevel = level;
                _boundRootAttempt = _rootAttempt;
                foreach (Vegetable v in _vegetables) v.Reset();
            }
            return true;
        }

        private void ReceiveRootHealth(byte index, float hp, int attempt)
        {
            if (_transport.Role != CoopRole.Client || attempt != _rootAttempt ||
                index >= _vegetables.Length || !(hp >= 0f) || float.IsInfinity(hp) || !BindRootLevel())
                return;
            Vegetable v = _vegetables[index];
            // Health is monotonic for each of these actors in a single attempt.
            v.Target = v.Target < 0f ? hp : Mathf.Min(v.Target, hp);
        }

        private void MonitorRootPack()
        {
            if (!BindRootLevel()) return;
            bool host = _transport.Role == CoopRole.Host;
            for (byte i = 0; i < _vegetables.Length; ++i)
            {
                Vegetable v = _vegetables[i];
                if (v.Hp == null || v.Die == null || v.Applied) continue;
                if (host && v.Defeated)
                {
                    if (_localTick % 30 == 0) SendRootHealth(i, 0f, false);
                    continue;
                }
                if (v.Actor == null)
                {
                    if (_localTick % 12 != 0) continue;
                    v.Actor = UnityEngine.Object.FindObjectOfType(v.Type) as Component;
                    if (v.Actor == null) continue;
                }
                float hp = (float)v.Hp.GetValue(v.Actor);
                if (hp > 0f) v.AliveSeen = true;
                if (!v.AliveSeen) continue;

                if (host)
                {
                    if (hp <= 0f)
                    {
                        v.Defeated = true;
                        SendRootHealth(i, 0f, true);
                    }
                    else if (_localTick % 6 == 0) SendRootHealth(i, hp, false);
                }
                else if (v.Target == 0f)
                {
                    v.Applied = true;
                    if (hp > 0f)
                    {
                        v.Hp.SetValue(v.Actor, 0f);
                        v.Die.Invoke(v.Actor, null);
                        CupheadCoopBootstrapper.Log("Root Pack caught up: " + v.Type.Name);
                    }
                }
                else if (v.Target > 0f && hp > 0f)
                {
                    v.Hp.SetValue(v.Actor, v.Target);
                }
            }
        }

        private void SendRootHealth(byte index, float hp, bool reliable)
        {
            _transport.Send(CoopProtocol.BuildLevelEvent(LevelEventType.RootPackHealth,
                index, hp, 0f, _rootAttempt), reliable);
        }
    }
}
